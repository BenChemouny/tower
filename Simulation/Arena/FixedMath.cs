using System;

namespace Tower.Simulation;

internal static class FixedMath
{
    internal static int Approach(int value, int target, int delta) =>
        value + Math.Clamp(target - value, -delta, delta);
    internal static int SpeedPerTick(int pixelsPerSecond) => (pixelsPerSecond * CoopWorld.Scale + 30) / 60;
    internal static int Slice(int value, int step, int total) =>
        value * (step + 1) / total - value * step / total;
    internal static int Wrap(int value, int period) => (value % period + period) % period;
    internal static int Difference(int from, int to, int period) =>
        Wrap(to - from + period * CoopWorld.Scale / 2, period * CoopWorld.Scale) - period * CoopWorld.Scale / 2;

    internal static (int QuarterTurns, int SlopeMillionths) CompileAngle(decimal degrees)
    {
        // Reduce to ±45 degrees. Decimal arithmetic gives every peer the same
        // fixed-point tangent before the simulation starts stepping.
        int quarters = (int)decimal.Round(degrees / 90);
        decimal x = (degrees - 90 * quarters) * 0.0174532925199432957692369077m;
        decimal sinTerm = x, cosTerm = 1, sin = x, cos = 1;
        for (int n = 2; n <= 16; n += 2)
        {
            sinTerm *= -x * x / (n * (n + 1));
            cosTerm *= -x * x / (n * (n - 1));
            sin += sinTerm;
            cos += cosTerm;
        }
        return ((quarters + 4) % 4, (int)decimal.Round(1_000_000 * sin / cos));
    }
}
