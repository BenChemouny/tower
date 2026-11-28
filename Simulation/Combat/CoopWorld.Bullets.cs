using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    public const int BulletCapacity = 32;
    private const int BulletLifetimeTicks = 90;

    private void FireBullet(int eyeX, int eyeY, int dx, int dy, long distance, int speedPixelsPerSecond, int muzzleOffsetPixels = 4)
    {
        int slot = Array.FindIndex(bullets, bullet => bullet.Expires == 0);
        if (slot < 0)
            return;
        long length = IntegerSquareRoot(distance);
        int speed = SpeedPerTick(speedPixelsPerSecond);
        int offset = (int)Math.Min(muzzleOffsetPixels * Scale, length);
        int x = Wrap(eyeX + (int)(dx * (long)offset / length), Width * Scale);
        int y = Wrap(eyeY + (int)(dy * (long)offset / length), Height * Scale);
        bullets[slot] = new Bullet
        {
            X = x,
            Y = y,
            Vx = (int)(dx * (long)speed / length),
            Vy = (int)(dy * (long)speed / length),
            Born = ActionTick,
            Expires = ActionTick + BulletLifetimeTicks
        };
        counters.EnemyShots++;
    }

    private void StepBullets()
    {
        foreach (ref Bullet bullet in bullets.AsSpan())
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
            var player = actors[id];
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
                    actors[id].ProtectedUntil = ActionTick + Tuning.Player.ShieldProtectionTicks;
            }
            return true;
        }
        return false;
    }

    private void DestroyBulletsInDash(int id)
    {
        foreach (ref Bullet bullet in bullets.AsSpan())
            if (bullet.Expires > ActionTick && ActorContains(id, bullet.X, bullet.Y))
                DestroyBulletOnImpact(ref bullet, bullet.X, bullet.Y);
    }

    private void DestroyBulletOnImpact(ref Bullet bullet, int x, int y)
    {
        impacts.Add(new WorldImpact(ImpactKind.BulletImpact, x, y, bullet.Vx, bullet.Vy));
        bullet = default;
    }
}
