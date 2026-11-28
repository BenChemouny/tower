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
}
