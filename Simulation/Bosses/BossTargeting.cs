using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    // Slot order breaks ties. Exclude the previous target only when there is
    // another eligible choice. All stored slot numbers are one-based.
    internal int ChooseBossTarget(int id, int previous, int exclude = 0, bool hand = false, int handSurface = -1)
    {
        ref var actor = ref actors[id];
        var rules = Tuning.Boss.Targeting;
        var (x, y) = handSurface < 0 ? BellMuzzle(id) :
            new MotionPoint(tiles[handSurface].X + TileWidth(handSurface) * Scale / 2, tiles[handSurface].Y);
        int best = 0, fallback = 0;
        long score = long.MaxValue;
        for (int slot = 0; slot < PlayerCount; slot++)
        {
            if (slot + 1 == exclude || !IsTangible(slot) || !rules.IncludeProtected && ProtectionLeft(slot) > 0)
                continue;
            var player = actors[slot];
            if (handSurface >= 0 && OnPlatformTop(player.X, player.Y, HalfActor,
                tiles[handSurface], TileWidth(handSurface) * Scale)) continue;
            int dx = Difference(x, player.X, Width);
            int dy = Difference(y, player.Y - ArrowOriginHeight(slot, player) * Scale, Height);
            long distance = (long)dx * dx + (long)dy * dy;
            long range = Tuning.Boss.Volley.Range * Scale;
            if (!hand && (distance == 0 || distance > range * range ||
                rules.RequireSight && !ArrowPathClear(x, y, dx, dy, blocksOnGlass: true)))
                continue;
            if (rules.AvoidRepeat && previous == slot + 1)
            {
                fallback = previous;
                continue;
            }
            long priority = rules.Policy switch
            {
                TargetPolicy.Farthest => -distance,
                TargetPolicy.Rotate => (slot + PlayerCount - previous) % PlayerCount,
                TargetPolicy.Varied => IntegerValueNoise.Sample((ulong)Boss(id).AttackNumber, 1, (uint)slot,
                    unchecked((uint)(actor.Generation * 31 + id))),
                _ => distance
            };
            if (priority >= score) continue;
            best = slot + 1;
            score = priority;
        }
        return best == 0 ? fallback : best;
    }

    private void TrackTarget(int target, ref int x, ref int y)
    {
        // Keep the last point when the player falls during tracking.
        if (target == 0 || !IsTangible(target - 1)) return;
        var actor = actors[target - 1];
        int lead = Tuning.Boss.Targeting.LeadTicks;
        x = Wrap(actor.X + actor.Vx * lead, Width * Scale);
        y = Wrap(actor.Y - ArrowOriginHeight(target - 1, actor) * Scale + actor.Vy * lead, Height * Scale);
    }
}
