using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private void ApplySeeking(ref Arrow arrow, bool seeking, bool launching = false)
    {
        var settings = ProjectileTuning(arrow);
        int range = launching ? settings.ArrowLaunchAssistRange : settings.ArrowSeekingRange;
        int turnCap = launching ? settings.ArrowLaunchAssistTurn : settings.ArrowSeekTurn;
        if (!seeking || range == 0 || turnCap == 0 || arrow.SeekTarget < 0)
            return;

        int first = arrow.Owner < PlayerCapacity && !Arena.PvP ? PlayerCapacity : 0;
        int end = arrow.Owner < PlayerCapacity ? actors.Length : PlayerCount;
        int locked = arrow.SeekTarget - 1;
        if (!launching && locked >= first && locked < end &&
            SeekCandidate(arrow, locked, range, turnCap, launching, out _, out int lockedTurn))
        {
            Steer(ref arrow, lockedTurn);
            return;
        }

        int best = -1, turn = 0;
        long bestDistance = long.MaxValue;
        for (int i = first; i < end; i++)
            if (SeekCandidate(arrow, i, range, turnCap, launching, out long distance, out int candidateTurn) &&
                distance < bestDistance)
            {
                best = i;
                bestDistance = distance;
                turn = candidateTurn;
            }
        if (!launching)
            arrow.SeekTarget = best + 1;
        Steer(ref arrow, turn);
    }

    private bool SeekCandidate(Arrow arrow, int target, int range, int turnCap, bool launching,
        out long distance, out int turn)
    {
        distance = 0;
        turn = 0;
        var actor = actors[target];
        if (IsArrowOwner(arrow, target) || !IsTangible(target) || (arrow.HitMask & (1 << target)) != 0)
            return false;
        int dx = Difference(arrow.X, actor.X, Width);
        int dy = Difference(arrow.Y, actor.Y - ArrowOriginHeight(target, actor) * Scale, Height);
        distance = (long)dx * dx + (long)dy * dy;
        long dot = (long)dx * arrow.Vx + (long)dy * arrow.Vy;
        long cross = (long)dy * arrow.Vx - (long)dx * arrow.Vy;
        // Tangent limits in fixed point: 65 degrees on release, 40 degrees in flight.
        bool outsideCone = Tuning.ExpandedArrowContact
            ? Math.Abs(cross) * 1024 > dot * (launching ? 2196 : 859)
            : launching ? Math.Abs(cross) * 2 > dot : Math.Abs(cross) * 4 > dot * 3;
        if (distance > (long)range * range * Scale * Scale || dot <= 0 ||
            outsideCone ||
            !ArrowPathClear(arrow.X, arrow.Y, dx, dy))
            return false;
        turn = (int)Math.Clamp(cross * 1024 / dot, -turnCap, turnCap);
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
