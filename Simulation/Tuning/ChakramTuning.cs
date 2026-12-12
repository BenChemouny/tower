using System;

namespace Tower.Simulation;

public sealed record ChakramTuning
{
    public int FlightSpeedPixelsPerSecond { get; init; } = 240;
    public int CollisionRadiusPixels { get; init; } = 4;
    public int Ricochets { get; init; } = 6;
    // atan(1/20) in degrees, the original clockwise spin.
    public decimal SpinAngleDegrees { get; init; } = 2.862405m;

    internal (int QuarterTurns, int SlopeMillionths) CompileSpin()
    {
        // Reduce to ±45 degrees. Decimal arithmetic gives every peer the same
        // fixed-point tangent before the simulation starts stepping.
        int quarters = (int)decimal.Round(SpinAngleDegrees / 90);
        decimal x = (SpinAngleDegrees - 90 * quarters) * 0.0174532925199432957692369077m;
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
