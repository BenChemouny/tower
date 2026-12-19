using System;
using static Tower.Simulation.FixedEasing;

namespace Tower.Simulation;

public readonly record struct FormationRay(MotionPoint Origin, MotionPoint Direction);

public static class ProjectileFormation
{
    // Q16 turns. The original fan keeps its exact tangent division order.
    public static FormationRay Ray(MotionPoint origin, MotionPoint direction, int i, int pulse,
        BossAttack attack, VolleySettings volley, PatternSettings pattern)
    {
        var (dx, dy) = direction;
        int count = volley.Rays;
        int turn = (pattern?.TurnDegrees ?? 0) * One / 360;
        if (pattern?.Shape == Formation.Radial)
            return new(origin, Trajectory.Orbit(default, 1024, 1024, i * One / count + turn * pulse));
        if (pattern?.Shape == Formation.Parallel)
        {
            long length = Math.Max(1, CoopWorld.IntegerSquareRoot((long)dx * dx + (long)dy * dy));
            int offset = (2 * i - count + 1) * volley.Spread * CoopWorld.Scale / 16;
            return new(new MotionPoint(origin.X - (int)(dy * (long)offset / length),
                origin.Y + (int)(dx * (long)offset / length)).Wrapped, direction);
        }
        if (pattern?.Shape == Formation.Rotating)
        {
            var (cos, sin) = Trajectory.Orbit(default, One, One, turn * pulse);
            (dx, dy) = ((int)(((long)dx * cos - (long)dy * sin) / One),
                (int)(((long)dy * cos + (long)dx * sin) / One));
        }
        bool split = (attack == BossAttack.Split) ^ (pattern?.Shape == Formation.Alternating && (pulse & 1) != 0);
        int index = split ? i + 1 : i;
        int tangent = (index + 1) / 2 * (index % 2 == 0 ? 1 : -1) * volley.Spread;
        return new(origin, new(dx - dy * tangent / 384, dy + dx * tangent / 384));
    }
}
