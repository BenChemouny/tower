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
        int speed = Tuning.ArrowLaunchSpeed * Scale / 60;
        if (dx != 0 && dy != 0)
            speed = speed * 181 / 256;
        Arrows[slot] = new Arrow { Mode = 1, Owner = owner, X = a.X, Y = Wrap(a.Y - ArrowOriginHeight(owner, a) * Scale, Height * Scale),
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
            shot.X = x;
            shot.Y = y;
        }
        shot.Cleared = ActorContains(owner, shot.X, shot.Y) ? 0 : 1;
        Stats.Shots++;
        Sounds |= WorldSound.Bow;
        if (owner >= 2)
            Stats.EnemyShots++;
        return true;
    }

    private bool OtherActorContains(int owner, int x, int y)
    {
        for (int id = 0; id < Actors.Length; id++)
            if (id != owner && Actors[id].Respawn == 0 && ActorContains(id, x, y))
                return true;
        return false;
    }

    private void EnemyShot(int id)
    {
        Actor a = Actors[id];
        if (a.Respawn != 0 || a.Ammo == 0)
            return;
        int target = Nearest(a.X, a.Y, 0, 2);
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
            if (a.Respawn != 0)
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
            if (a.Mode == 0)
                continue;
            if (a.Mode == 3)
            {
                if (Tick >= a.PendingUntil)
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
                a.Vx = a.Vx * (100 - Tuning.ArrowBounceHorizontalDragPercent) / 100;
                a.Vy = Math.Min(ArrowFallLimit, a.Vy + ArrowGravityStep);
                if (a.Harmless > 0 && a.Vy > 0)
                    a.Harmless = Math.Max(0, a.Harmless - a.Vy);
                continue;
            }

            a.Age = Math.Min(MaxArrowAge, a.Age + 1);
            if (a.Age > Tuning.ArrowBurstTicks)
            {
                ApplySeeking(ref a);
                a.Vy = Math.Min(ArrowFallLimit, a.Vy + ArrowGravityStep);
            }
        }

        // Shared substeps keep opposing arrows from skipping each other.
        const int steps = 12;
        for (int step = 0; step < steps; step++)
        {
            for (int i = 0; i < Arrows.Length; i++)
            {
                ref Arrow a = ref Arrows[i];
                if (a.Mode != 1)
                    continue;
                int x = a.X + Slice(a.Vx, step, steps);
                int y = a.Y + Slice(a.Vy, step, steps);
                if (x < 0 || x >= Width * Scale || y < 0 || y >= Height * Scale)
                {
                    a.Wrapped = 1;
                    Stats.Wraps++;
                }
                x = Wrap(x, Width * Scale);
                y = Wrap(y, Height * Scale);
                int supportTile = FindArrowTerrain(x, y, a.Y);
                if (supportTile >= 0)
                {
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
                a.X = x;
                a.Y = y;
                if (!ActorContains(a.Owner, x, y))
                    a.Cleared = 1;
            }

            Tink();
            for (int i = 0; i < Arrows.Length; i++)
                if (Arrows[i].Mode == 1)
                    ArrowContact(ref Arrows[i]);
        }
    }

    private void ApplySeeking(ref Arrow arrow)
    {
        if (!Seeking || Tuning.ArrowSeekTurn == 0 || arrow.SeekTarget < 0)
            return;
        int first = arrow.Owner < GroundEnemy ? GroundEnemy : 0;
        int end = arrow.Owner < GroundEnemy ? Actors.Length : GroundEnemy;
        int locked = arrow.SeekTarget - 1;
        if (locked >= first && locked < end && SeekCandidate(arrow, locked, out _, out int lockedTurn))
        {
            Steer(ref arrow, lockedTurn);
            return;
        }

        int best = -1, bestDistance = int.MaxValue, turn = 0;
        for (int i = first; i < end; i++)
            if (SeekCandidate(arrow, i, out int distance, out int candidateTurn) && distance < bestDistance)
            {
                best = i;
                bestDistance = distance;
                turn = candidateTurn;
            }
        arrow.SeekTarget = best + 1;
        Steer(ref arrow, turn);
    }

    private bool SeekCandidate(Arrow arrow, int target, out int distance, out int turn)
    {
        distance = turn = 0;
        var actor = Actors[target];
        if (actor.Respawn != 0 || (arrow.HitMask & (1 << target)) != 0)
            return false;
        int dx = Difference(arrow.X, actor.X, Width);
        int dy = Difference(arrow.Y, actor.Y - ArrowOriginHeight(target, actor) * Scale, Height);
        int x = dx / Scale, y = dy / Scale;
        distance = x * x + y * y;
        int dot = x * arrow.Vx + y * arrow.Vy;
        int cross = y * arrow.Vx - x * arrow.Vy;
        if (distance > Tuning.ArrowSeekingRange * Tuning.ArrowSeekingRange ||
            dot <= 0 || Math.Abs(cross) * 4 > dot * 3 || !ArrowPathClear(arrow.X, arrow.Y, dx, dy))
            return false;
        turn = Math.Clamp(cross / 1400, -Tuning.ArrowSeekTurn, Tuning.ArrowSeekTurn);
        return true;
    }

    private bool ArrowPathClear(int x, int y, int dx, int dy)
    {
        int steps = (Math.Max(Math.Abs(dx), Math.Abs(dy)) + Scale - 1) / Scale;
        int previousY = y;
        for (int i = 1; i <= steps; i++)
        {
            int nextY = Wrap(y + dy * i / steps, Height * Scale);
            if (FindArrowTerrain(Wrap(x + dx * i / steps, Width * Scale), nextY, previousY) >= 0)
                return false;
            previousY = nextY;
        }
        return true;
    }

    private void Steer(ref Arrow arrow, int turn)
    {
        int vx = arrow.Vx;
        int steeringLimit = Math.Max(Tuning.ArrowLaunchSpeed, Tuning.ArrowTerminalSpeed) * Scale / 60;
        arrow.Vx = Math.Clamp(arrow.Vx - turn * arrow.Vy / 1024, -steeringLimit, steeringLimit);
        arrow.Vy = Math.Clamp(arrow.Vy + turn * vx / 1024, -steeringLimit, steeringLimit);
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
    private int FindArrowTerrain(int x, int y, int previousY)
    {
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

    private int ArrowGravityStep => (Tuning.ArrowGravity * Scale + 1800) / 3600;
    private int LethalArrowSpeed => (Tuning.ArrowLethalSpeed * Scale + 59) / 60;
    private int ShieldBounceSpeed => Tuning.ArrowShieldBounceSpeed * Scale / 60;

    private bool IsRecoverable(Arrow arrow)
    {
        if (arrow.Ricochet != 0 && (Tick < arrow.DeflectUntil || arrow.Harmless != 0 ||
            arrow.Vy * 60 < Tuning.ArrowDeflectionLethalFallSpeed * Scale ||
            arrow.Ricochet == 1 && !Tuning.ShieldDeflectionsCanRearm))
            return true;
        return arrow.Vx * arrow.Vx + arrow.Vy * arrow.Vy < LethalArrowSpeed * LethalArrowSpeed;
    }

    private void BeginDeflection(ref Arrow arrow, int kind)
    {
        arrow.Ricochet = kind; // 1: shield or armor, 2: arrow clash.
        arrow.Harmless = Tuning.DeflectedFallDistance * Scale;
        arrow.DeflectUntil = Tick + Tuning.ArrowDeflectionGraceTicks;
        arrow.PickupDelay = Tuning.ArrowDeflectionGraceTicks;
        arrow.SeekTarget = 0;
        arrow.Age = MaxArrowAge;
    }

    private void ArrowContact(ref Arrow arrow)
    {
        if (IsRecoverable(arrow))
        {
            if (arrow.PickupDelay == 0)
                TryPickUpArrow(ref arrow);
            return;
        }

        for (int target = 0; target < FirstFlyer; target++)
        {
            ref Actor a = ref Actors[target];
            if (a.Respawn != 0 || a.Dash == 0 || a.Ammo >= Tuning.ArrowInventoryCapacity || IsProtectedFromOwnArrow(arrow, target) ||
                !ArrowBodyOverlapsPickup(target, arrow))
                continue;
            CatchArrow(target, arrow);
            arrow = default;
            return;
        }

        for (int target = 0; target < Actors.Length; target++)
        {
            ref Actor a = ref Actors[target];
            int inset = !IsFlyer(target) ? Tuning.ArrowDamageInsetPixels : 0;
            if (a.Respawn != 0 || (arrow.HitMask & (1 << target)) != 0 || IsProtectedFromOwnArrow(arrow, target) ||
                !ArrowZoneContains(target, arrow.X, arrow.Y, -inset))
                continue;
            bool sameTeam = (arrow.Owner < GroundEnemy) == (target < GroundEnemy);
            bool teammateDamage = target < GroundEnemy && Tuning.TeammateDamage;
            if (arrow.Owner != target && sameTeam && !teammateDamage)
                continue;

            if (target < FirstFlyer)
            {
                arrow.Mode = 3;
                arrow.PendingTarget = target;
                arrow.PendingUntil = Tick + Tuning.HitGraceTicks;
            }
            else
                ResolveArrowHit(ref arrow, target);
            return;
        }
    }

    private bool IsProtectedFromOwnArrow(Arrow arrow, int target) =>
        arrow.Owner == target && (!Tuning.ArrowSelfDamage || arrow.Cleared == 0 || arrow.Age < Tuning.ShooterGraceTicks && arrow.Wrapped == 0);

    private void ResolveArrowHit(ref Arrow arrow, int target)
    {
        arrow.Mode = 1;
        arrow.PendingTarget = arrow.PendingUntil = 0;
        if (Actors[target].Respawn != 0)
            return;

        var actor = Actors[target];
        bool shielded = actor.Shield != 0;
        bool protectedAfterHit = Tick < actor.ProtectedUntil;
        int height = BodyHeight(target, actor);
        if (!protectedAfterHit)
        {
            Hurt(target, arrow.Vx, arrow.Vy, arrow.Owner);
            if (shielded)
                Actors[target].ProtectedUntil = Tick + Tuning.ShieldProtectionTicks;
            else
                arrow.HitMask |= 1 << target;
        }
        if (shielded || protectedAfterHit || target == Flying3)
        {
            if (protectedAfterHit)
            {
                Sounds |= WorldSound.Shield;
                ReportImpact(ImpactKind.Shield, target, arrow.X, arrow.Y, arrow.Vx, arrow.Vy);
            }
            int dx = Difference(actor.X, arrow.X, Width);
            int dy = Difference(actor.Y - height * Scale / 2, arrow.Y, Height);
            bool side = arrow.Vx != 0 && (arrow.Vy == 0 ||
                Math.Abs(dx) * height >= Math.Abs(dy) * BodyWidth(target));
            if (side)
            {
                arrow.Vx = -Math.Sign(arrow.Vx) * ShieldBounceSpeed;
                arrow.Vy = -ShieldBounceSpeed / 2;
            }
            else
            {
                arrow.Vx = Math.Sign(arrow.Vx) * ShieldBounceSpeed / 2;
                arrow.Vy = arrow.Vy < 0 ? ShieldBounceSpeed : -ShieldBounceSpeed;
            }
            BeginDeflection(ref arrow, 1);
        }
    }

    private void TryPickUpArrow(ref Arrow arrow)
    {
        for (int player = 0; player < FirstFlyer; player++)
        {
            if (Actors[player].Respawn != 0 || Actors[player].Ammo >= Tuning.ArrowInventoryCapacity ||
                (arrow.Mode == 1 && arrow.Owner == player && (arrow.Cleared == 0 || arrow.Age < Tuning.ShooterGraceTicks)) ||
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
        int halfWidth = (BodyWidth(player) + 2 * Tuning.ArrowPickupPaddingPixels) * Scale / 2;
        int halfHeight = (BodyHeight(player, actor) + 2 * Tuning.ArrowPickupPaddingPixels) * Scale / 2;
        const long squaredScale = (long)normalScale * normalScale;
        long speed = IntegerSquareRoot((arrow.Vx * (long)arrow.Vx + arrow.Vy * (long)arrow.Vy) * squaredScale);
        int ux = speed == 0 ? normalScale : (int)(arrow.Vx * squaredScale / speed);
        int uy = speed == 0 ? 0 : (int)(arrow.Vy * squaredScale / speed);
        int arrowHalfLength = Tuning.ArrowLengthPixels * Scale / 2;
        int arrowHalfThickness = Tuning.ArrowThicknessPixels * Scale / 2;
        int centerOffset = Tuning.ArrowLengthPixels * Scale * 6 / 14;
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

    private bool GroundEnemyShouldDodge()
    {
        var actor = Actors[GroundEnemy];
        if (actor.Respawn != 0 || actor.Cooldown != 0 || actor.Dash != 0)
            return false;

        foreach (var arrow in Arrows)
        {
            bool pending = arrow.Mode == 3 && arrow.PendingTarget == GroundEnemy;
            if ((!pending && arrow.Mode != 1) || arrow.Owner >= GroundEnemy || IsRecoverable(arrow) ||
                actor.Ammo >= Tuning.ArrowInventoryCapacity)
                continue;
            int dx = Difference(arrow.X, actor.X, Width);
            int dy = Difference(arrow.Y, actor.Y - BodyHeight(GroundEnemy, actor) * Scale / 2, Height);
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
        if (Actors[target].Ammo >= Tuning.ArrowInventoryCapacity)
            return;
        foreach (ref Arrow arrow in Arrows.AsSpan())
            if (arrow.Mode == 3 && arrow.PendingTarget == target && Tick <= arrow.PendingUntil)
            {
                CatchArrow(target, arrow);
                arrow = default;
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
        a.CatchStop = Tuning.CatchStopTicks;
        Stats.Catches++;
        Sounds |= WorldSound.Catch;
    }

    private void Tink()
    {
        for (int i = 0; i < Arrows.Length; i++)
        {
            ref Arrow a = ref Arrows[i];
            if (a.Mode != 1 || a.Cleared == 0 || IsRecoverable(a))
                continue;
            for (int j = i + 1; j < Arrows.Length; j++)
            {
                ref Arrow b = ref Arrows[j];
                if (b.Mode != 1 || b.Cleared == 0 || IsRecoverable(b) || a.Owner == b.Owner ||
                    Math.Abs(Difference(a.X, b.X, Width)) > Tuning.ArrowTinkRadiusPixels * Scale ||
                    Math.Abs(Difference(a.Y, b.Y, Height)) > Tuning.ArrowTinkRadiusPixels * Scale)
                    continue;
                int middleX = Wrap(a.X + Difference(a.X, b.X, Width) / 2, Width * Scale);
                int middleY = Wrap(a.Y + Difference(a.Y, b.Y, Height) / 2, Height * Scale);
                impacts.Add(new WorldImpact(ImpactKind.Tink, middleX, middleY, a.Vx, a.Vy,
                    target: i, source: j, firstArrow: a, secondArrow: b));
                int separation = Math.Sign(Difference(a.X, b.X, Width));
                if (separation == 0)
                    separation = a.Vx < b.Vx ? -1 : 1;
                int speed = Tuning.ArrowTinkBounceSpeed * Scale / 60;
                a.Vx = -separation * speed;
                b.Vx = separation * speed;
                a.Vy = b.Vy = -speed;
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
            arrow.HitMask &= ~(1 << id);
            if (arrow.SeekTarget == id + 1)
                arrow.SeekTarget = 0;
        }
    }

    private void Hurt(int target, int vx = 0, int vy = Scale, int source = -1)
    {
        ref Actor a = ref Actors[target];
        if (a.Respawn != 0)
            return;
        Stats.Hits++;
        if (a.Shield > 0)
        {
            ReportImpact(ImpactKind.Shield, target, a.X, a.Y - BodyHeight(target, a) * Scale / 2, vx, vy);
            a.Shield--;
            Sounds |= WorldSound.Shield;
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
        actor.Shield = 0;
        actor.Respawn = target < GroundEnemy ? Tick + 90 : int.MaxValue;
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
