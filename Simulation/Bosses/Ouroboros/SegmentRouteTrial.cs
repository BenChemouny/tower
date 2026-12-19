using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    // A bounded physics trial. Only diagnostics create this route. A destroyed
    // segment retains its place in the train, so the gap travels with the body.
    private const int SegmentSpacing = 24, SegmentCount = 8;
    private bool IsSegment(int index) =>
        index >= DynamicTileCount && parts[index - DynamicTileCount].Role == PartRole.Segment;

    internal void FixtureStartSegmentRoute()
    {
        if (partCount != 0 || SnapshotVersion < 64)
            throw new InvalidOperationException("Start the route in an empty v64 encounter.");
        for (int i = 0; i < SegmentCount; i++)
        {
            var point = SegmentPoint(-i * SegmentSpacing, 0);
            AddPart(BellEye, PartRole.Segment, point.X, point.Y, 18, 10);
            parts[i].Start = ActionTick;
            parts[i].Health = 2;
        }
    }

    // Arc length in unwrapped pixels. The first turn crosses X, the lower fork
    // crosses Y, then the head intersects the tail at distance 168.
    private static ArenaPoint SegmentPoint(int distance, int branch) => distance switch
    {
        <= 40 => new(380 + distance, 214),
        <= 84 => new(420, 214 + branch * (distance - 40)),
        <= 124 => new(504 - distance, 214 + branch * 44),
        <= 212 => new(380, 214 + branch * (168 - distance)),
        _ => new(380 - (distance - 212), 214 - branch * 44)
    };

    private void PlanSegmentRoute()
    {
        ref var head = ref parts[0];
        int distance = ActionTick - head.Start;
        // Only the leader samples the fork. Its stored decision survives a
        // restore, a player changing direction, or destruction of the lead slot.
        if (distance >= 40 && head.Target == 0)
        {
            head.Target = 1;
            for (int id = 0; id < PlayerCount; id++)
                if (IsTangible(id))
                {
                    head.Target = Difference(214 * Scale, actors[id].Y, Height) >= 0 ? 1 : -1;
                    break;
                }
        }
        for (int slot = 0; slot < partCount; slot++)
        {
            if (parts[slot].Health == 0) continue;
            int index = DynamicTileCount + slot;
            var point = SegmentPoint(distance - slot * SegmentSpacing, head.Target);
            var surface = tiles[index];
            handPlans[index] = new HandPlan(head.Owner,
                Difference(surface.X, point.X * Scale, Width),
                Difference(surface.Y, point.Y * Scale, Height), false);
        }
    }

    private bool StrikeSegment(int slot)
    {
        ref var part = ref parts[slot];
        if (part.Health == 0 || --part.Health > 0) return false;
        RemovePart(slot);
        Sounds |= WorldSound.Break;
        return true;
    }
}
