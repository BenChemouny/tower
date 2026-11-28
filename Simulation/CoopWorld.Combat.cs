using System;

namespace Tower;

public sealed partial class CoopWorld
{
    private bool Fire(int owner, int dx, int dy)
    {
        if (dx == 0 && dy == 0)
            return false;
        int slot = Array.FindIndex(Arrows, arrow => arrow.Mode == 0);
        if (slot < 0)
            return false;
        Actor a = Actors[owner];
        int speed = Tuning.Arrows.ArrowLaunchSpeed * Scale / 60;
        if (dx != 0 && dy != 0)
            speed = speed * 181 / 256;
        Arrows[slot] = new Arrow { Mode = 1, Owner = owner, OwnerGeneration = a.Generation, X = a.X, Y = Wrap(a.Y - ArrowOriginHeight(owner, a) * Scale, Height * Scale),
            Vx = dx * speed, Vy = dy * speed };
        ref Arrow shot = ref Arrows[slot];
        // Move the tip to the muzzle in pixel steps. A point-blank target or wall
        // can stop this advance, and ordinary collision will handle that impact.
        int muzzleSteps = Math.Min(dx == 0 ? int.MaxValue : (BodyWidth(owner) + 1) / 2,
            dy == 0 ? int.MaxValue : dy < 0 ? BodyHeight(owner, a) - ArrowOriginHeight(owner, a) : ArrowOriginHeight(owner, a));
        for (int step = 0; step < muzzleSteps; step++)
        {
            int x = Wrap(shot.X + dx * Scale, Width * Scale);
            int y = Wrap(shot.Y + dy * Scale, Height * Scale);
            if (FindArrowTerrain(x, y, shot.Y) >= 0 || OtherActorContains(owner, x, y))
                break;
            TriggerCrushersFromArrow(x, y);
            shot.X = x;
            shot.Y = y;
        }
        shot.Cleared = ActorContains(owner, shot.X, shot.Y) ? 0 : 1;
        ApplySeeking(ref shot, launching: true);
        Stats.Shots++;
        Sounds |= WorldSound.Bow;
        if (owner >= PlayerCapacity)
            Stats.EnemyShots++;
        return true;
    }

    private bool OtherActorContains(int owner, int x, int y)
    {
        for (int id = 0; id < Actors.Length; id++)
            if (id != owner && IsTangible(id) && ActorContains(id, x, y))
                return true;
        return false;
    }

    private void EnemyShot(int id)
    {
        Actor a = Actors[id];
        if (!IsTangible(id) || a.Ammo == 0)
            return;
        int target = Nearest(a.X, a.Y, 0, PlayerCount);
        if (target < 0)
            return;
        int dx = Difference(a.X, Actors[target].X, Width);
        int dy = Difference(a.Y, Actors[target].Y, Height);
        int x = Math.Abs(dx) * 2 < Math.Abs(dy) ? 0 : Math.Sign(dx);
        int y = Math.Abs(dy) * 2 < Math.Abs(dx) ? 0 : Math.Sign(dy);
        if ((x != 0 || y != 0) && Fire(id, x, y))
            Actors[id].Ammo--;
    }

    private int Nearest(int x, int y, int first, int end)
    {
        int best = -1;
        long bestDistance = long.MaxValue;
        for (int i = first; i < end; i++)
        {
            Actor a = Actors[i];
            if (!IsTangible(i))
                continue;
            long dx = Difference(x, a.X, Width), dy = Difference(y, a.Y - ArrowOriginHeight(i, a) * Scale, Height);
            long distance = dx * dx + dy * dy;
            if (distance < bestDistance)
            {
                best = i;
                bestDistance = distance;
            }
        }
        return best;
    }

    private void StepArrows()
    {
        for (int i = 0; i < Arrows.Length; i++)
        {
            ref Arrow a = ref Arrows[i];
            if (a.Mode == 0 || ActionTick < a.ImpactHoldUntil)
                continue;
            if (a.Mode == 3)
            {
                if (ActionTick >= a.PendingUntil)
                    ResolveArrowHit(ref a, a.PendingTarget);
                continue;
            }
            if (a.Mode == 2)
            {
                if (a.SupportTile != 0)
                {
                    var support = Tiles[a.SupportTile - 1];
                    int supportedY = support.Y + a.SupportOffsetY;
                    a.X = Wrap(support.X + a.SupportOffsetX, Width * Scale);
                    a.Y = Wrap(supportedY, Height * Scale);
                    if (support.Mode == 3)
                    {
                        if (a.Y != supportedY)
                        {
                            a.Wrapped = 1;
                            Stats.Wraps++;
                        }
                        DropArrow(ref a);
                        continue;
                    }
                }
                a.Rest = Math.Min(12, a.Rest + 1);
                if (a.Rest >= 12)
                    TryPickUpArrow(ref a);
                continue;
            }

            if (a.PickupDelay > 0)
                a.PickupDelay--;
            if (a.Ricochet != 0)
            {
                bool bellEyeArmor = a.Ricochet == 4;
                int drag = bellEyeArmor ? BellEyeArmorDragPercent : Tuning.Arrows.ArrowBounceHorizontalDragPercent;
                int gravity = bellEyeArmor ? ArrowGravityStep * 3 / 2 : ArrowGravityStep;
                a.Vx = a.Vx * (100 - drag) / 100;
                a.Vy = Math.Min(ArrowFallLimit, a.Vy + gravity);
                if (a.Harmless > 0 && a.Vy > 0)
                    a.Harmless = Math.Max(0, a.Harmless - a.Vy);
                continue;
            }

            a.Age = Math.Min(MaxArrowAge, a.Age + 1);
            if (a.Age > Tuning.Arrows.ArrowBurstTicks)
            {
                if (a.SeekTarget > 0)
                    a.SeekTarget = 0;
                a.Vy = Math.Min(ArrowFallLimit, a.Vy + ArrowGravityStep);
            }
            else if (a.Age > 1)
                ApplySeeking(ref a);
        }

        // Shared substeps keep opposing arrows from skipping each other.
        const int steps = 12;
        Span<(int X, int Y)> previousTips = stackalloc (int, int)[ArrowCapacity];
        for (int step = 0; step < steps; step++)
        {
            for (int i = 0; i < Arrows.Length; i++)
            {
                ref Arrow a = ref Arrows[i];
                if (a.Mode != 1 || ActionTick < a.ImpactHoldUntil)
                    continue;
                previousTips[i] = (a.X, a.Y);
                int x = a.X + Slice(a.Vx, step, steps);
                int y = a.Y + Slice(a.Vy, step, steps);
                x = Wrap(x, Width * Scale);
                y = Wrap(y, Height * Scale);
                int supportTile = FindArrowTerrain(x, y, a.Y);
                if (supportTile >= 0)
                {
                    if (TrySkimTerrain(ref a, x, y))
                        continue;
                    if (supportTile != 0 && Arena.Dynamic[supportTile - 1].Kind == ArenaPieceKind.Breakable &&
                        ++Tiles[supportTile - 1].BreakHits == 3)
                    {
                        int index = supportTile - 1;
                        ref var tile = ref Tiles[index];
                        tile.Mode = 3;
                        Stats.BrokenTiles++;
                        Sounds |= WorldSound.Break;
                        impacts.Add(new WorldImpact(ImpactKind.BreakableShatter,
                            tile.X + TileWidth(index) * Scale / 2, tile.Y + TileHeight(index) * Scale / 2, 0, -Scale));
                        DropArrow(ref a);
                    }
                    else
                    {
                        a.Mode = 2;
                        Sounds |= WorldSound.Terrain;
                        a.SupportTile = supportTile;
                        if (supportTile != 0)
                        {
                            a.SupportOffsetX = Difference(Tiles[supportTile - 1].X, a.X, Width);
                            a.SupportOffsetY = a.Y - Tiles[supportTile - 1].Y;
                        }
                    }
                    continue;
                }
                MoveArrowTip(ref a, x, y);
            }

            Tink();
            for (int i = 0; i < Arrows.Length; i++)
                if (Arrows[i].Mode == 1 && ActionTick >= Arrows[i].ImpactHoldUntil)
                    ArrowContact(ref Arrows[i], previousTips[i].X, previousTips[i].Y);
        }
    }

    private bool TrySkimTerrain(ref Arrow arrow, int x, int y)
    {
        int skim = Tuning.Arrows.ArrowTerrainSkimPercent;
        if (skim == 0 || arrow.Vx == 0 || arrow.Vy == 0 || arrow.Ricochet != 0)
            return false;

        int vx = Math.Abs(arrow.Vx), vy = Math.Abs(arrow.Vy);
        if (vy * 100 <= vx * skim && FindArrowTerrain(x, arrow.Y, arrow.Y) < 0)
        {
            MoveArrowTip(ref arrow, x, arrow.Y);
            arrow.Vy = 0;
        }
        else if (vx * 100 <= vy * skim && FindArrowTerrain(arrow.X, y, arrow.Y) < 0)
        {
            MoveArrowTip(ref arrow, arrow.X, y);
            arrow.Vx = 0;
        }
        else
            return false;

        // Do not let an active seek lock steer straight back into the surface.
        arrow.SeekTarget = -1;
        return true;
    }

    private void MoveArrowTip(ref Arrow arrow, int x, int y)
    {
        if (x != arrow.X || y != arrow.Y)
            TriggerCrushersFromArrow(x, y);
        if (Math.Abs(x - arrow.X) > Width * Scale / 2 || Math.Abs(y - arrow.Y) > Height * Scale / 2)
        {
            arrow.Wrapped = 1;
            Stats.Wraps++;
        }
        arrow.X = x;
        arrow.Y = y;
        if (!IsArrowOwner(arrow, arrow.Owner) || !ActorContains(arrow.Owner, x, y))
            arrow.Cleared = 1;
    }

    private void ApplySeeking(ref Arrow arrow, bool launching = false)
    {
        int range = launching ? Tuning.Arrows.ArrowLaunchAssistRange : Tuning.Arrows.ArrowSeekingRange;
        int turnCap = launching ? Tuning.Arrows.ArrowLaunchAssistTurn : Tuning.Arrows.ArrowSeekTurn;
        if (!Seeking || range == 0 || turnCap == 0 || arrow.SeekTarget < 0)
            return;

        int first = arrow.Owner < PlayerCapacity && !Arena.PvP ? PlayerCapacity : 0;
        int end = arrow.Owner < PlayerCapacity ? Actors.Length : PlayerCount;
        int locked = arrow.SeekTarget - 1;
        if (!launching && locked >= first && locked < end &&
            SeekCandidate(arrow, locked, range, turnCap, launching, out _, out int lockedTurn))
        {
            Steer(ref arrow, lockedTurn);
            return;
        }

        int best = -1, turn = 0;
        long bestDistance = long.MaxValue;
        for (int i = first; i < end; i++)
            if (SeekCandidate(arrow, i, range, turnCap, launching, out long distance, out int candidateTurn) &&
                distance < bestDistance)
            {
                best = i;
                bestDistance = distance;
                turn = candidateTurn;
            }
        if (!launching)
            arrow.SeekTarget = best + 1;
        Steer(ref arrow, turn);
    }

    private bool SeekCandidate(Arrow arrow, int target, int range, int turnCap, bool launching,
        out long distance, out int turn)
    {
        distance = 0;
        turn = 0;
        var actor = Actors[target];
        if (IsArrowOwner(arrow, target) || !IsTangible(target) || (arrow.HitMask & (1 << target)) != 0)
            return false;
        int dx = Difference(arrow.X, actor.X, Width);
        int dy = Difference(arrow.Y, actor.Y - ArrowOriginHeight(target, actor) * Scale, Height);
        distance = (long)dx * dx + (long)dy * dy;
        long dot = (long)dx * arrow.Vx + (long)dy * arrow.Vy;
        long cross = (long)dy * arrow.Vx - (long)dx * arrow.Vy;
        if (distance > (long)range * range * Scale * Scale || dot <= 0 ||
            (launching ? Math.Abs(cross) * 2 > dot : Math.Abs(cross) * 4 > dot * 3) ||
            !ArrowPathClear(arrow.X, arrow.Y, dx, dy))
            return false;
        turn = (int)Math.Clamp(cross * 1024 / dot, -turnCap, turnCap);
        return true;
    }

    private bool ArrowPathClear(int x, int y, int dx, int dy, bool blocksOnGlass = false)
    {
        int steps = (Math.Max(Math.Abs(dx), Math.Abs(dy)) + Scale - 1) / Scale;
        int previousY = y;
        for (int i = 1; i <= steps; i++)
        {
            int nextY = Wrap(y + dy * i / steps, Height * Scale);
            if (FindArrowTerrain(Wrap(x + dx * i / steps, Width * Scale), nextY, previousY, blocksOnGlass) >= 0)
                return false;
            previousY = nextY;
        }
        return true;
    }

    private void Steer(ref Arrow arrow, int turn)
    {
        if (turn == 0)
            return;

        // Rotate by atan(turn / 1024) while preserving speed to fixed-point precision.
        long length = IntegerSquareRoot(((long)1024 * 1024 + turn * turn) << 20);
        int vx = arrow.Vx, vy = arrow.Vy;
        int RoundedComponent(long component) =>
            (int)((component * 1024 + Math.Sign(component) * (length / 2)) / length);
        arrow.Vx = RoundedComponent(1024L * vx - turn * vy);
        arrow.Vy = RoundedComponent(1024L * vy + turn * vx);
    }

    private void DropArrow(ref Arrow arrow)
    {
        arrow.Mode = 1;
        arrow.Vx = arrow.Vy = 0;
        arrow.Age = MaxArrowAge;
        arrow.SeekTarget = -1; // An arrow falling from terrain does not resume seeking.
        arrow.Rest = arrow.SupportTile = arrow.SupportOffsetX = arrow.SupportOffsetY = 0;
    }

    // -1 is empty, 0 is permanent terrain, and positive values identify a tile.
    private int FindArrowTerrain(int x, int y, int previousY, bool blocksOnGlass = false)
    {
        if (blocksOnGlass)
            foreach (var tile in Arena.MoonGlass)
                if (InRect(x, y, tile))
                    return 0;
        foreach (var tile in Arena.Solids)
            if (InRect(x, y, tile))
                return 0;
        foreach (var platform in Arena.OneWays)
        {
            int top = platform.Top * Scale;
            if (previousY <= top && y >= top && Difference(previousY, y, Height) > 0 &&
                x >= platform.Left * Scale && x < platform.Right * Scale)
                return 0;
        }
        for (int i = 0; i < Arena.Dynamic.Length; i++)
            if (Tiles[i].Mode != 3 && ArrowInTile(i, x, y))
                return i + 1;
        return -1;
    }

    private int ArrowGravityStep => (Tuning.Arrows.ArrowGravity * Scale + 1800) / 3600;
    private int LethalArrowSpeed => (Tuning.Arrows.ArrowLethalSpeed * Scale + 59) / 60;
    private int ShieldBounceSpeed => Tuning.Arrows.ArrowShieldBounceSpeed * Scale / 60;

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

    private void ArrowContact(ref Arrow arrow, int previousX, int previousY)
    {
        if (IsRecoverable(arrow))
        {
            if (arrow.PickupDelay == 0)
                TryPickUpArrow(ref arrow);
            return;
        }

        for (int target = 0; target < Actors.Length; target++)
        {
            ref Actor a = ref Actors[target];
            if (!IsTangible(target) || IsFlyer(a.Kind) || a.Dash == 0 || a.CatchStop > 0 || a.Ammo >= Tuning.Player.ArrowInventoryCapacity || IsProtectedFromOwnArrow(arrow, target) ||
                !ArrowBodyOverlapsPickup(target, arrow))
                continue;
            var caught = arrow;
            arrow = default;
            CatchArrow(target, caught);
            return;
        }

        for (int target = 0; target < Actors.Length; target++)
        {
            ref Actor a = ref Actors[target];
            int inset = !IsFlyer(a.Kind) ? Tuning.Arrows.ArrowDamageInsetPixels : 0;
            if (!IsTangible(target) || (arrow.HitMask & (1 << target)) != 0 || IsProtectedFromOwnArrow(arrow, target) ||
                !ArrowZoneContains(target, arrow.X, arrow.Y, -inset))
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

    private bool IsArrowOwner(Arrow arrow, int target) =>
        arrow.Owner == target && arrow.OwnerGeneration == Actors[target].Generation;

    private bool IsProtectedFromOwnArrow(Arrow arrow, int target) =>
        IsArrowOwner(arrow, target) && (!Tuning.Arrows.ArrowSelfDamage || arrow.Cleared == 0 || arrow.Age < Tuning.Arrows.ShooterGraceTicks && arrow.Wrapped == 0);

    public static bool IsCatchProtected(Actor actor) => actor.Dash > 0 || actor.CatchStop > 0;

    private void ResolveArrowHit(ref Arrow arrow, int target, bool bellEyeWeakHit = false)
    {
        arrow.Mode = 1;
        arrow.PendingTarget = arrow.PendingUntil = 0;
        if (!IsTangible(target))
            return;

        var actor = Actors[target];
        bool shielded = actor.Shield != 0;
        bool armored = actor.Kind == ArenaPieceKind.BellEye && !bellEyeWeakHit;
        bool protectedFromDamage = armored || ActionTick < actor.ProtectedUntil || IsCatchProtected(actor);
        int height = BodyHeight(target, actor);
        if (!protectedFromDamage)
        {
            Hurt(target, arrow.Vx, arrow.Vy, IsArrowOwner(arrow, arrow.Owner) ? arrow.Owner : -1, bellEyeWeakHit);
            if (shielded)
                Actors[target].ProtectedUntil = ActionTick + Tuning.Player.ShieldProtectionTicks;
            else
                arrow.HitMask |= 1 << target;
        }
        bool survivingBossHit = actor.Kind == ArenaPieceKind.BellEye && Actors[target].Health > 0 && !shielded && !protectedFromDamage;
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
        for (int player = 0; player < Actors.Length; player++)
        {
            if (!IsTangible(player) || IsFlyer(Actors[player].Kind) || Actors[player].Ammo >= Tuning.Player.ArrowInventoryCapacity ||
                (arrow.Mode == 1 && IsArrowOwner(arrow, player) && (arrow.Cleared == 0 || arrow.Age < Tuning.Arrows.ShooterGraceTicks)) ||
                !ArrowBodyOverlapsPickup(player, arrow))
                continue;
            Actors[player].Ammo = Actors[player].Ammo + 1;
            Stats.Pickups++;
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
        var actor = Actors[player];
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
        var actor = Actors[archer];
        if (!IsTangible(archer) || actor.Cooldown != 0 || actor.Dash != 0)
            return false;

        foreach (var arrow in Arrows)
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
        if (Actors[target].Ammo >= Tuning.Player.ArrowInventoryCapacity)
            return;
        foreach (ref Arrow arrow in Arrows.AsSpan())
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
        ref Actor a = ref Actors[target];
        a.Ammo++;
        ReportImpact(ImpactKind.Catch, target, arrow.X, arrow.Y, arrow.Vx, arrow.Vy);
        if (a.CatchStop == 0)
        {
            a.CatchVx = a.Vx;
            a.CatchVy = a.Vy;
        }
        a.Vx = a.Vy = a.JumpHold = 0;
        EndDodge(ref a, false);
        a.CatchStop = Tuning.Player.CatchStopTicks;
        Stats.Catches++;
        Sounds |= WorldSound.Catch;

        // Resolve arrows already in the late-catch window while this catch protects the actor.
        foreach (ref Arrow pending in Arrows.AsSpan())
            if (pending.Mode == 3 && pending.PendingTarget == target)
                ResolveArrowHit(ref pending, target);
    }

    private void Tink()
    {
        for (int i = 0; i < Arrows.Length; i++)
        {
            ref Arrow a = ref Arrows[i];
            if (a.Mode != 1 || ActionTick < a.ImpactHoldUntil || a.Cleared == 0 || IsRecoverable(a))
                continue;
            for (int j = i + 1; j < Arrows.Length; j++)
            {
                ref Arrow b = ref Arrows[j];
                if (b.Mode != 1 || ActionTick < b.ImpactHoldUntil || b.Cleared == 0 || IsRecoverable(b) || (a.Owner == b.Owner && a.OwnerGeneration == b.OwnerGeneration) ||
                    (long)a.Vx * b.Vx + (long)a.Vy * b.Vy >= 0)
                    continue;
                int dx = Difference(a.X, b.X, Width);
                int dy = Difference(a.Y, b.Y, Height);
                int radius = Tuning.Arrows.ArrowTinkRadiusPixels * Scale;
                if (Math.Abs(dx) > radius || Math.Abs(dy) > radius ||
                    (long)dx * (b.Vx - a.Vx) + (long)dy * (b.Vy - a.Vy) > 0)
                    continue;
                int middleX = Wrap(a.X + dx / 2, Width * Scale);
                int middleY = Wrap(a.Y + dy / 2, Height * Scale);
                impacts.Add(new WorldImpact(ImpactKind.Tink, middleX, middleY, a.Vx, a.Vy,
                    target: i, source: j, firstArrow: a, secondArrow: b));
                int separation = Math.Sign(Difference(a.X, b.X, Width));
                if (separation == 0)
                    separation = a.Vx < b.Vx ? -1 : 1;
                int speed = Tuning.Arrows.ArrowTinkBounceSpeed * Scale / 60;
                a.Vx = -separation * speed;
                b.Vx = separation * speed;
                a.Vy = b.Vy = -Tuning.Arrows.ArrowTinkHopSpeed * Scale / 60;
                BeginDeflection(ref a, 2);
                BeginDeflection(ref b, 2);
                Stats.Tinks++;
                Sounds |= WorldSound.Tink;
                break;
            }
        }
    }

    private void ClearArrowHitHistory(int id)
    {
        foreach (ref Arrow arrow in Arrows.AsSpan())
        {
            if (arrow.Mode == 3 && arrow.PendingTarget == id)
            {
                DropArrow(ref arrow);
                arrow.PendingTarget = arrow.PendingUntil = 0;
            }
            arrow.HitMask &= ~(1 << id);
            if (arrow.SeekTarget == id + 1)
                arrow.SeekTarget = 0;
        }
    }

    private void Hurt(int target, int vx = 0, int vy = Scale, int source = -1, bool bellEyeWeakHit = false)
    {
        ref Actor a = ref Actors[target];
        if (!IsTangible(target))
            return;
        if (a.Kind == ArenaPieceKind.BellEye && !bellEyeWeakHit)
        {
            PushBellEye(target, vx, vy);
            ReportImpact(ImpactKind.Shield, target, a.X, Wrap(a.Y - BodyHeight(target, a) * Scale, Height * Scale), vx, vy);
            Sounds |= WorldSound.Shield;
            return;
        }
        Stats.Hits++;
        if (a.Shield > 0)
        {
            ReportImpact(ImpactKind.Shield, target, a.X, a.Y - BodyHeight(target, a) * Scale / 2, vx, vy);
            a.Shield--;
            if (Tuning.Player.ShieldRecoilPercent != 0 || Tuning.Player.ShieldRecoilLiftSpeed != 0)
            {
                a.Vx = vx * Tuning.Player.ShieldRecoilPercent / 100;
                a.Vy = Math.Min(vy * Tuning.Player.ShieldRecoilPercent / 100, -Tuning.Player.ShieldRecoilLiftSpeed * Scale / 60);
                a.JumpHold = a.Aiming = 0;
            }
            Sounds |= WorldSound.Shield;
        }
        else if (a.Kind == ArenaPieceKind.BellEye && --a.Health > 0)
        {
            var tuning = Tuning.Enemies.BellEye;
            a.StaggerUntil = ActionTick + tuning.StaggerTicks + 1;
            int afterHurt = ActionTick + Math.Max(BellEyeHurtFrames * BellEyeFrameTicks, tuning.CooldownTicks);
            if (a.FlyerTarget == 0)
                a.FlyerAttackTick = Math.Max(a.FlyerAttackTick, afterHurt);
            ReportImpact(ImpactKind.EnemyHurt, target, a.X, a.Y, vx, vy, source);
            Sounds |= WorldSound.Hit;
        }
        else
            Kill(target, vx, vy, source);
    }

    private void Kill(int target, int vx = 0, int vy = Scale, int source = -1)
    {
        ref Actor actor = ref Actors[target];
        ReportImpact(ImpactKind.Defeat, target, actor.X, actor.Y - BodyHeight(target, actor) * Scale / 2,
            vx, vy, source);
        Sounds |= WorldSound.Hit;
        actor.Shield = actor.Health = 0;
        if (actor.Kind == ArenaPieceKind.BellEye)
        {
            actor.FlyerTarget = 0;
            actor.FlyerAttackTick = ActionTick;
        }
        actor.Respawn = target < PlayerCapacity ? ActionTick + 90 : int.MaxValue;
    }

    private bool ActorContains(int id, int x, int y) => ArrowZoneContains(id, x, y, 0);

    private bool ArrowZoneContains(int id, int x, int y, int padding)
    {
        Actor a = Actors[id];
        int dx = Difference(a.X, x, Width);
        int dy = Difference(a.Y, y, Height);
        int halfWidth = BodyWidth(id) * Scale / 2 + padding * Scale;
        return dx >= -halfWidth && dx < halfWidth &&
            dy >= -(BodyHeight(id, a) + padding) * Scale && dy < padding * Scale;
    }
}
