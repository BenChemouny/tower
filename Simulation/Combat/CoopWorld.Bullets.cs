using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private const int BulletLifetimeTicks = 90;
    private const int BulletClashRadiusPixels = 3;

    private void FireBullet(int owner, int eyeX, int eyeY, int dx, int dy, long distance, int speedPixelsPerSecond, int muzzleOffsetPixels = 4)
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
            Owner = owner, OriginalOwner = owner, LaunchSpeed = speed,
            ContactMask = Tuning.LegacyProjectileSafety ? 0 : Bullet.AtMuzzle,
            X = x,
            Y = y,
            Vx = (int)(dx * (long)speed / length),
            Vy = (int)(dy * (long)speed / length),
            Born = ActionTick,
            Expires = ActionTick + BulletLifetimeTicks
        };
        counters.EnemyShots++;
    }

    private bool BreakBulletsNear(int x, int y, int radius, bool firstOnly = false)
    {
        bool hit = false;
        foreach (ref var bullet in bullets.AsSpan())
        {
            if (bullet.Expires <= ActionTick || !ProjectilesNear(x, y, bullet.X, bullet.Y, radius)) continue;
            DestroyBulletOnImpact(ref bullet, bullet.X, bullet.Y);
            if (firstOnly) return true;
            hit = true;
        }
        return hit;
    }

    // Fast rebounds can clear bullets without gaining the ability to redirect rings.
    private bool CanInterceptBullet(int slot) =>
        CanInterceptProjectile(slot, allowRicochet: !Tuning.LegacyBulletContacts) &&
        (IsSpear(arrows[slot]) ? !Tuning.LegacySpearPassThrough : !Tuning.LegacyProjectileInteractions);

    private void DropInterceptingArrow(ref Arrow arrow)
    {
        DropArrow(ref arrow);
        BeginDeflection(ref arrow, 2);
        arrow.PickupDelay = 0;
    }

    private bool BulletHitsProjectile(int x, int y)
    {
        if (!Tuning.LegacyProjectileInteractions)
            foreach (ref readonly var ring in chakrams.AsSpan(0, ConfiguredRingSlots))
                if (ring.Mode == ChakramMode.Flying && ProjectilesNear(x, y, ring.X, ring.Y, ChakramRadius))
                    return true;

        for (int i = 0; i < arrows.Length; i++)
        {
            ref var shot = ref arrows[i];
            if (shot.Mode != 1 || !ProjectilesNear(x, y, shot.X, shot.Y, ProjectileTuning(shot).ArrowTinkRadiusPixels) ||
                !CanInterceptBullet(i)) continue;
            if (Tuning.LegacyBulletContacts && !IsSpear(shot))
                DropInterceptingArrow(ref shot);
            return true;
        }
        return false;
    }

    private bool OpposingBullets(in Bullet first, in Bullet second) =>
        first.Reflected != second.Reflected ||
        (Arena.PvP && first.Reflected && first.Owner != second.Owner);

    private bool ClashBullets(ref Bullet shot, int x, int y)
    {
        // One return cancels one opposing shot. Slot order breaks simultaneous ties.
        foreach (ref var other in bullets.AsSpan())
        {
            if (other.Expires <= ActionTick || !OpposingBullets(shot, other) ||
                !ProjectilesNear(x, y, other.X, other.Y, BulletClashRadiusPixels)) continue;
            DestroyBulletOnImpact(ref other, other.X, other.Y);
            DestroyBulletOnImpact(ref shot, x, y);
            return true;
        }
        return false;
    }

    private void StepBullets()
    {
        bool checkProjectiles = !Tuning.LegacyProjectileInteractions || !Tuning.LegacySpearPassThrough &&
            (PeltastMask != 0 || Solo && Array.Exists(arrows, static a => a.Mode == 1 && a.Kind == ProjectileKind.Spear));
        foreach (ref Bullet bullet in bullets.AsSpan())
        {
            if (bullet.Expires == 0)
                continue;
            if (ActionTick >= bullet.Expires)
            {
                bullet = default;
                continue;
            }
            if (BulletContact(ref bullet, bullet.X, bullet.Y, dashOnly: true)) continue;
            if (!Tuning.LegacyBulletContacts && ClashBullets(ref bullet, bullet.X, bullet.Y)) continue;
            if (bullet.Born == ActionTick)
                continue;

            int steps = (Math.Max(Math.Abs(bullet.Vx), Math.Abs(bullet.Vy)) + Scale - 1) / Scale;
            for (int step = 0; step < steps; step++)
            {
                int x = Wrap(bullet.X + Slice(bullet.Vx, step, steps), Width * Scale);
                int y = Wrap(bullet.Y + Slice(bullet.Vy, step, steps), Height * Scale);
                if (FindArrowTerrain(x, y, bullet.Y, blocksOnGlass: true) >= 0 ||
                    checkProjectiles && BulletHitsProjectile(x, y))
                {
                    DestroyBulletOnImpact(ref bullet, x, y);
                    break;
                }
                if (!Tuning.LegacyBulletContacts && ClashBullets(ref bullet, x, y)) break;
                if (BulletContact(ref bullet, x, y)) break;
                bullet.X = x;
                bullet.Y = y;
            }
        }
    }

    private bool CanHitPlayer(in Bullet bullet, int id) =>
        !bullet.Reflected || (id == bullet.Owner
            ? !Tuning.LegacyProjectileSafety && (bullet.ContactMask & Bullet.AtMuzzle) == 0
            : Arena.PvP);

    private bool BulletContact(ref Bullet bullet, int x, int y, bool dashOnly = false)
    {
        if ((bullet.ContactMask & Bullet.AtMuzzle) != 0 && !ActorContains(bullet.Owner, x, y))
            bullet.ContactMask &= ~Bullet.AtMuzzle;
        // Dash interception is independent of who would take damage from this bullet.
        if (!Tuning.LegacyDashContacts)
            for (int id = 0; id < actors.Length; id++)
                if (actors[id].Dash > 0 && IsTangible(id) && ActorContains(id, x, y))
                {
                    DestroyBulletOnImpact(ref bullet, x, y);
                    return true;
                }
        for (int id = 0; id < PlayerCount; id++)
        {
            if (!CanHitPlayer(bullet, id)) continue;
            var player = actors[id];
            if (GuardIntercepts(id, x, y, bullet.Vx, bullet.Vy, blocksOnGlass: true))
            {
                if (TryPerfectBlock(id, x, y))
                {
                    if (bullet.LaunchSpeed == 0)
                        bullet.LaunchSpeed = (int)IntegerSquareRoot((long)bullet.Vx * bullet.Vx + (long)bullet.Vy * bullet.Vy);
                    bullet.Owner = id;
                    if (!Tuning.LegacyProjectileSafety)
                        bullet.ContactMask |= Bullet.AtMuzzle;
                    bullet.X = x;
                    bullet.Y = y;
                    // Keep the original birth tick as the volley identifier. Only the lifetime restarts.
                    bullet.Expires = ActionTick + BulletLifetimeTicks;
                    (bullet.Vx, bullet.Vy) = BlockVelocity(id, bullet.LaunchSpeed);
                    return true;
                }
                Sounds |= WorldSound.Shield;
                ReportImpact(ImpactKind.PeltastBlock, id, x, y, bullet.Vx, bullet.Vy);
                DestroyBulletOnImpact(ref bullet, x, y);
                return true;
            }
            if (!IsTangible(id) || !ActorContains(id, x, y))
                continue;
            if (player.Dash > 0)
            {
                DestroyBulletOnImpact(ref bullet, x, y);
                return true;
            }
            if (dashOnly || player.CatchStop > 0)
                continue;
            if (ActionTick >= player.ProtectedUntil)
            {
                Hurt(id, bullet.Vx, bullet.Vy, bullet.Reflected ? bullet.Owner : -1);
                if (player.Shield > 0)
                    actors[id].ProtectedUntil = ActionTick + Tuning.Player.ShieldProtectionTicks;
            }
            DestroyBulletOnImpact(ref bullet, x, y);
            return true;
        }
        if (dashOnly || !bullet.Reflected && (Tuning.LegacyProjectileSafety || (bullet.ContactMask & Bullet.AtMuzzle) != 0))
            return false;

        var tip = new Arrow { X = x, Y = y, Vx = bullet.Vx, Vy = bullet.Vy };
        for (int id = PlayerCapacity; id < actors.Length; id++)
        {
            if (!bullet.Reflected && id != bullet.Owner || !IsTangible(id) || !ActorContains(id, x, y)) continue;
            if (!bullet.Reflected && bosses[id - PlayerCapacity].Mode == BossMode.Bell) continue;
            var actor = actors[id];
            bool armored = actor.Kind == ArenaPieceKind.ArmorArcher && HitsBackShield(id, tip, bullet.X, bullet.Y, 0);
            bool weak = actor.Kind == ArenaPieceKind.BellEye && (bullet.ContactMask & (1 << id)) == 0 &&
                BellEyeWeakHit(id, tip, bullet.X, bullet.Y, 0);
            var response = ResolveComponent(id, new Strike(-1, ProjectileKind.Bullet, x, y, bullet.Vx, bullet.Vy, bullet.Owner));
            if (response != ComponentResponse.Ignore)
            {
                if (response != ComponentResponse.Damage)
                {
                    Sounds |= WorldSound.Shield;
                    ReportImpact(ImpactKind.Shield, id, x, y, bullet.Vx, bullet.Vy);
                }
            }
            else if (armored)
            {
                Sounds |= WorldSound.Shield;
                ReportImpact(ImpactKind.Shield, id, x, y, bullet.Vx, bullet.Vy);
            }
            else if (ActionTick >= actor.ProtectedUntil)
            {
                Hurt(id, bullet.Vx, bullet.Vy, bullet.Owner, weak);
                if (weak)
                {
                    Sounds |= WorldSound.BellEyeWeakHit;
                    // Side rays may return several ticks later, while the iris is still closing.
                    foreach (ref var sibling in bullets.AsSpan())
                        if (sibling.Expires != 0 && sibling.OriginalOwner == bullet.OriginalOwner && sibling.Born == bullet.Born)
                            sibling.ContactMask |= 1 << id;
                }
            }
            DestroyBulletOnImpact(ref bullet, x, y);
            return true;
        }
        return false;
    }

    private void DestroyBulletsInDash(int id)
    {
        foreach (ref Bullet bullet in bullets.AsSpan())
            if (bullet.Expires > ActionTick && (!Tuning.LegacyDashContacts || CanHitPlayer(bullet, id)) &&
                ActorContains(id, bullet.X, bullet.Y))
                DestroyBulletOnImpact(ref bullet, bullet.X, bullet.Y);
    }

    private void DestroyBulletOnImpact(ref Bullet bullet, int x, int y)
    {
        impacts.Add(new WorldImpact(ImpactKind.BulletImpact, x, y, bullet.Vx, bullet.Vy));
        bullet = default;
    }
}
