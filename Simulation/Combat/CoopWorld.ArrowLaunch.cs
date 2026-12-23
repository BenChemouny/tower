using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private const CoopInput ShootButtons = CoopInput.Shoot | CoopInput.ShootAlt;
    private const int DashShotStartupTicks = 3;
    private const int DashShotBufferTicks = 5;
    private const int SuperShotFollowupTicks = 5;
    private const int DashShotInheritancePercent = 25;

    // The original mixed loadout reserved primary fire for the ring.
    private CoopInput DashShotInput(int id, CoopInput buttons) =>
        Tuning.LegacyNoChakramDashShots && UsesChakram(id) ? buttons & ~CoopInput.Shoot : buttons;

    private static void AgeDashShot(ref Actor a)
    {
        // A queued counter-shot waits through the catch freeze.
        if (a.CatchStop > 0)
            return;
        if (a.BufferedShotTicks > 0 && --a.BufferedShotTicks == 0)
            a.BufferedShotDirection = 0;
        if (a.FollowupShotTicks > 0 && --a.FollowupShotTicks == 0)
            ClearDashShot(ref a);
    }

    private static void ClearDashShot(ref Actor a)
    {
        a.DashAimButtons = 0;
        a.BufferedShotDirection = a.BufferedShotTicks = a.FollowupShotTicks = 0;
    }

    private static void BufferDashShot(ref Actor a, CoopInput input, CoopInput pressed, int dx, int dy)
    {
        CoopInput releasedAim = a.DashAimButtons & ~input;
        a.DashAimButtons &= input;
        if ((pressed & ShootButtons) == 0 && releasedAim == 0)
            return;
        if (dx == 0 && dy == 0)
        {
            if ((pressed & ShootButtons) == 0)
                (dx, dy) = (a.AimX, a.AimY);
            if (dx == 0 && dy == 0)
                dx = a.Facing;
        }
        a.BufferedShotDirection = (dy + 1) * 3 + dx + 1;
        a.BufferedShotTicks = DashShotBufferTicks + 1;
    }

    private bool TryDashShot(int id, ref Actor a, bool seeking)
    {
        if (a.BufferedShotTicks == 0)
            return false;

        int dx = a.BufferedShotDirection % 3 - 1;
        int dy = a.BufferedShotDirection / 3 - 1;
        if (ChakramOnly(id))
        {
            if (!TryThrowChakram(id, dx, dy)) return false;
        }
        else
        {
            if (a.Ammo == 0 || !Fire(id, dx, dy, seeking, a.Vx, a.Vy)) return false;
            a.Ammo--;
        }
        a.Aiming = 0;
        (a.AimX, a.AimY) = (dx, dy);
        if (dx != 0)
            a.Facing = dx;
        ClearDashShot(ref a);
        return true;
    }

    private void UpdateShot(int id, ref Actor a, CoopInput input, CoopInput before, int dx, int dy, bool seeking)
    {
        if (dx != 0 || dy != 0 || a.Aiming == 0)
        {
            a.AimX = dx == 0 && dy == 0 ? a.Facing : dx;
            a.AimY = dy;
        }
        int released = a.Aiming & ~(int)input;
        if (ChakramOnly(id) && !Tuning.LegacySingleColorChakram)
        {
            bool threw = (released & (int)ShootButtons) != 0;
            if (threw) TryThrowChakram(id, a.AimX, a.AimY);
            int next = AimedChakram(id);
            if (next < 0)
                a.Aiming = 0;
            else
            {
                int previous = a.Aiming;
                a.Aiming = ((previous & (int)input) | (int)(input & ~before)) & (int)ShootButtons;
                if ((previous == 0 || threw) && a.Aiming != 0) chakrams[next].AimStart = ActionTick;
            }
            return;
        }
        if ((released & (int)CoopInput.Shoot) != 0)
        {
            if (UsesChakram(id)) TryThrowChakram(id, a.AimX, a.AimY);
            else if (a.Ammo > 0 && Fire(id, a.AimX, a.AimY, seeking)) a.Ammo--;
        }
        if ((released & (int)CoopInput.ShootAlt) != 0 && !ChakramOnly(id) && a.Ammo > 0 && Fire(id, a.AimX, a.AimY, seeking))
            a.Ammo--;
        if (UsesChakram(id) && (input & ~before & CoopInput.Shoot) != 0) chakrams[id].AimStart = ActionTick;
        var available = a.Ammo > 0 || UsesPeltast(id) ? ShootButtons : 0;
        if (UsesChakram(id))
            available = (ChakramOnly(id) ? 0 : available & CoopInput.ShootAlt) | (chakrams[id].Mode == ChakramMode.Held ? CoopInput.Shoot : 0);
        a.Aiming = ((a.Aiming & (int)input) | (int)(input & ~before)) & (int)available;
    }

    private void DropDrawnArrow(int id)
    {
        ref var player = ref actors[id];
        player.Aiming = 0;
        int slot = Array.FindIndex(arrows, arrow => arrow.Mode == 0);
        if (slot < 0) return; // Keep the arrow in the quiver when the pool is full.
        player.Ammo--;
        ref var drop = ref arrows[slot];
        drop = new Arrow
        {
            Kind = ProjectileKind.Arrow, Owner = id, OriginalOwner = id, OwnerGeneration = player.Generation,
            X = player.X, Y = Wrap(player.Y - ArrowOriginHeight(id, player) * Scale, Height * Scale),
            // A death can happen inside the projectile loop. Start gravity on the next tick in every slot.
            ImpactHoldUntil = ActionTick + 1
        };
        DropArrow(ref drop);
        drop.Vx = -player.Facing * Scale / 2;
        drop.Vy = -Scale / 2;
    }

    private bool Fire(int owner, int dx, int dy, bool seeking, int carryX = 0, int carryY = 0)
    {
        if (dx == 0 && dy == 0)
            return false;
        int slot = Array.FindIndex(arrows, arrow => arrow.Mode == 0);
        if (slot < 0)
            return false;
        Actor a = actors[owner];
        int speed = ProjectileTuning(owner).ArrowLaunchSpeed * Scale / 60;
        if (dx != 0 && dy != 0)
            speed = speed * 181 / 256;
        arrows[slot] = new Arrow
        {
            Mode = 1,
            Kind = UsesPeltast(owner) ? ProjectileKind.Spear : ProjectileKind.Arrow,
            Owner = owner, OriginalOwner = owner,
            OwnerGeneration = a.Generation,
            X = a.X,
            Y = Wrap(a.Y - ArrowOriginHeight(owner, a) * Scale, Height * Scale),
            Vx = LaunchComponent(dx, speed, carryX),
            Vy = LaunchComponent(dy, speed, carryY)
        };
        ref Arrow shot = ref arrows[slot];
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
            TriggerCrushersFromProjectile(x, y);
            shot.X = x;
            shot.Y = y;
        }
        // Movement can still shift the shooter this tick. Check clearance during flight.
        if (Tuning.LegacyProjectileSafety)
            shot.Cleared = ActorContains(owner, shot.X, shot.Y) ? 0 : 1;
        ApplySeeking(ref shot, seeking, launching: true);
        counters.Shots++;
        bool spear = shot.Kind == ProjectileKind.Spear;
        Sounds |= spear ? WorldSound.SpearRelease : WorldSound.Bow;
        if (owner >= PlayerCapacity)
            counters.EnemyShots++;
        else
            ReportImpact(spear ? ImpactKind.SpearRelease : ImpactKind.BowRelease,
                owner, shot.X, shot.Y, shot.Vx, shot.Vy);
        return true;
    }

    private static int LaunchComponent(int direction, int speed, int carry)
    {
        int inherited = (int)((long)carry * DashShotInheritancePercent / 100);
        // Even a fast turnaround shot must travel in the selected direction.
        if (direction != 0 && (long)inherited * direction < -speed / 2)
            inherited = -direction * (speed / 2);
        return direction * speed + inherited;
    }

    private bool OtherActorContains(int owner, int x, int y)
    {
        for (int id = 0; id < actors.Length; id++)
            if (id != owner && IsTangible(id) && ActorContains(id, x, y))
                return true;
        return false;
    }
}
