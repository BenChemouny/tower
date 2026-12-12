using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    public const int FlyerAttackPhases = 6;
    private const int FlyerReleasePhase = 3;

    // An attack age in action ticks, or -1 while the Flyer is patrolling.
    public int FlyerAttackAge(Actor actor)
    {
        int age = ActionTick - actor.FlyerAttackTick;
        int phaseTicks = Tuning.Enemies.FlyingEye.ShootingFrameTicks;
        return actor.FlyerAttackTick > 0 && age >= 0 && age < FlyerAttackPhases * phaseTicks ? age : -1;
    }

    private bool StepFlyerAttack(int id)
    {
        ref Actor actor = ref actors[id];
        var tuning = Tuning.Enemies.FlyingEye;
        if (actor.FlyerAttackTick == 0)
            actor.FlyerAttackTick = ActionTick + tuning.InitialShotDelayTicks + (id - PlayerCapacity) * 3;
        if (ActionTick < actor.FlyerAttackTick)
            return false;

        int age = ActionTick - actor.FlyerAttackTick;
        if (age >= FlyerAttackPhases * tuning.ShootingFrameTicks)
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
            int facing = Math.Sign(Difference(actor.X, actors[actor.FlyerTarget - 1].X, Width));
            if (facing != 0)
                actor.Facing = facing;
        }
        if (age == FlyerReleasePhase * tuning.ShootingFrameTicks && actor.FlyerTarget > 0)
        {
            int eyeY = FlyerEyeY(id, actor);
            if (CanSeePlayer(actor.X, eyeY, actor.FlyerTarget - 1, tuning.ShootingRangePixels, out int dx, out int dy, out long distance))
            {
                if (dx != 0)
                    actor.Facing = Math.Sign(dx);
                FireBullet(id, actor.X, eyeY, dx, dy, distance, tuning.BulletSpeedPixelsPerSecond);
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
        var player = actors[target];
        dx = Difference(x, player.X, Width);
        dy = Difference(y, player.Y - ArrowOriginHeight(target, player) * Scale, Height);
        distance = (long)dx * dx + (long)dy * dy;
        long range = rangePixels * Scale;
        return IsTangible(target) && distance > 0 && distance <= range * range && ArrowPathClear(x, y, dx, dy, blocksOnGlass: true);
    }
}
