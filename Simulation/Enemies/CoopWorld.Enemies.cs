using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private void StepEnemies(bool seeking)
    {
        const uint seed = 0xA19DCD13;
        for (int id = PlayerCapacity; id < actors.Length; id++)
        {
            if (!IsTangible(id))
                continue;
            if (IsFlyer(actors[id].Kind))
            {
                bool bellEye = actors[id].Kind == ArenaPieceKind.BellEye;
                bool pushed = bellEye && StepBellEyePush(id);
                bool attacking = bellEye ? StepBellEyeAttack(id) : StepFlyerAttack(id);
                if (!attacking && !pushed)
                    MoveFlyer(id, seed);
                continue;
            }

            uint noiseId = (uint)(id - PlayerCapacity + 3);
            bool jump = Noise(31, noiseId, seed ^ 0x8ED2A1F1) > 635;
            int run = Noise(57, noiseId, seed);
            CoopInput walker = run < 400 ? CoopInput.Left : run > 625 ? CoopInput.Right : 0;
            var archer = Tuning.Enemies.Archer;
            if (ActionTick % archer.ReactionTicks == 0 && ArcherShouldDodge(id))
                walker |= CoopInput.Dodge;
            int untilShot = ArcherTicksUntilShot(id);
            bool brace = actors[id].Kind == ArenaPieceKind.ArmorArcher && actors[id].Ammo > 0 &&
                untilShot <= ArcherDrawTicks && ArcherAim(id) != (0, 0);
            bool recovering = actors[id].Kind == ArenaPieceKind.ArmorArcher && ActionTick < actors[id].StaggerUntil;
            if (brace || recovering)
            {
                walker &= CoopInput.Dodge;
                jump = false;
            }
            MoveActor(id, walker | (jump ? CoopInput.Jump : 0), seeking);
            if (brace)
            {
                int facing = ArcherAim(id).X;
                if (facing != 0)
                    actors[id].Facing = facing;
            }
            if (untilShot == 0)
                EnemyShot(id, seeking);
        }
    }

    private int Noise(uint wavelength, uint id, uint seed) =>
        IntegerValueNoise.Sample((ulong)ActionTick, wavelength, id, seed);

    private void MoveFlyer(int id, uint seed)
    {
        if (!Ready(id))
            return;
        ref Actor a = ref actors[id];
        if (ActionTick < a.StaggerUntil)
            return;
        FlightTuning patrol = a.Kind == ArenaPieceKind.FlyingEye ? Tuning.Enemies.FlyingEye : Tuning.Enemies.BellEye;
        uint noiseId = (uint)(id - PlayerCapacity + 3);
        int x, y;
        if (a.Kind == ArenaPieceKind.BellEye)
        {
            // Use fixed-point samples and separate channels, keyed by slot and spawn generation.
            uint patrolSeed = unchecked(seed ^ ((uint)a.Generation * 0x9E3779B9u));
            x = a.PatrolX + PatrolOffset(12, (uint)patrol.HorizontalPatrolPeriodTicks, noiseId, patrolSeed);
            y = a.PatrolY + PatrolOffset(5, (uint)patrol.VerticalPatrolPeriodTicks, noiseId, patrolSeed ^ 0x431CB983);
        }
        else
        {
            x = a.PatrolX + (42 * Noise((uint)patrol.HorizontalPatrolPeriodTicks, noiseId, seed) / IntegerValueNoise.Scale - 21) * Scale;
            y = a.PatrolY + (10 * Noise((uint)patrol.VerticalPatrolPeriodTicks, noiseId, seed ^ 0x431CB983) / IntegerValueNoise.Scale - 5) * Scale;
        }
        int speed = SpeedPerTick(patrol.MovementSpeedPixelsPerSecond);
        x = Approach(a.X, x, speed);
        y = Approach(a.Y, y, speed);
        if (!MovementWorld.BlocksActor(a.Y, x, a.Y, false, BodyHeight(id, a), BodyWidth(id)) && !BodyAt(id, x, a.Y))
            a.X = x;
        if (MovementWorld.BlocksActor(a.Y, a.X, y, false, BodyHeight(id, a), BodyWidth(id)))
        {
            if (y > a.Y)
                TouchFallingPlatform(id, a, y);
        }
        else if (!BodyAt(id, a.X, y))
            a.Y = y;
    }

    private int PatrolOffset(int amplitude, uint period, uint id, uint seed) =>
        amplitude * Scale * (2 * Noise(period, id, seed) - IntegerValueNoise.Scale) / IntegerValueNoise.Scale;

    public const int ArcherDrawTicks = 37, ArcherRecoveryTicks = 32;

    public int ArcherTicksUntilShot(int id)
    {
        int period = Tuning.Enemies.Archer.ShotIntervalTicks;
        int phase = (ActionTick + (id - PlayerCapacity) * 11) % period;
        int remaining = Math.Min(60, period - 1) - phase;
        return remaining < 0 ? remaining + period : remaining;
    }

    public (int X, int Y) ArcherAim(int id)
    {
        Actor a = actors[id];
        int target = Nearest(a.X, a.Y, 0, PlayerCount);
        if (target < 0)
            return (0, 0);
        int dx = Difference(a.X, actors[target].X, Width);
        int dy = Difference(a.Y, actors[target].Y, Height);
        return (Math.Abs(dx) * 2 < Math.Abs(dy) ? 0 : Math.Sign(dx),
            Math.Abs(dy) * 2 < Math.Abs(dx) ? 0 : Math.Sign(dy));
    }

    private void EnemyShot(int id, bool seeking)
    {
        Actor a = actors[id];
        if (!IsTangible(id) || a.Ammo == 0)
            return;
        var (x, y) = ArcherAim(id);
        if ((x != 0 || y != 0) && Fire(id, x, y, seeking))
        {
            actors[id].Ammo--;
            if (a.Kind == ArenaPieceKind.ArmorArcher)
                actors[id].StaggerUntil = ActionTick + ArcherRecoveryTicks;
            ReportImpact(ImpactKind.ArcherRelease, id, a.X, a.Y, x, y);
        }
    }

    private int Nearest(int x, int y, int first, int end)
    {
        int best = -1;
        long bestDistance = long.MaxValue;
        for (int i = first; i < end; i++)
        {
            Actor a = actors[i];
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
}
