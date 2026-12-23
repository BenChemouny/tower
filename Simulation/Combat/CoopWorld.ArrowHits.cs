using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private const int SealRebound = 6;

    private static bool AtLethalSpeed(int vx, int vy, int pixelsPerSecond)
    {
        int lethal = (pixelsPerSecond * Scale + 59) / 60;
        return vx * vx + vy * vy >= lethal * lethal;
    }

    private bool IsRecoverable(Arrow arrow)
    {
        if (arrow.Ejected) return true;
        var settings = ProjectileTuning(arrow);
        if (Tuning.LegacyProjectileSafety && arrow.Ricochet != 0 && (ActionTick < arrow.DeflectUntil || arrow.Harmless != 0 ||
            arrow.Vy * 60 < settings.ArrowDeflectionLethalFallSpeed * Scale ||
            arrow.Ricochet is 1 or 4 && !settings.ShieldDeflectionsCanRearm))
            return true;
        return !AtLethalSpeed(arrow.Vx, arrow.Vy, settings.ArrowLethalSpeed);
    }

    private void BeginDeflection(ref Arrow arrow, int kind)
    {
        var settings = ProjectileTuning(arrow);
        // 1 shield, 2 clash, 3 Bell Eye weak point, 4 Bell Eye armor, 5 safe return, 6 Colossus, 7 lantern recovery.
        arrow.Ricochet = kind;
        // A real rebound ends shaft protection immediately. Keep the initial
        // muzzle overlap if the tip has never left the shooter.
        if (arrow.Cleared == TipClearOnly)
            arrow.Cleared = 1;
        if (Tuning.LegacyProjectileSafety)
        {
            arrow.Harmless = settings.DeflectedFallDistance * Scale;
            arrow.DeflectUntil = ActionTick + settings.ArrowDeflectionGraceTicks;
        }
        arrow.PickupDelay = settings.ArrowDeflectionGraceTicks;
        arrow.SeekTarget = 0;
        arrow.Age = MaxArrowAge(settings);
    }

    public int ArrowDamageInset(int id, int owner = -1) => ArrowDamageInset(id, ProjectileTuning(owner));

    private int ArrowDamageInset(int id, ArrowTuning settings)
    {
        var kind = actors[id].Kind;
        if (Tuning.ExpandedArrowContact && id >= PlayerCapacity && kind != ArenaPieceKind.BellEye)
            return -1;
        return IsFlyer(kind) ? 0 : settings.ArrowDamageInsetPixels;
    }

    private bool TipOverlapsActor(int id, in Arrow arrow)
    {
        // Enemy contact can extend beyond the body. Clear both before allowing another hit.
        int padding = Math.Max(0, 1 - ArrowDamageInset(id, ProjectileTuning(arrow)));
        return ArrowZoneContains(id, arrow.X, arrow.Y, padding);
    }

    // Both moving sides of an interception must use the same eligibility test.
    private bool CanInterceptProjectile(int slot, bool allowRicochet = false)
    {
        ref var shot = ref arrows[slot];
        return shot.Mode == 1 && (allowRicochet || shot.Ricochet == 0) && corpses[slot].Phase == CorpsePhase.None &&
            ActionTick >= shot.ImpactHoldUntil && !IsRecoverable(shot);
    }

    private void ArrowContact(int slot, int previousX, int previousY)
    {
        ref var arrow = ref arrows[slot];
        var settings = ProjectileTuning(arrow);
        // Ordinary contacts clear on separation. A shot can hit the same Sun Seal
        // only once per flight. A fresh launch, Perfect Block or slot reuse resets it.
        if (!Tuning.LegacyProjectileSafety && arrow.HitMask != 0)
            for (int id = 0; id < actors.Length; id++)
                if ((arrow.HitMask & (1 << id)) != 0 &&
                    !(actors[id].Kind == ArenaPieceKind.Colossus && SnapshotVersion >= 71) &&
                    !TipOverlapsActor(id, arrow))
                    arrow.HitMask &= ~(1 << id);

        if (arrow.Ricochet == 0 && IsSpear(arrow))
        {
            // A clash must never interrupt the spear's normal contact checks.
            if (!Tuning.LegacySpearPassThrough && CanInterceptProjectile(slot))
                foreach (ref var ring in chakrams.AsSpan(0, ConfiguredRingSlots))
                    SpearChakramContact(ref ring, arrow, ring.X, ring.Y, previousX, previousY);
        }
        else if (arrow.Ricochet == 0)
        {
            foreach (ref var ring in chakrams.AsSpan(0, ConfiguredRingSlots))
                if (ChakramArrowContact(ref ring, slot)) return;
        }
        if (CanInterceptBullet(slot))
        {
            bool drop = Tuning.LegacyBulletContacts && !IsSpear(arrow);
            if (BreakBulletsNear(arrow.X, arrow.Y, settings.ArrowTinkRadiusPixels, firstOnly: drop) && drop)
            {
                DropInterceptingArrow(ref arrow);
                return;
            }
        }
        if (IsRecoverable(arrow))
        {
            if (arrow.PickupDelay == 0)
                TryPickUpArrow(slot);
            return;
        }

        for (int id = 0; id < PlayerCount; id++)
        {
            if (IsProtectedFromOwnArrow(arrow, id) || !Tuning.LegacyProjectileSafety && (arrow.HitMask & (1 << id)) != 0 ||
                arrow.Owner < PlayerCount && arrow.Owner != id && !settings.TeammateDamage ||
                !GuardIntercepts(id, arrow.X, arrow.Y, arrow.Vx, arrow.Vy, blocksOnGlass: false)) continue;
            if (TryPerfectBlock(id, arrow.X, arrow.Y))
            {
                ReleaseCorpse(slot);
                ReflectArrow(id, ref arrow);
                // An immediate block inside a rack must leave its launch overlap
                // before the reflected shot can register a fresh armor contact.
                int launch = links[slot].Launcher - 1;
                if (launch >= PlayerCapacity && TipOverlapsActor(launch, arrow)) arrow.HitMask |= 1 << launch;
            }
            else
                ResolveArrowHit(slot, id, backShield: true);
            return;
        }

        for (int target = 0; target < actors.Length; target++)
        {
            ref Actor a = ref actors[target];
            if (!IsTangible(target) || IsFlyer(a.Kind) || a.Dash == 0 || a.CatchStop > 0 || !CanCollect(target, arrow) ||
                IsProtectedFromOwnArrow(arrow, target, catching: true) ||
                !ArrowBodyOverlapsPickup(target, arrow))
                continue;
            CatchArrow(target, slot);
            return;
        }

        for (int target = 0; target < actors.Length; target++)
        {
            ref Actor a = ref actors[target];
            int inset = ArrowDamageInset(target, settings);
            int tipRadius = Tuning.ExpandedArrowContact ? 1 : 0;
            if (!IsTangible(target) || (arrow.HitMask & (1 << target)) != 0 || IsProtectedFromOwnArrow(arrow, target) ||
                !ArrowZoneContains(target, arrow.X, arrow.Y, tipRadius - inset, strictOverlap: tipRadius != 0))
                continue;
            if (a.Kind == ArenaPieceKind.Collector && arrow.Owner >= PlayerCapacity) continue;
            bool dashCanStop = DashCanStopProjectile(target, arrow);
            if (dashCanStop && IsCatchProtected(a))
            {
                ResolveArrowHit(slot, target);
                return;
            }

            bool sameTeam = (arrow.Owner < PlayerCapacity) == (target < PlayerCapacity);
            bool teammateDamage = target < PlayerCapacity && settings.TeammateDamage;
            if (!IsArrowOwner(arrow, target) && sameTeam && !teammateDamage)
                continue;

            // Classify the side at contact, before a late-catch window can change the facing.
            if (a.Kind == ArenaPieceKind.ArmorArcher && HitsBackShield(target, arrow, previousX, previousY, inset - tipRadius))
            {
                ResolveArrowHit(slot, target, backShield: true);
                return;
            }
            if (dashCanStop && !IsFlyer(a.Kind) && ActionTick >= a.ProtectedUntil)
            {
                arrow.Mode = 3;
                arrow.PendingTarget = target;
                arrow.PendingUntil = ActionTick + Tuning.Player.HitGraceTicks;
            }
            else
                ResolveArrowHit(slot, target,
                    a.Kind == ArenaPieceKind.BellEye && BellEyeWeakHit(target, arrow, previousX, previousY));
            return;
        }
    }

    private bool DashCanStopProjectile(int target, Arrow arrow) =>
        !IsSpear(arrow) || UsesPeltast(target) || Tuning.LegacyDashBlocksSpears;

    private bool HitsBackShield(int target, Arrow arrow, int previousX, int previousY, int inset)
    {
        var actor = actors[target];
        int previousDy = Difference(actor.Y, previousY, Height);
        return Math.Sign(arrow.Vx) == actor.Facing && Difference(actor.X, previousX, Width) * actor.Facing < 0 &&
            previousDy >= -(BodyHeight(target, actor) - inset) * Scale && previousDy < -inset * Scale;
    }

    private bool IsArrowOwner(Arrow arrow, int target) =>
        arrow.Owner == target && arrow.OwnerGeneration == actors[target].Generation;

    private bool IsProtectedFromOwnArrow(Arrow arrow, int target, bool catching = false)
    {
        if (!IsArrowOwner(arrow, target)) return false;
        if (arrow.Cleared == 0) return true;
        // A dash can catch or deflect the shooter's own shot as soon as it clears them.
        if (!Tuning.LegacyDashContacts && actors[target].Dash > 0 && DashCanStopProjectile(target, arrow))
            return false;
        var settings = ProjectileTuning(arrow);
        return arrow.Cleared == TipClearOnly || !settings.ArrowSelfDamage ||
            (catching || Tuning.LegacyProjectileSafety) && arrow.Age < settings.ShooterGraceTicks && arrow.Wrapped == 0;
    }

    public static bool IsCatchProtected(Actor actor) => actor.Dash > 0 || actor.CatchStop > 0;

    private void ResolveArrowHit(int slot, int target, bool bellEyeWeakHit = false, bool backShield = false)
    {
        ref var arrow = ref arrows[slot];
        var settings = ProjectileTuning(arrow);
        arrow.Mode = 1;
        arrow.PendingTarget = arrow.PendingUntil = 0;
        if (!IsTangible(target))
            return;

        if (!Tuning.LegacyProjectileSafety)
            ReleaseCorpse(slot);
        var actor = actors[target];
        var response = ResolveComponent(target, new Strike(slot, IsSpear(arrow) ? ProjectileKind.Spear : ProjectileKind.Arrow,
            arrow.X, arrow.Y, arrow.Vx, arrow.Vy, IsArrowOwner(arrow, arrow.Owner) ? arrow.Owner : -1));
        if (response == ComponentResponse.Capture) return;
        bool guardian = response != ComponentResponse.Ignore;
        bool piercedHead = response == ComponentResponse.Damage;
        bool shielded = actor.Shield != 0;
        bool armored = actor.Kind == ArenaPieceKind.BellEye && !bellEyeWeakHit;
        bool protectedFromDamage = guardian && !piercedHead || backShield || armored || ActionTick < actor.ProtectedUntil ||
            (IsCatchProtected(actor) && DashCanStopProjectile(target, arrow));
        int height = BodyHeight(target, actor);
        if (!guardian && !protectedFromDamage)
        {
            bool pierces = !Tuning.LegacySpearContacts && IsSpear(arrow) &&
                target >= PlayerCapacity && actor.Kind != ArenaPieceKind.BellEye;
            Hurt(target, arrow.Vx, arrow.Vy, IsArrowOwner(arrow, arrow.Owner) ? arrow.Owner : -1, bellEyeWeakHit, pierces ? -1 : slot);
            if (shielded)
                actors[target].ProtectedUntil = ActionTick + Tuning.Player.ShieldProtectionTicks;
        }
        if (!Tuning.LegacyProjectileSafety || !protectedFromDamage && !shielded)
            arrow.HitMask |= 1 << target;
        bool survivingBossHit = piercedHead || actor.Kind == ArenaPieceKind.BellEye && actors[target].Health > 0 && !shielded && !protectedFromDamage;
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
                ReportImpact(backShield && UsesPeltast(target) ? ImpactKind.PeltastBlock : ImpactKind.Shield,
                    target, arrow.X, arrow.Y, arrow.Vx, arrow.Vy);
            }
            int dx = Difference(actor.X, arrow.X, Width);
            int dy = Difference(actor.Y - height * Scale / 2, arrow.Y, Height);
            if (actor.Kind == ArenaPieceKind.Collector && SnapshotVersion >= 74)
            {
                // A core rebound can be picked up normally. It never charges the lantern again.
                (arrow.Vx, arrow.Vy) = LanternReturn(slot, arrow.Owner, arrow.X, arrow.Y, IsSpear(arrow) ? 100 : 90);
                BeginDeflection(ref arrow, CoreReturn);
                arrow.DeflectUntil = ActionTick + 30;
                arrow.PickupDelay = 0;
                return;
            }
            if (actor.Kind == ArenaPieceKind.Colossus && SnapshotVersion >= 71)
            {
                // Skim out over the rim instead of hopping vertically back onto
                // the same plate. An underside hit sheds the shot down and away.
                int direction = dx == 0 ? (arrow.Vx < 0 ? -1 : 1) : Math.Sign(dx);
                int hop = SpeedPerTick(settings.ArrowShieldHopSpeed);
                arrow.Vx = direction * Math.Max(hop, SpeedPerTick(settings.ArrowShieldBounceSpeed));
                arrow.Vy = dy > 0 ? hop : -hop;
                BeginDeflection(ref arrow, SealRebound);
                return;
            }
            bool side = arrow.Vx != 0 && (arrow.Vy == 0 ||
                Math.Abs(dx) * height >= Math.Abs(dy) * BodyWidth(target));
            int rebound = (settings.ArrowShieldBounceSpeed * Scale / 60);
            arrow.Vx = side ? -Math.Sign(arrow.Vx) * rebound : Math.Sign(arrow.Vx) * rebound / 2;
            bool fromBelow = survivingBossHit && !side && dy > 0 && arrow.Vy < 0;
            arrow.Vy = (fromBelow ? 1 : -1) * settings.ArrowShieldHopSpeed * Scale / 60;
            BeginDeflection(ref arrow, survivingBossHit ? 3 : 1);
        }
    }

    private void TryPickUpArrow(int slot)
    {
        ref var arrow = ref arrows[slot];
        for (int player = 0; player < actors.Length; player++)
        {
            if (!IsTangible(player) || IsFlyer(actors[player].Kind) || !CanCollect(player, arrow) ||
                (arrow.Mode == 1 && IsArrowOwner(arrow, player) && (arrow.Cleared == 0 || arrow.Age < ProjectileTuning(arrow).ShooterGraceTicks)) ||
                (!ArrowBodyOverlapsPickup(player, arrow) && !TouchesPinnedBody(player, slot)))
                continue;
            ReleaseCorpse(slot);
            CollectArrow(player, slot);
            return;
        }
    }

    private void CollectArrow(int player, int slot)
    {
        actors[player].Ammo++;
        counters.Pickups++;
        Sounds |= WorldSound.Pickup;
        links[slot] = default;
        arrows[slot] = default;
    }

    private bool ArrowBodyOverlapsPickup(int player, Arrow arrow) =>
        ArrowBodyOverlapsActor(player, arrow, ProjectileTuning(arrow).ArrowPickupPaddingPixels);

    private bool ArrowBodyOverlapsActor(int player, Arrow arrow, int padding)
    {
        var settings = ProjectileTuning(arrow);
        const int normalScale = 1024;
        // Share the sprite's proportional tip anchor when testing the oriented
        // arrow body against the player's box.
        var actor = actors[player];
        int halfWidth = (BodyWidth(player) + 2 * padding) * Scale / 2;
        int halfHeight = (BodyHeight(player, actor) + 2 * padding) * Scale / 2;
        const long squaredScale = (long)normalScale * normalScale;
        long speed = IntegerSquareRoot((arrow.Vx * (long)arrow.Vx + arrow.Vy * (long)arrow.Vy) * squaredScale);
        int ux = speed == 0 ? normalScale : (int)(arrow.Vx * squaredScale / speed);
        int uy = speed == 0 ? 0 : (int)(arrow.Vy * squaredScale / speed);
        int arrowLength = settings.ArrowLengthPixels * Scale;
        int arrowHalfLength = arrowLength / 2;
        int arrowHalfThickness = settings.ArrowThicknessPixels * Scale / 2;
        int centerOffset = arrowLength * ArrowTuning.TipAnchorNumerator / ArrowTuning.TipAnchorDenominator - arrowHalfLength;
        int dx = Difference(actor.X, arrow.X, Width) - ux * centerOffset / normalScale;
        int dy = Difference(actor.Y - BodyHeight(player, actor) * Scale / 2, arrow.Y, Height)
            - uy * centerOffset / normalScale;
        int ax = Math.Abs(ux), ay = Math.Abs(uy);
        return Math.Abs(dx) * normalScale < halfWidth * normalScale + arrowHalfLength * ax + arrowHalfThickness * ay &&
            Math.Abs(dy) * normalScale < halfHeight * normalScale + arrowHalfLength * ay + arrowHalfThickness * ax &&
            Math.Abs(dx * ux + dy * uy) < halfWidth * ax + halfHeight * ay + arrowHalfLength * normalScale &&
            Math.Abs(dy * ux - dx * uy) < halfWidth * ay + halfHeight * ax + arrowHalfThickness * normalScale;
    }

    internal static long IntegerSquareRoot(long squared)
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

        for (int slot = 0; slot < arrows.Length; slot++)
        {
            if (Tuning.LegacyProjectileSafety && corpses[slot].Phase != CorpsePhase.None) continue;
            var arrow = arrows[slot];
            bool pending = arrow.Mode == 3 && arrow.PendingTarget == archer;
            if ((!pending && arrow.Mode != 1) || arrow.Owner >= PlayerCapacity || !DashCanStopProjectile(archer, arrow) || IsRecoverable(arrow) ||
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
        for (int slot = 0; slot < arrows.Length; slot++)
        {
            ref var arrow = ref arrows[slot];
            if (arrow.Mode == 3 && arrow.PendingTarget == target && ActionTick <= arrow.PendingUntil &&
                CanCollect(target, arrow))
            {
                CatchArrow(target, slot);
                return;
            }
        }
    }

    private void CatchArrow(int target, int caughtSlot)
    {
        var arrow = arrows[caughtSlot];
        ReleaseCorpse(caughtSlot);
        links[caughtSlot] = default;
        arrows[caughtSlot] = default;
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
        for (int slot = 0; slot < arrows.Length; slot++)
            if (arrows[slot].Mode == 3 && arrows[slot].PendingTarget == target)
                ResolveArrowHit(slot, target);
    }

    private bool ActorContains(int id, int x, int y) => ArrowZoneContains(id, x, y, 0);

    private bool ArrowZoneContains(int id, int x, int y, int padding, bool strictOverlap = false)
    {
        Actor a = actors[id];
        int dx = Difference(a.X, x, Width);
        if (a.Kind == ArenaPieceKind.Collector)
            return CollectorPartAt(id, x, y, padding) >= 0;
        if (a.Kind == ArenaPieceKind.Colossus)
        {
            int radius = (HeadRadius + padding) * Scale;
            int offset = Difference(a.Y - HeadRadius * Scale, y, Height);
            return (long)dx * dx + (long)offset * offset < (long)radius * radius;
        }
        int dy = Difference(a.Y, y, Height);
        int halfWidth = BodyWidth(id) * Scale / 2 + padding * Scale;
        int edge = strictOverlap ? 1 : 0;
        return dx >= -halfWidth + edge && dx < halfWidth &&
            dy >= -(BodyHeight(id, a) + padding) * Scale + edge && dy < padding * Scale;
    }
}
