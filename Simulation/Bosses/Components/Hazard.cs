using System;
using static Tower.Simulation.FixedMath;
using System.Runtime.InteropServices;

namespace Tower.Simulation;

public enum HazardStage { Inactive, Warning, Active, Dissipating }

// Width and height in pixels. Position and velocity are fixed-point. An attachment
// uses the top-left of the component as its moving origin.
[StructLayout(LayoutKind.Sequential)]
public struct Hazard
{
    public int Part, Generation, X, Y, Width, Height, Vx, Vy, Start, Active, End, Remove, HitMask, Dodgeable;
}

public sealed partial class CoopWorld
{
    private const int HazardCapacity = 16;
    private readonly Hazard[] hazards = new Hazard[HazardCapacity];
    public ReadOnlySpan<Hazard> Hazards => hazards;
    public HazardStage StageOf(in Hazard h) => h.Remove == 0 || ActionTick >= h.Remove ? HazardStage.Inactive :
        ActionTick < h.Active ? HazardStage.Warning : ActionTick < h.End ? HazardStage.Active : HazardStage.Dissipating;

    internal bool AddHazard(ArenaRect area, int warning, int duration, int fade, int part = -1,
        int vx = 0, int vy = 0, bool dodgeable = true)
    {
        if (SnapshotVersion < 66 || area.Width <= 0 || area.Height <= 0 || duration < 1 || warning < 0 || fade < 0 ||
            part < -1 || part >= partCount) return false;
        foreach (ref var h in hazards.AsSpan())
        {
            if (h.Remove > ActionTick) continue;
            int active = ActionTick + warning;
            h = new Hazard
            {
                Part = part + 1, Generation = part < 0 ? 0 : parts[part].Generation,
                X = area.X * Scale, Y = area.Y * Scale, Width = area.Width, Height = area.Height, Vx = vx, Vy = vy,
                Start = ActionTick, Active = active, End = active + duration, Remove = active + duration + fade,
                Dodgeable = dodgeable ? 1 : 0
            };
            return true;
        }
        return false;
    }

    public MotionPoint HazardPosition(in Hazard h)
    {
        int t = Math.Clamp(ActionTick - h.Active, 0, h.End - h.Active);
        var tile = h.Part == 0 ? default : tiles[DynamicTileCount + h.Part - 1];
        return new MotionPoint(tile.X + h.X + t * h.Vx, tile.Y + h.Y + t * h.Vy).Wrapped;
    }

    private void StepHazards()
    {
        foreach (ref var h in hazards.AsSpan())
        {
            if (h.Remove == 0) continue;
            if (ActionTick >= h.Remove || h.Part > partCount ||
                h.Part != 0 && parts[h.Part - 1].Generation != h.Generation)
            {
                h = default;
                continue;
            }
            if (StageOf(h) != HazardStage.Active) continue;
            var (x, y) = HazardPosition(h);
            for (int i = 0; i < PlayerCount; i++)
            {
                var a = actors[i];
                if ((h.HitMask & (1 << i)) != 0 || !IsTangible(i) || ProtectionLeft(i) > 0 ||
                    h.Dodgeable != 0 && IsCatchProtected(a)) continue;
                int dy = Difference(y, a.Y, Height);
                if (Math.Abs(Difference(x + h.Width * Scale / 2, a.X, Width)) >= h.Width * Scale / 2 + HalfActor ||
                    dy <= 0 || dy >= (h.Height + BodyHeight(i, a)) * Scale) continue;
                h.HitMask |= 1 << i;
                Hurt(i, h.Vx, h.Vy);
            }
        }
    }
}
