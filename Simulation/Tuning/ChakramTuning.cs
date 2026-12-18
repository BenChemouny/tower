namespace Tower.Simulation;

public sealed record ChakramTuning
{
    public int InventoryCapacity { get; init; } = 1;
    public int FlightSpeedPixelsPerSecond { get; init; } = 240;
    public int CollisionRadiusPixels { get; init; } = 4;
    public int Ricochets { get; init; } = 6;
    // atan(1/20) in degrees, the original clockwise spin.
    public decimal SpinAngleDegrees { get; init; } = 2.862405m;

    internal (int QuarterTurns, int SlopeMillionths) CompileSpin() => FixedMath.CompileAngle(SpinAngleDegrees);
}
