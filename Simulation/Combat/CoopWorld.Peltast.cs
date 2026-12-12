using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    public bool UsesPeltast(int owner) => (uint)owner < PlayerCount && actors[owner].Peltast;
    public int PeltastMask
    {
        get
        {
            int mask = 0;
            for (int i = 0; i < PlayerCount; i++)
                if (UsesPeltast(i)) mask |= 1 << i;
            return mask;
        }
    }

    public ArrowTuning ProjectileTuning(int owner) => UsesPeltast(owner) ? Tuning.Peltast.Throw : Tuning.Arrows;

    // Unspecified is used by pre-v45 snapshots and untyped diagnostic fixtures.
    public bool IsSpear(in Arrow shot) => shot.Kind == ProjectileKind.Spear ||
        shot.Kind == ProjectileKind.Unspecified && UsesPeltast(shot.Owner);

    public ArrowTuning ProjectileTuning(in Arrow shot) => IsSpear(shot) ? Tuning.Peltast.Throw : Tuning.Arrows;

    private struct GuardTiming
    {
        public int Until, ReadyAt;
    }

    private readonly GuardTiming[] guards = new GuardTiming[PlayerCapacity];

    public bool PerfectBlockActive(int id) => UsesPeltast(id) && actors[id].Aiming != 0 &&
        ActionTick < guards[id].Until;

    private void UpdateGuardWindow(int id, bool wasGuarding)
    {
        if (!UsesPeltast(id) || Tuning.LegacyReflections || Tuning.LegacyHalo) return;
        ref var guard = ref guards[id];
        if (actors[id].Aiming == 0)
        {
            guard.Until = 0;
            return;
        }
        if (wasGuarding || ActionTick < guard.ReadyAt) return;
        var settings = Tuning.Peltast.PerfectBlock;
        guard.Until = ActionTick + settings.WindowTicks;
        guard.ReadyAt = guard.Until + settings.FailedCooldownTicks;
    }

    private bool TryPerfectBlock(int id, int x, int y)
    {
        if (!PerfectBlockActive(id)) return false;
        var settings = Tuning.Peltast.PerfectBlock;
        if (settings.ResetCooldownOnSuccess) guards[id].ReadyAt = ActionTick;
        if (!settings.ReflectMultipleProjectiles) guards[id].Until = 0;
        Sounds |= WorldSound.PerfectBlock;
        ReportImpact(ImpactKind.PerfectBlock, id, x, y, actors[id].AimX * Scale, actors[id].AimY * Scale);
        return true;
    }

    private (int X, int Y) BlockVelocity(int id, int speed)
    {
        var a = actors[id];
        speed = speed * Tuning.Peltast.PerfectBlock.ReflectionSpeedPercent / 100;
        if (a.AimX != 0 && a.AimY != 0) speed = speed * 181 / 256;
        return (a.AimX * speed, a.AimY * speed);
    }

    private void ReflectArrow(int id, ref Arrow arrow)
    {
        var (vx, vy) = BlockVelocity(id, ProjectileTuning(arrow).ArrowLaunchSpeed * Scale / 60);
        arrow = new Arrow
        {
            Mode = 1, Kind = IsSpear(arrow) ? ProjectileKind.Spear : ProjectileKind.Arrow,
            OriginalOwner = arrow.Kind == ProjectileKind.Unspecified ? arrow.Owner : arrow.OriginalOwner,
            Owner = id, OwnerGeneration = actors[id].Generation,
            X = arrow.X, Y = arrow.Y, Vx = vx, Vy = vy
        };
    }

    private bool CanCollect(int id, Arrow arrow) => !ChakramOnly(id) && UsesPeltast(id) == IsSpear(arrow)
        && actors[id].Ammo < (UsesPeltast(id) ? 1 : Tuning.Player.ArrowInventoryCapacity);

    // Only recordings made with the original planted guard use these two routines.
    private void AimLegacyPeltast(int id, ref Actor a, CoopInput input, int dx, int dy, bool seeking)
    {
        int held = (int)(input & ShootButtons);
        if (held == 0 && a.Aiming == 0) return;
        if (dx != 0 || dy != 0 || a.Aiming == 0)
        {
            a.AimX = dx == 0 && dy == 0 ? a.Facing : dx;
            a.AimY = dy;
            if (dx != 0) a.Facing = dx;
        }
        if ((a.Aiming & ~held) != 0 && a.Ammo > 0 && Fire(id, a.AimX, a.AimY, seeking))
            a.Ammo--;
        a.Aiming = held;
    }

    private void MoveLegacyPlantedGuard(int id, ref Actor a, bool ground)
    {
        if (a.Dash > 0) EndDodge(ref a, false);
        a.Vx = a.JumpHold = a.Boost = a.JumpBuffer = a.DodgeBuffer = a.WallForce = 0;
        a.Ledge = a.LedgeJumpDir = a.WallRetentionTicks = 0;
        a.CatchStop = Math.Max(0, a.CatchStop - 1);
        if (!MovementWorld.BlocksActor(a.Y, a.X, a.Y, false, ActorHeight)) a.Duck = 0;
        a.Vy = Math.Min(Tuning.Player.FallSpeed, a.Vy + Tuning.Player.JumpGravity);
        MoveActorBody(id, ref a, 0, 0, false, ground);
        AgeJumpWindows(ref a, ground);
    }

    private bool GuardIntercepts(int id, int x, int y, int vx, int vy, bool blocksOnGlass)
    {
        if (!UsesPeltast(id) || actors[id].Aiming == 0 || !IsTangible(id)) return false;
        var a = actors[id];
        int dx = Difference(a.X, x, Width);
        int dy = Difference(a.Y - BodyHeight(id, a) * Scale / 2, y, Height);
        int dot = dx * a.AimX + dy * a.AimY;
        long distance = (long)dx * dx + (long)dy * dy;
        long radius = Tuning.Peltast.GuardRadiusPixels * Scale;
        int cosine = Tuning.Peltast.GuardMinDotPercent;
        return dot > 0 && distance <= radius * radius && (long)vx * dx + (long)vy * dy < 0
            && (long)dot * dot * 10000 >= distance * (a.AimX * a.AimX + a.AimY * a.AimY) * cosine * cosine
            && (Tuning.LegacyProjectileInteractions || ArrowPathClear(x, y, -dx, -dy, blocksOnGlass));
    }
}
