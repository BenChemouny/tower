using System;

namespace Tower.Simulation;

public enum Easing { Linear, QuadIn, QuadOut, CubicIn, CubicOut, CubicInOut, Smoothstep, SineInOut, BackOut }

// Q16 progress, including a small intentional overshoot for BackOut. Positions
// remain in the world's 1/256-pixel units. No incremental integration.
public static class FixedEasing
{
    public const int One = 65536;

    public static int Lerp(int a, int b, int t) => a + (int)(((long)b - a) * t / One);
    private static int Square(int x) => (int)((long)x * x / One);
    private static int Cube(int x) => (int)((long)x * x * x / ((long)One * One));

    // Bhaskara's rational approximation on a half turn, mirrored for the other half.
    public static int Sin(int turns)
    {
        int angle = FixedMath.Wrap(turns, One);
        long x = angle % (One / 2);
        long p = x * (One / 2 - x);
        int magnitude = (int)(16 * p * One / (5L * One * One / 4 - 4 * p));
        return angle >= One / 2 ? -magnitude : magnitude;
    }

    public static int Evaluate(Easing easing, int progress)
    {
        int t = Math.Clamp(progress, 0, One), u = One - t;
        return easing switch
        {
            Easing.Linear => t,
            Easing.QuadIn => Square(t),
            Easing.QuadOut => One - Square(u),
            Easing.CubicIn => Cube(t),
            Easing.CubicOut => One - Cube(u),
            Easing.CubicInOut => t < One / 2 ? Cube(t * 2) / 2 : One - Cube(u * 2) / 2,
            Easing.Smoothstep => (int)((long)t * t * (3 * One - 2 * t) / ((long)One * One)),
            Easing.SineInOut => (One - Sin(One / 4 + t / 2)) / 2,
            Easing.BackOut => One + (17 * Square(u) - 27 * Cube(u)) / 10,
            _ => throw new ArgumentOutOfRangeException(nameof(easing))
        };
    }
}

public readonly record struct FixedTween(int Duration, Easing Curve = Easing.Linear,
    int Delay = 0, int Hold = 0, int Repeats = 0, bool Reverse = false)
{
    public int Progress(int elapsed)
    {
        if (Duration < 1 || Delay < 0 || Hold < 0 || Repeats < 0)
            throw new ArgumentOutOfRangeException(nameof(Duration));
        long age = Math.Max(0L, (long)elapsed - Delay), cycle = (long)Duration + Hold;
        long pass = Math.Min(Repeats, age / cycle);
        long offset = Math.Min(Duration, age - pass * cycle);
        if (Reverse && (pass & 1) != 0) offset = Duration - offset;
        return FixedEasing.Evaluate(Curve, (int)(offset * FixedEasing.One / Duration));
    }

    public int Sample(int start, int end, int elapsed) => FixedEasing.Lerp(start, end, Progress(elapsed));
}
