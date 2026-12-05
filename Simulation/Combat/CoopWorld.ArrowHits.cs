using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private bool IsRecoverable(Arrow arrow)
    {
        if (arrow.Ricochet != 0 && (ActionTick < arrow.DeflectUntil || arrow.Harmless != 0 ||
            arrow.Vy * 60 < Tuning.Arrows.ArrowDeflectionLethalFallSpeed * Scale ||
            arrow.Ricochet is 1 or 4 && !Tuning.Arrows.ShieldDeflectionsCanRearm))
            return true;
        return arrow.Vx * arrow.Vx + arrow.Vy * arrow.Vy < LethalArrowSpeed * LethalArrowSpeed;
    }

    private void BeginDeflection(ref Arrow arrow, int kind)
    {
        arrow.Ricochet = kind; // 1: shield, 2: clash, 3: BellEye weak point, 4: BellEye armor.
        arrow.Harmless = Tuning.Arrows.DeflectedFallDistance * Scale;
        arrow.DeflectUntil = ActionTick + Tuning.Arrows.ArrowDeflectionGraceTicks;
        arrow.PickupDelay = Tuning.Arrows.ArrowDeflectionGraceTicks;
        arrow.SeekTarget = 0;
        arrow.Age = MaxArrowAge;
    }

    public int ArrowDamageInset(int id)
    {
        var kind = actors[id].Kind;
        if (Tuning.ExpandedArrowContact && id >= PlayerCapacity && kind != ArenaPieceKind.BellEye)
            return -1;
        return IsFlyer(kind) ? 0 : Tuning.Arrows.ArrowDamageInsetPixels;
    }

    private void ArrowContact(ref Arrow arrow, int previousX, int previousY)
    {
        if (IsRecoverable(arrow))
        {
            if (arrow.PickupDelay == 0)
                TryPickUpArrow(ref arrow);
            return;
        }

        for (int target = 0; target < actors.Length; target++)
        {
            ref Actor a = ref actors[target];
            if (!IsTangible(target) || IsFlyer(a.Kind) || a.Dash == 0 || a.CatchStop > 0 || a.Ammo >= Tuning.Player.ArrowInventoryCapacity || IsProtectedFromOwnArrow(arrow, target) ||
                !ArrowBodyOverlapsPickup(target, arrow))
                continue;
            var caught = arrow;
            arrow = default;
            CatchArrow(target, caught);
            return;
        }

        for (int target = 0; target < actors.Length; target++)
        {
            ref Actor a = ref actors[target];
            int inset = ArrowDamageInset(target);
            int tipRadius = Tuning.ExpandedArrowContact ? 1 : 0;
            if (!IsTangible(target) || (arrow.HitMask & (1 << target)) != 0 || IsProtectedFromOwnArrow(arrow, target) ||
                !ArrowZoneContains(target, arrow.X, arrow.Y, tipRadius - inset, strictOverlap: tipRadius != 0))
                continue;
            if (IsCatchProtected(a))
            {
                ResolveArrowHit(ref arrow, target);
                return;
            }

            bool sameTeam = (arrow.Owner < PlayerCapacity) == (target < PlayerCapacity);
            bool teammateDamage = target < PlayerCapacity && Tuning.Arrows.TeammateDamage;
            if (!IsArrowOwner(arrow, target) && sameTeam && !teammateDamage)
                continue;

            // Classify the side at contact, before a late-catch window can change the facing.
            if (a.Kind == ArenaPieceKind.ArmorArcher && HitsBackShield(target, arrow, previousX, previousY, inset - tipRadius))
            {
                ResolveArrowHit(ref arrow, target, backShield: true);
                return;
            }
            if (!IsFlyer(a.Kind) && ActionTick >= a.ProtectedUntil)
            {
                arrow.Mode = 3;
                arrow.PendingTarget = target;
                arrow.PendingUntil = ActionTick + Tuning.Player.HitGraceTicks;
            }
            else
                ResolveArrowHit(ref arrow, target,
                    a.Kind == ArenaPieceKind.BellEye && BellEyeWeakHit(target, arrow, previousX, previousY));
            return;
        }
    }

    private bool HitsBackShield(int target, Arrow arrow, int previousX, int previousY, int inset)
    {
        var actor = actors[target];
        int previousDy = Difference(actor.Y, previousY, Height);
        return Math.Sign(arrow.Vx) == actor.Facing && Difference(actor.X, previousX, Width) * actor.Facing < 0 &&
            previousDy >= -(BodyHeight(target, actor) - inset) * Scale && previousDy < -inset * Scale;
    }

    private bool IsArrowOwner(Arrow arrow, int target) =>
        arrow.Owner == target && arrow.OwnerGeneration == actors[target].Generation;

    private bool IsProtectedFromOwnArrow(Arrow arrow, int target) =>
        IsArrowOwner(arrow, target) && (!Tuning.Arrows.ArrowSelfDamage || arrow.Cleared == 0 || arrow.Age < Tuning.Arrows.ShooterGraceTicks && arrow.Wrapped == 0);

    public static bool IsCatchProtected(Actor actor) => actor.Dash > 0 || actor.CatchStop > 0;

    private void ResolveArrowHit(ref Arrow arrow, int target, bool bellEyeWeakHit = false, bool backShield = false)
    {
        arrow.Mode = 1;
        arrow.PendingTarget = arrow.PendingUntil = 0;
        if (!IsTangible(target))
            return;

        var actor = actors[target];
        bool shielded = actor.Shield != 0;
        bool armored = actor.Kind == ArenaPieceKind.BellEye && !bellEyeWeakHit;
        bool protectedFromDamage = backShield || armored || ActionTick < actor.ProtectedUntil || IsCatchProtected(actor);
        int height = BodyHeight(target, actor);
        if (!protectedFromDamage)
        {
            Hurt(target, arrow.Vx, arrow.Vy, IsArrowOwner(arrow, arrow.Owner) ? arrow.Owner : -1, bellEyeWeakHit);
            if (shielded)
                actors[target].ProtectedUntil = ActionTick + Tuning.Player.ShieldProtectionTicks;
            else
                arrow.HitMask |= 1 << target;
        }
        bool survivingBossHit = actor.Kind == ArenaPieceKind.BellEye && actors[target].Health > 0 && !shielded && !protectedFromDamage;
        if (bellEyeWeakHit && !shielded && !protectedFromDamage)
        {
            Sounds |= WorldSound.BellEyeWeakHit;
            arrow.ImpactHoldUntil = ActionTick + BellEyeWeakHitHoldTicks + 1;
        }
        if (armored)
        {
            PushBellEye(target, arrow.Vx, arrow.Vy);
            Sounds |= WorldSound.Shield;
            ReportImpact(ImpactKind.Shield, target, arrow.X, arrow.Y, arrow.Vx, arrow.Vy);
            bool underside = arrow.Vy < 0 && Difference(actor.Y, arrow.Y, Height) >= -Scale;
            int rebound = Math.Max(Math.Abs(arrow.Vx) * BellEyeArmorReboundPercent / 100,
                SpeedPerTick(BellEyeArmorMinReboundPixelsPerSecond));
            arrow.Vx = -Math.Sign(arrow.Vx) * rebound;
            arrow.Vy = (underside ? 1 : -1) * SpeedPerTick(BellEyeArmorHopPixelsPerSecond);
            BeginDeflection(ref arrow, 4);
            arrow.ImpactHoldUntil = ActionTick + BellEyeArmorHoldTicks + 1;
            return;
        }
        if (shielded || protectedFromDamage || survivingBossHit)
        {
            if (protectedFromDamage)
            {
                Sounds |= WorldSound.Shield;
                ReportImpact(ImpactKind.Shield, target, arrow.X, arrow.Y, arrow.Vx, arrow.Vy);
            }
            int dx = Difference(actor.X, arrow.X, Width);
            int dy = Difference(actor.Y - height * Scale / 2, arrow.Y, Height);
            bool side = arrow.Vx != 0 && (arrow.Vy == 0 ||
                Math.Abs(dx) * height >= Math.Abs(dy) * BodyWidth(target));
            arrow.Vx = side ? -Math.Sign(arrow.Vx) * ShieldBounceSpeed : Math.Sign(arrow.Vx) * ShieldBounceSpeed / 2;
            bool fromBelow = survivingBossHit && !side && dy > 0 && arrow.Vy < 0;
            arrow.Vy = (fromBelow ? 1 : -1) * Tuning.Arrows.ArrowShieldHopSpeed * Scale / 60;
            BeginDeflection(ref arrow, survivingBossHit ? 3 : 1);
        }
    }

    private void TryPickUpArrow(ref Arrow arrow)
    {
        for (int player = 0; player < actors.Length; player++)
        {
            if (!IsTangible(player) || IsFlyer(actors[player].Kind) || actors[player].Ammo >= Tuning.Player.ArrowInventoryCapacity ||
                (arrow.Mode == 1 && IsArrowOwner(arrow, player) && (arrow.Cleared == 0 || arrow.Age < Tuning.Arrows.ShooterGraceTicks)) ||
                !ArrowBodyOverlapsPickup(player, arrow))
                continue;
            actors[player].Ammo = actors[player].Ammo + 1;
            counters.Pickups++;
            Sounds |= WorldSound.Pickup;
            arrow = default;
            return;
        }
    }

    private bool ArrowBodyOverlapsPickup(int player, Arrow arrow)
    {
        const int normalScale = 1024;
        // The drawing origin is 13 pixels into the 14-pixel sprite. Test the
        // whole oriented rectangle against the player's padded pickup box.
        var actor = actors[player];
        int halfWidth = (BodyWidth(player) + 2 * Tuning.Arrows.ArrowPickupPaddingPixels) * Scale / 2;
        int halfHeight = (BodyHeight(player, actor) + 2 * Tuning.Arrows.ArrowPickupPaddingPixels) * Scale / 2;
        const long squaredScale = (long)normalScale * normalScale;
        long speed = IntegerSquareRoot((arrow.Vx * (long)arrow.Vx + arrow.Vy * (long)arrow.Vy) * squaredScale);
        int ux = speed == 0 ? normalScale : (int)(arrow.Vx * squaredScale / speed);
        int uy = speed == 0 ? 0 : (int)(arrow.Vy * squaredScale / speed);
        int arrowHalfLength = Tuning.Arrows.ArrowLengthPixels * Scale / 2;
        int arrowHalfThickness = Tuning.Arrows.ArrowThicknessPixels * Scale / 2;
        int centerOffset = Tuning.Arrows.ArrowLengthPixels * Scale * 6 / 14;
        int dx = Difference(actor.X, arrow.X, Width) - ux * centerOffset / normalScale;
        int dy = Difference(actor.Y - BodyHeight(player, actor) * Scale / 2, arrow.Y, Height)
            - uy * centerOffset / normalScale;
        int ax = Math.Abs(ux), ay = Math.Abs(uy);
        return Math.Abs(dx) * normalScale < halfWidth * normalScale + arrowHalfLength * ax + arrowHalfThickness * ay &&
            Math.Abs(dy) * normalScale < halfHeight * normalScale + arrowHalfLength * ay + arrowHalfThickness * ax &&
            Math.Abs(dx * ux + dy * uy) < halfWidth * ax + halfHeight * ay + arrowHalfLength * normalScale &&
            Math.Abs(dy * ux - dx * uy) < halfWidth * ay + halfHeight * ax + arrowHalfThickness * normalScale;
    }

    private static long IntegerSquareRoot(long squared)
    {
        if (squared == 0)
            return 0;
        long root = squared;
        long next = (root + 1) / 2;
        while (next < root)
        {
            root = next;
            next = (root + squared / root) / 2;
        }
        return root;
    }

    private bool ArcherShouldDodge(int archer)
    {
        var actor = actors[archer];
        if (!IsTangible(archer) || actor.Cooldown != 0 || actor.Dash != 0)
            return false;

        foreach (var arrow in arrows)
        {
            bool pending = arrow.Mode == 3 && arrow.PendingTarget == archer;
            if ((!pending && arrow.Mode != 1) || arrow.Owner >= PlayerCapacity || IsRecoverable(arrow) ||
                actor.Ammo >= Tuning.Player.ArrowInventoryCapacity)
                continue;
            int dx = Difference(arrow.X, actor.X, Width);
            int dy = Difference(arrow.Y, actor.Y - BodyHeight(archer, actor) * Scale / 2, Height);
            if (Math.Abs(dx) <= 12 * Scale && Math.Abs(dy) <= 9 * Scale &&
                arrow.Vx * actor.Facing < 0 && Math.Abs(arrow.Vx) >= Math.Abs(arrow.Vy) &&
                arrow.Vx * dx + arrow.Vy * dy >= 0 &&
                ArrowPathClear(arrow.X, arrow.Y, dx, dy))
                return true;
        }
        return false;
    }

    private void CatchPending(int target)
    {
        if (actors[target].Ammo >= Tuning.Player.ArrowInventoryCapacity)
            return;
        foreach (ref Arrow arrow in arrows.AsSpan())
            if (arrow.Mode == 3 && arrow.PendingTarget == target && ActionTick <= arrow.PendingUntil)
            {
                var caught = arrow;
                arrow = default;
                CatchArrow(target, caught);
                return;
            }
    }

    private void CatchArrow(int target, Arrow arrow)
    {
        ref Actor a = ref actors[target];
        a.Ammo++;
        ReportImpact(ImpactKind.Catch, target, arrow.X, arrow.Y, arrow.Vx, arrow.Vy);
        if (a.CatchStop == 0)
        {
            a.CatchVx = a.Vx;
            a.CatchVy = a.Vy;
        }
        a.Vx = a.Vy = a.JumpHold = 0;
        bool counterShot = target < PlayerCapacity && Tuning.DashCancelShots;
        EndDodge(ref a, false, keepShot: counterShot);
        a.CatchStop = Tuning.Player.CatchStopTicks;
        if (counterShot)
            a.FollowupShotTicks = 2; // One active tick after catch stop.
        counters.Catches++;
        Sounds |= WorldSound.Catch;

        // Resolve arrows already in the late-catch window while this catch protects the actor.
        foreach (ref Arrow pending in arrows.AsSpan())
            if (pending.Mode == 3 && pending.PendingTarget == target)
                ResolveArrowHit(ref pending, target);
    }

    private bool ActorContains(int id, int x, int y) => ArrowZoneContains(id, x, y, 0);

    private bool ArrowZoneContains(int id, int x, int y, int padding, bool strictOverlap = false)
    {
        Actor a = actors[id];
        int dx = Difference(a.X, x, Width);
        int dy = Difference(a.Y, y, Height);
        int halfWidth = BodyWidth(id) * Scale / 2 + padding * Scale;
        int edge = strictOverlap ? 1 : 0;
        return dx >= -halfWidth + edge && dx < halfWidth &&
            dy >= -(BodyHeight(id, a) + padding) * Scale + edge && dy < padding * Scale;
    }
}
