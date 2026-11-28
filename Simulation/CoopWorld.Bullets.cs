using System;

namespace Tower;

public sealed partial class CoopWorld
{
    public const int BulletCapacity = 32;
    public const int FlyerShotFrames = 6;
    private const int BulletLifetimeTicks = 90, FlyerReleaseFrame = 3;

    public struct Bullet
    {
        public int X, Y, Vx, Vy, Born, Expires;
    }

    public readonly Bullet[] Bullets = new Bullet[BulletCapacity];

    // A zero-based atlas frame, or -1 while the Flyer is patrolling.
    public int FlyerShotFrame(Actor actor)
    {
        int age = ActionTick - actor.FlyerAttackTick;
        int frameTicks = Tuning.Enemies.Flyer.ShootingFrameTicks;
        return actor.FlyerAttackTick > 0 && age >= 0 && age < FlyerShotFrames * frameTicks ? age / frameTicks : -1;
    }

    private bool StepFlyerAttack(int id)
    {
        ref Actor actor = ref Actors[id];
        var tuning = Tuning.Enemies.Flyer;
        if (actor.FlyerAttackTick == 0)
            actor.FlyerAttackTick = ActionTick + tuning.InitialShotDelayTicks + (id - PlayerCapacity) * 3;
        if (ActionTick < actor.FlyerAttackTick)
            return false;

        int age = ActionTick - actor.FlyerAttackTick;
        if (age >= FlyerShotFrames * tuning.ShootingFrameTicks)
        {
            // Key each interval to the same windup tick and spawn identity after a rollback.
            int variation = tuning.ShotIntervalVariationTicks;
            int roll = IntegerValueNoise.Sample((ulong)actor.FlyerAttackTick, 1, (uint)id, (uint)actor.Generation ^ 0x8FD29A41u);
            int offset = roll * (2 * variation + 1) / (IntegerValueNoise.Scale + 1) - variation;
            actor.FlyerAttackTick += tuning.ShotIntervalTicks + offset;
            actor.FlyerTarget = 0;
            return false;
        }
        if (age == 0)
        {
            actor.FlyerTarget = FindVisiblePlayer(actor.X, FlyerEyeY(id, actor), tuning.ShootingRangePixels, out _, out _) + 1;
            if (actor.FlyerTarget == 0)
            {
                actor.FlyerAttackTick = ActionTick + tuning.ReactionTicks;
                return false;
            }
            int facing = Math.Sign(Difference(actor.X, Actors[actor.FlyerTarget - 1].X, Width));
            if (facing != 0)
                actor.Facing = facing;
        }
        if (age == FlyerReleaseFrame * tuning.ShootingFrameTicks && actor.FlyerTarget > 0)
        {
            int eyeY = FlyerEyeY(id, actor);
            if (CanSeePlayer(actor.X, eyeY, actor.FlyerTarget - 1, tuning.ShootingRangePixels, out int dx, out int dy, out long distance))
            {
                if (dx != 0)
                    actor.Facing = Math.Sign(dx);
                FireBullet(actor.X, eyeY, dx, dy, distance, tuning.BulletSpeedPixelsPerSecond);
            }
        }
        return true;
    }

    private int FlyerEyeY(int id, Actor actor) => Wrap(actor.Y - ArrowOriginHeight(id, actor) * Scale, Height * Scale);

    private int FindVisiblePlayer(int x, int y, int rangePixels, out int aimX, out int aimY)
    {
        int target = -1;
        aimX = aimY = 0;
        long best = long.MaxValue;
        for (int slot = 0; slot < PlayerCount; slot++)
            if (CanSeePlayer(x, y, slot, rangePixels, out int dx, out int dy, out long distance) && distance < best)
            {
                target = slot;
                aimX = dx;
                aimY = dy;
                best = distance;
            }
        return target;
    }

    private bool CanSeePlayer(int x, int y, int target, int rangePixels, out int dx, out int dy, out long distance)
    {
        var player = Actors[target];
        dx = Difference(x, player.X, Width);
        dy = Difference(y, player.Y - ArrowOriginHeight(target, player) * Scale, Height);
        distance = (long)dx * dx + (long)dy * dy;
        long range = rangePixels * Scale;
        return IsTangible(target) && distance > 0 && distance <= range * range && ArrowPathClear(x, y, dx, dy, blocksOnGlass: true);
    }

    private void FireBullet(int eyeX, int eyeY, int dx, int dy, long distance, int speedPixelsPerSecond, int muzzleOffsetPixels = 4)
    {
        int slot = Array.FindIndex(Bullets, bullet => bullet.Expires == 0);
        if (slot < 0)
            return;
        long length = IntegerSquareRoot(distance);
        int speed = SpeedPerTick(speedPixelsPerSecond);
        int offset = (int)Math.Min(muzzleOffsetPixels * Scale, length);
        int x = Wrap(eyeX + (int)(dx * (long)offset / length), Width * Scale);
        int y = Wrap(eyeY + (int)(dy * (long)offset / length), Height * Scale);
        Bullets[slot] = new Bullet { X = x, Y = y,
            Vx = (int)(dx * (long)speed / length), Vy = (int)(dy * (long)speed / length),
            Born = ActionTick, Expires = ActionTick + BulletLifetimeTicks };
        Stats.EnemyShots++;
    }

    private void StepBullets()
    {
        foreach (ref Bullet bullet in Bullets.AsSpan())
        {
            if (bullet.Expires == 0)
                continue;
            if (ActionTick >= bullet.Expires)
            {
                bullet = default;
                continue;
            }
            if (HitPlayerWithBullet(bullet.X, bullet.Y, bullet, dashOnly: true))
            {
                DestroyBulletOnImpact(ref bullet, bullet.X, bullet.Y);
                continue;
            }
            if (bullet.Born == ActionTick)
                continue;

            int steps = (Math.Max(Math.Abs(bullet.Vx), Math.Abs(bullet.Vy)) + Scale - 1) / Scale;
            for (int step = 0; step < steps; step++)
            {
                int x = Wrap(bullet.X + Slice(bullet.Vx, step, steps), Width * Scale);
                int y = Wrap(bullet.Y + Slice(bullet.Vy, step, steps), Height * Scale);
                if (FindArrowTerrain(x, y, bullet.Y, blocksOnGlass: true) >= 0 || HitPlayerWithBullet(x, y, bullet))
                {
                    DestroyBulletOnImpact(ref bullet, x, y);
                    break;
                }
                bullet.X = x;
                bullet.Y = y;
            }
        }
    }

    private bool HitPlayerWithBullet(int x, int y, Bullet bullet, bool dashOnly = false)
    {
        for (int id = 0; id < PlayerCount; id++)
        {
            var player = Actors[id];
            if (!IsTangible(id) || !ActorContains(id, x, y))
                continue;
            if (player.Dash > 0)
                return true;
            if (dashOnly || player.CatchStop > 0)
                continue;
            if (ActionTick >= player.ProtectedUntil)
            {
                Hurt(id, bullet.Vx, bullet.Vy);
                if (player.Shield > 0)
                    Actors[id].ProtectedUntil = ActionTick + Tuning.Player.ShieldProtectionTicks;
            }
            return true;
        }
        return false;
    }

    private void DestroyBulletsInDash(int id)
    {
        foreach (ref Bullet bullet in Bullets.AsSpan())
            if (bullet.Expires > ActionTick && ActorContains(id, bullet.X, bullet.Y))
                DestroyBulletOnImpact(ref bullet, bullet.X, bullet.Y);
    }

    private void DestroyBulletOnImpact(ref Bullet bullet, int x, int y)
    {
        impacts.Add(new WorldImpact(ImpactKind.BulletImpact, x, y, bullet.Vx, bullet.Vy));
        bullet = default;
    }
}
