using static Tower.Simulation.FixedEasing;
using static Tower.Simulation.CoopWorld;

namespace Tower.Simulation;

public enum PathRoute { Direct, Shortest, CrossX, CrossY, Unwrapped }

public readonly record struct MotionPoint(int X, int Y)
{
    public MotionPoint Wrapped => new(FixedMath.Wrap(X, Width * Scale), FixedMath.Wrap(Y, Height * Scale));
}

// Control points live in the continuous coordinate space of the chosen route.
// Wrap only when submitting the result to a wrapped body or drawing it.
public static class Trajectory
{
    public static MotionPoint Destination(MotionPoint start, MotionPoint end, PathRoute route)
    {
        static int Cross(int a, int b, int size) => b + (b > a ? -size : size) * Scale;
        return route switch
        {
            PathRoute.Shortest => new(start.X + FixedMath.Difference(start.X, end.X, Width),
                start.Y + FixedMath.Difference(start.Y, end.Y, Height)),
            PathRoute.CrossX => new(Cross(start.X, end.X, Width), end.Y),
            PathRoute.CrossY => new(end.X, Cross(start.Y, end.Y, Height)),
            _ => end
        };
    }

    public static MotionPoint Line(MotionPoint a, MotionPoint b, int t) => new(Lerp(a.X, b.X, t), Lerp(a.Y, b.Y, t));
    public static MotionPoint Quadratic(MotionPoint a, MotionPoint b, MotionPoint c, int t) =>
        Line(Line(a, b, t), Line(b, c, t), t);
    public static MotionPoint Cubic(MotionPoint a, MotionPoint b, MotionPoint c, MotionPoint d, int t) =>
        Line(Quadratic(a, b, c, t), Quadratic(b, c, d, t), t);
    public static MotionPoint Orbit(MotionPoint center, int radiusX, int radiusY, int angle) =>
        new(center.X + Lerp(0, radiusX, Sin(angle + One / 4)), center.Y + Lerp(0, radiusY, Sin(angle)));
    public static MotionPoint Arc(MotionPoint center, int radius, int startAngle, int endAngle, int t) =>
        Orbit(center, radius, radius, Lerp(startAngle, endAngle, t));
    public static MotionPoint Pendulum(MotionPoint pivot, int length, int amplitude, int t) =>
        Arc(pivot, length, One / 4 + amplitude, One / 4 - amplitude, t);
}
