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

    private const int ChargeSpacing = 15, ChargePeriod = SegmentCount * ChargeSpacing;

    internal void FixtureStartSegmentRoute(bool combat = false)
    {
        if (partCount != 0 || SnapshotVersion < 64)
            throw new InvalidOperationException("Start the route in an empty v64 encounter.");
        if (combat && SnapshotVersion < 66)
            throw new InvalidOperationException("Combat routes need the v66 hazard pool.");
        for (int i = 0; i < SegmentCount; i++)
        {
            var point = SegmentPoint(-i * SegmentSpacing, 0);
            AddPart(BellEye, PartRole.Segment, point.X, point.Y, 18, 10);
            parts[i].Start = ActionTick;
            parts[i].Health = 2;
        }
        if (!combat) return;
        parts[0].Duration = ChargePeriod;
        PlanCharge(0);
    }

    private void PlanCharge(int age)
    {
        // Chain from the head. A severed link leaves downstream riders safe.
        if (age % ChargeSpacing != 0) return;
        int slot = 1 + age / ChargeSpacing;
        if (slot >= SegmentCount) return;
        for (int i = 0; i <= slot; i++)
            if (parts[i].Health == 0) return;
        // Conductive plates keep a live surface for one extra beat.
        int active = slot is 2 or 5 ? 2 * ChargeSpacing : ChargeSpacing;
        AddHazard(new(0, -5, parts[slot].Width, 6), ChargeSpacing, active, 3, part: slot);
    }

    private bool SegmentVulnerable(int slot)
    {
        if (parts[0].Duration == 0) return true;
        return slot switch
        {
            0 => (ActionTick - parts[0].Start) % ChargePeriod >= 5 * ChargeSpacing,
            3 or 6 or 7 => true,
            _ => false
        };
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
        if (head.Duration > 0) PlanCharge(distance % head.Duration);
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
        // The next plate may already be telegraphing this pulse.
        if (parts[0].Duration > 0)
            foreach (ref var h in hazards.AsSpan())
                if (h.Part > slot + 1 && StageOf(h) == HazardStage.Warning) h = default;
        Sounds |= WorldSound.Break;
        return true;
    }
}
