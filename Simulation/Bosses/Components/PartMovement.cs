using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private void PlanParts()
    {
        if (partCount > 0 && parts[0].Role == PartRole.Segment)
        {
            PlanSegmentRoute();
            return;
        }
        for (int slot = 0; slot < partCount; slot++)
        {
            ref readonly var part = ref parts[slot];
            if (!part.IsHand || part.Step == PartStep.Idle) continue;
            int index = DynamicTileCount + slot;
            var tile = tiles[index];
            var settings = Tuning.Boss.Hand;
            int age = part.Age(ActionTick);
            var easing = part.Step switch
            {
                PartStep.Pull or PartStep.Recoil => Easing.CubicOut,
                PartStep.Slam => settings.SlamCurve,
                PartStep.Lift => settings.RiseCurve,
                PartStep.Return => settings.ReturnCurve,
                PartStep.Sweep or PartStep.Clap => Easing.Linear,
                _ => Easing.Smoothstep
            };
            var tween = new FixedTween(part.Duration, easing);
            int x = part.Step == PartStep.Track ? Approach(tile.X, part.ToX, settings.TrackSpeed * Scale)
                : tween.Sample(part.FromX, part.ToX, age);
            if (SnapshotVersion >= 65 && part.Step is PartStep.Sweep or PartStep.Clap)
            {
                // Accelerate for 1/6 of the stroke, cruise, then brake for 1/6.
                const int one = FixedEasing.One;
                int t = tween.Progress(age), edge = Math.Min(t, one - t);
                int distance = edge < one / 6 ? (int)(18L * edge * edge / (5 * one)) : (12 * edge - one) / 10;
                x = FixedEasing.Lerp(part.FromX, part.ToX, t < one / 2 ? distance : one - distance);
            }
            int y = tween.Sample(part.FromY, part.ToY, age);
            // Hand strokes are axis-aligned. Reserve earlier sweeps in component order.
            int dx = HorizontalTravel(index, Math.Clamp(x, 0, (Width - part.Width) * Scale) - tile.X);
            int dy = Math.Clamp(y, 0, (Height - part.Height) * Scale) - tile.Y;
            bool blocked = x - tile.X != dx;
            if (dy != 0)
            {
                var (travel, hit) = PlatformTravel(index, Math.Abs(dy), dy > 0, planningHands: true);
                dy = Math.Sign(dy) * travel;
                blocked |= hit;
            }
            handPlans[index] = new HandPlan(part.Owner, dx, dy, blocked);
        }
    }

    // Temporary per-move mask. The leading segment owns a rider at a crossing.
    private int segmentRiders;
    private void MoveParts()
    {
        segmentRiders = 0;
        for (int slot = 0; slot < partCount; slot++)
        {
            int index = DynamicTileCount + slot;
            var plan = handPlans[index];
            if (plan.Owner == 0) continue;
            ref var tile = ref tiles[index];
            if (plan.Dx != 0) MovePlatform(index, tile.X + plan.Dx, horizontal: true);
            if (plan.Dy != 0) MovePlatform(index, tile.Y + plan.Dy, horizontal: false);
            if (parts[slot].IsHand)
                FinishStroke(slot, handPlans[index]);
            else if (IsSegment(index))
            {
                tile.X = Wrap(tile.X, Width * Scale);
                tile.Y = Wrap(tile.Y, Height * Scale);
            }
        }
    }

    // Test passive strokes before moving any rider. A ceiling can interrupt a lift,
    // but only a committed attack can compress players.
    private bool PassiveHandBlocked(int index, int delta, bool horizontal)
    {
        if (!Tuning.PracticeSafe && parts[index - DynamicTileCount].Step is PartStep.Slam or PartStep.Sweep or PartStep.Clap) return false;
        for (int id = 0; id < PlayerCount; id++)
        {
            if (!IsTangible(id)) continue;
            var a = actors[id];
            int h = BodyHeight(id, a);
            int x = Wrap(a.X + (horizontal ? delta : 0), Width * Scale);
            int y = Wrap(a.Y + (horizontal ? 0 : delta), Height * Scale);
            if (TileOverlapsBody(index, a.X, a.Y, h, HalfActor) &&
                (MovementWorld.BlocksActor(a.Y, x, y, false, h, ActorWidth, index) || BodyAt(id, x, y)))
                return true;
        }
        return false;
    }
}
