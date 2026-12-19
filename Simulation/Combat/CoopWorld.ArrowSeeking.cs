using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private readonly ShotAssist bowAssist, spearAssist, archerAssist;

    // Store a ratio so even a 90° half-cone can be tested without division.
    private readonly record struct AssistPhase(int Range, int TurnCap, int Sin, int Cos)
    {
        public static AssistPhase Compile(int range, int turn, decimal degrees)
        {
            var (quarters, slope) = CompileAngle(degrees);
            return quarters == 0 ? new(range, turn, slope, 1_000_000) : new(range, turn, 1_000_000, -slope);
        }
    }

    private readonly record struct ShotAssist(AssistPhase Launch, AssistPhase Flight, bool PreferAligned)
    {
        public static ShotAssist Compile(ArrowTuning shot, GameplayTuning tuning)
        {
            int range = shot.ArrowLaunchAssistRange, turn = shot.ArrowLaunchAssistTurn;
            int seekRange = shot.ArrowSeekingRange, seekTurn = shot.ArrowSeekTurn;
            if (tuning.LegacyShotAssist)
                return tuning.ExpandedArrowContact
                    ? new(new(range, turn, 2196, 1024), new(seekRange, seekTurn, 859, 1024), false)
                    : new(new(range, turn, 1, 2), new(seekRange, seekTurn, 3, 4), false);
            return Compile(shot.Targeting, range, turn, seekRange, seekTurn);
        }

        public static ShotAssist Compile(ArcherAssistTuning archer) =>
            Compile(archer, archer.ArrowLaunchAssistRange, archer.ArrowLaunchAssistTurn,
                archer.ArrowSeekingRange, archer.ArrowSeekTurn);

        private static ShotAssist Compile(TargetingTuning targeting, int range, int turn, int seekRange, int seekTurn) =>
            new(AssistPhase.Compile(range, turn, targeting.LaunchConeDegrees),
                AssistPhase.Compile(seekRange, seekTurn, targeting.SeekConeDegrees), targeting.PreferAlignedTargets);
    }

    private readonly record struct AimCandidate(long DistanceSquared, long Cross, long Dot)
    {
        public bool BetterThan(AimCandidate other, bool preferAligned)
        {
            if (preferAligned)
            {
                // Compare absolute tangents before rounding or limiting the steering turn.
                Int128 left = (Int128)Math.Abs(Cross) * other.Dot;
                Int128 right = (Int128)Math.Abs(other.Cross) * Dot;
                if (left != right) return left < right;
            }
            return DistanceSquared < other.DistanceSquared;
        }

        public int Turn(int cap) => (int)Math.Clamp(Cross * 1024 / Dot, -cap, cap);
    }

    private void ApplySeeking(ref Arrow arrow, bool seeking, bool launching = false)
    {
        if (!seeking || arrow.SeekTarget < 0)
            return;
        var assist = IsSpear(arrow) ? spearAssist : arrow.Owner >= PlayerCapacity ? archerAssist : bowAssist;
        var phase = launching ? assist.Launch : assist.Flight;
        if (phase.Range == 0 || phase.TurnCap == 0)
            return;

        int first = arrow.Owner < PlayerCapacity && !Arena.PvP ? PlayerCapacity : 0;
        int end = arrow.Owner < PlayerCapacity ? actors.Length : PlayerCount;
        int locked = arrow.SeekTarget - 1;
        if (!launching && locked >= first && locked < end &&
            SeekCandidate(arrow, locked, phase, out var retained))
        {
            Steer(ref arrow, retained.Turn(phase.TurnCap));
            return;
        }

        int best = -1;
        AimCandidate selected = default;
        for (int i = first; i < end; i++)
            if (SeekCandidate(arrow, i, phase, out var candidate) &&
                (best < 0 || candidate.BetterThan(selected, assist.PreferAligned)))
            {
                best = i;
                selected = candidate;
            }
        if (!launching)
            arrow.SeekTarget = best + 1;
        if (best >= 0)
            Steer(ref arrow, selected.Turn(phase.TurnCap));
    }

    private bool SeekCandidate(Arrow arrow, int target, AssistPhase phase, out AimCandidate candidate)
    {
        candidate = default;
        var actor = actors[target];
        if (actor.Kind == ArenaPieceKind.Colossus && HeadArmored(target, ContactSector(target, arrow.X, arrow.Y)))
            return false;
        if (IsArrowOwner(arrow, target) || !IsTangible(target) || (arrow.HitMask & (1 << target)) != 0)
            return false;
        int dx = Difference(arrow.X, actor.X, Width);
        int dy = Difference(arrow.Y, actor.Y - ArrowOriginHeight(target, actor) * Scale, Height);
        long distance = (long)dx * dx + (long)dy * dy;
        long dot = (long)dx * arrow.Vx + (long)dy * arrow.Vy;
        long cross = (long)dy * arrow.Vx - (long)dx * arrow.Vy;
        if (distance > (long)phase.Range * phase.Range * Scale * Scale || dot <= 0 ||
            Math.Abs(cross) * phase.Cos > dot * phase.Sin ||
            !ArrowPathClear(arrow.X, arrow.Y, dx, dy))
            return false;
        candidate = new(distance, cross, dot);
        return true;
    }

    private bool ArrowPathClear(int x, int y, int dx, int dy, bool blocksOnGlass = false)
    {
        int steps = (Math.Max(Math.Abs(dx), Math.Abs(dy)) + Scale - 1) / Scale;
        int previousY = y;
        for (int i = 1; i <= steps; i++)
        {
            int nextY = Wrap(y + dy * i / steps, Height * Scale);
            if (FindArrowTerrain(Wrap(x + dx * i / steps, Width * Scale), nextY, previousY, blocksOnGlass) >= 0)
                return false;
            previousY = nextY;
        }
        return true;
    }

    private void Steer(ref Arrow arrow, int turn)
    {
        if (turn == 0)
            return;

        // Rotate by atan(turn / 1024) while preserving speed to fixed-point precision.
        long length = IntegerSquareRoot(((long)1024 * 1024 + turn * turn) << 20);
        int vx = arrow.Vx, vy = arrow.Vy;
        int RoundedComponent(long component) =>
            (int)((component * 1024 + Math.Sign(component) * (length / 2)) / length);
        arrow.Vx = RoundedComponent(1024L * vx - turn * vy);
        arrow.Vy = RoundedComponent(1024L * vy + turn * vx);
    }
}
