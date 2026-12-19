using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private void PushBellEye(int id, int vx, int vy)
    {
        if (bosses[id - PlayerCapacity].FreeSwing) return;
        int largest = Math.Max(Math.Abs(vx), Math.Abs(vy));
        if (largest == 0)
            return;

        // The existing actor velocities carry the shove through snapshots and replay.
        ref var actor = ref actors[id];
        actor.Vx = vx * Scale / largest;
        actor.Vy = vy * Scale / largest;
    }

    private bool StepBellEyePush(int id)
    {
        ref var actor = ref actors[id];
        if (actor.Vx == 0 && actor.Vy == 0)
            return false;

        int height = BodyHeight(id, actor), width = BodyWidth(id);
        actor.Vx = StepAxis(actor.Vx, horizontal: true);
        actor.Vy = StepAxis(actor.Vy, horizontal: false);
        return true;

        int StepAxis(int velocity, bool horizontal)
        {
            if (Math.Abs(velocity) < Scale / 8 ||
                !TryPushActor(id, velocity, horizontal, sourceTile: -1, height, width))
                return 0;
            return velocity * 3 / 4;
        }
    }

    private void StepBellEye(int id, uint seed)
    {
        bool pushed = StepBellEyePush(id);
        if (StepBellEyeAttack(id) || pushed || !Ready(id))
            return;
        ref Actor a = ref actors[id];
        if (ActionTick < a.StaggerUntil)
            return;
        var patrol = Tuning.Enemies.BellEye;
        uint noiseId = (uint)(id - PlayerCapacity + 3);
        // Use fixed-point samples and separate channels, keyed by slot and spawn generation.
        uint patrolSeed = unchecked(seed ^ ((uint)a.Generation * 0x9E3779B9u));
        int x = a.PatrolX + PatrolOffset(12, (uint)patrol.HorizontalPatrolPeriodTicks, noiseId, patrolSeed);
        int y = a.PatrolY + PatrolOffset(5, (uint)patrol.VerticalPatrolPeriodTicks, noiseId, patrolSeed ^ 0x431CB983);
        MoveFlyerToward(id, x, y, patrol);
    }

    private int PatrolOffset(int amplitude, uint period, uint id, uint seed) =>
        amplitude * Scale * (2 * Noise(period, id, seed) - IntegerValueNoise.Scale) / IntegerValueNoise.Scale;
}
