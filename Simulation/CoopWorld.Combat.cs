using System;

namespace Tower;

public sealed partial class CoopWorld
{
    private bool Fire(int owner, int dx, int dy)
    {
        int slot = Array.FindIndex(Arrows, arrow => arrow.Mode == 0);
        if (slot < 0)
            return false;
        Actor a = Actors[owner];
        int speed = Tuning.ArrowLaunchSpeed * Scale / 60;
        if (dx != 0 && dy != 0)
            speed = speed * 181 / 256;
        Arrows[slot] = new Arrow { Mode = 1, Owner = owner, X = a.X, Y = Wrap(a.Y - ArrowOriginHeight(owner, a) * Scale, Height * Scale),
            Vx = dx * speed, Vy = dy * speed };
        Stats.Shots++;
        if (owner >= 2)
            Stats.EnemyShots++;
        return true;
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
                a.Vy = Math.Min(ShieldBounceSpeed, a.Vy + ArrowGravityStep);
                continue;
            }

            a.Age = Math.Min(MaxArrowAge, a.Age + 1);
            if (a.Age > Tuning.ArrowBurstTicks)
            {
                ApplySeeking(ref a);
                a.Vy = Math.Min(ArrowFallLimit, a.Vy + ArrowGravityStep);
            }
            if (a.Harmless > 0 && a.Vy > 0)
                a.Harmless = Math.Max(0, a.Harmless - a.Vy);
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
                int supportTile = ArrowTerrain(x, y);
                if (supportTile >= 0)
                {
                    if (supportTile != 0 && Tiles[supportTile - 1].Mode == 3)
                        DropArrow(ref a);
                    else if (supportTile == 0 && a.Owner >= 2 && a.Ricochet == 0)
                        a = default;
                    else
                    {
                        a.Mode = 2;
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
        if (!Seeking || arrow.Harmless != 0)
            return;
        int first = arrow.Owner < GroundEnemy ? GroundEnemy : 0;
        int end = arrow.Owner < GroundEnemy ? Actors.Length : GroundEnemy;
        int bestDistance = Tuning.ArrowSeekingRange * Tuning.ArrowSeekingRange + 1;
        int turn = 0;
        for (int i = first; i < end; i++)
        {
            if (Actors[i].Respawn != 0)
                continue;
            int dx = Difference(arrow.X, Actors[i].X, Width) / Scale;
            int dy = Difference(arrow.Y, Actors[i].Y - ArrowOriginHeight(i, Actors[i]) * Scale, Height) / Scale;
            int distance = dx * dx + dy * dy;
            int dot = dx * arrow.Vx + dy * arrow.Vy;
            int cross = dy * arrow.Vx - dx * arrow.Vy;
            if (distance >= bestDistance || dot <= 0 || Math.Abs(cross) * 4 > dot * 3)
                continue;
            bestDistance = distance;
            turn = Math.Clamp(cross / 1400, -10, 10);
        }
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
        arrow.Rest = arrow.SupportTile = arrow.SupportOffsetX = arrow.SupportOffsetY = 0;
    }

    // -1 is empty, 0 is permanent terrain, and positive values identify a tile.
    private int ArrowTerrain(int x, int y)
    {
        foreach (var tile in Platforms)
            if (InRect(x, y, tile))
                return 0;
        ref Tile brittle = ref Tiles[1];
        if (brittle.Mode == 0 && ArrowInTile(1, x, y))
        {
            brittle.Mode = 3;
            brittle.Timer = 150;
            Stats.BrokenTiles++;
            return 2;
        }
        for (int i = 0; i < Tiles.Length; i++)
            if (Tiles[i].Mode != 3 && ArrowInTile(i, x, y))
                return i + 1;
        return -1;
    }

    private int ArrowGravityStep => (Tuning.ArrowGravity * Scale + 1800) / 3600;
    private int LethalArrowSpeed => (Tuning.ArrowLethalSpeed * Scale + 59) / 60;
    private const int ShieldBounceSpeed = 11 * Scale / 8;

    private bool IsRecoverable(Arrow arrow) => arrow.Ricochet != 0 ||
        arrow.Vx * arrow.Vx + arrow.Vy * arrow.Vy < LethalArrowSpeed * LethalArrowSpeed;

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
            if (a.Respawn != 0 || a.Dash == 0 || IsProtectedFromOwnArrow(arrow, target) ||
                !ArrowBodyOverlapsPickup(target, arrow))
                continue;
            CatchArrow(target);
            arrow = default;
            return;
        }

        for (int target = 0; target < Actors.Length; target++)
        {
            ref Actor a = ref Actors[target];
            int inset = !IsFlyer(target) ? Tuning.ArrowDamageInsetPixels : 0;
            if (a.Respawn != 0 || IsProtectedFromOwnArrow(arrow, target) ||
                !ArrowZoneContains(target, arrow.X, arrow.Y, -inset))
                continue;
            bool sameTeam = (arrow.Owner < GroundEnemy) == (target < GroundEnemy);
            bool teammateDamage = target < GroundEnemy && Tuning.TeammateDamage;
            if (arrow.Harmless > 0 || (arrow.Owner != target && sameTeam && !teammateDamage))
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
        arrow.Owner == target && (arrow.Cleared == 0 || arrow.Age < Tuning.ShooterGraceTicks && arrow.Wrapped == 0);

    private void ResolveArrowHit(ref Arrow arrow, int target)
    {
        arrow.Mode = 1;
        arrow.PendingTarget = arrow.PendingUntil = 0;
        if (Actors[target].Respawn != 0)
            return;

        bool shielded = Actors[target].Shield != 0;
        Hurt(target);
        if (shielded)
        {
            var actor = Actors[target];
            int height = BodyHeight(target, actor);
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
            arrow.Ricochet = 1;
            arrow.PickupDelay = 12;
        }
    }

    private void TryPickUpArrow(ref Arrow arrow)
    {
        for (int player = 0; player < Actors.Length; player++)
        {
            if (Actors[player].Respawn != 0 ||
                (player == Flying3 && arrow.Ricochet != 0) ||
                (arrow.Mode == 1 && IsProtectedFromOwnArrow(arrow, player)) ||
                !ArrowBodyOverlapsPickup(player, arrow))
                continue;
            Actors[player].Ammo = Math.Min(12, Actors[player].Ammo + 1);
            Stats.Pickups++;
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
            if (arrow.Mode == 3 && arrow.PendingTarget == GroundEnemy)
                return true;
            if (arrow.Mode != 1 || arrow.Harmless != 0 || arrow.Owner >= GroundEnemy || IsRecoverable(arrow))
                continue;
            int dx = Difference(arrow.X, actor.X, Width);
            int dy = Difference(arrow.Y, actor.Y - BodyHeight(GroundEnemy, actor) * Scale / 2, Height);
            if (Math.Abs(dx) <= 12 * Scale && Math.Abs(dy) <= 9 * Scale &&
                dx * arrow.Vx + dy * arrow.Vy > 0)
                return true;
        }
        return false;
    }

    private void CatchPending(int target)
    {
        foreach (ref Arrow arrow in Arrows.AsSpan())
            if (arrow.Mode == 3 && arrow.PendingTarget == target && Tick <= arrow.PendingUntil)
            {
                CatchArrow(target);
                arrow = default;
            }
    }

    private void CatchArrow(int target)
    {
        ref Actor a = ref Actors[target];
        a.Ammo = Math.Min(12, a.Ammo + 1);
        if (a.CatchStop == 0)
        {
            a.CatchVx = a.Vx;
            a.CatchVy = a.Vy;
        }
        a.Vx = a.Vy = a.JumpHold = 0;
        EndDodge(ref a, false);
        a.CatchStop = Tuning.CatchStopTicks;
        Stats.Catches++;
    }

    private void Tink()
    {
        for (int i = 0; i < Arrows.Length; i++)
        {
            ref Arrow a = ref Arrows[i];
            if (a.Mode != 1 || a.Cleared == 0 || a.Harmless != 0 || IsRecoverable(a))
                continue;
            for (int j = i + 1; j < Arrows.Length; j++)
            {
                ref Arrow b = ref Arrows[j];
                if (b.Mode != 1 || b.Cleared == 0 || b.Harmless != 0 || IsRecoverable(b) || a.Owner == b.Owner ||
                    Math.Abs(Difference(a.X, b.X, Width)) > 2 * Scale ||
                    Math.Abs(Difference(a.Y, b.Y, Height)) > 2 * Scale)
                    continue;
                (a.Vx, b.Vx) = (b.Vx / 2, a.Vx / 2);
                a.Vy = b.Vy = -245;
                a.Harmless = b.Harmless = Tuning.DeflectedFallDistance * Scale;
                a.Age = b.Age = MaxArrowAge;
                Stats.Tinks++;
                break;
            }
        }
    }

    private void Hurt(int target)
    {
        ref Actor a = ref Actors[target];
        if (a.Respawn != 0)
            return;
        Stats.Hits++;
        if (a.Shield > 0)
            a.Shield--;
        else
            Kill(target);
    }

    private void Kill(int target)
    {
        ref Actor actor = ref Actors[target];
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
