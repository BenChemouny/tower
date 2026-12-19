namespace Tower.Simulation;

// Two fronts expanding from the impact point. Pure sampling also supports
// historical Bell replays, which have no hazard records.
public readonly record struct Shockwave(int Speed, int Distance, int Width, int Height)
{
    public int At(int age) => age < 0 || age * Speed >= Distance ? -1 : age * Speed;
}

public sealed partial class CoopWorld
{
    private static readonly Shockwave TollWave = new(3, Width / 2, TollWaveWidth, TollWaveHeight);

    private void ApplyShockwave(MotionPoint origin, int distance, Shockwave wave)
    {
        if (distance < 0) return;
        for (int side = -1; side <= 1; side += 2)
            AreaContact(origin.X + side * distance * Scale, origin.Y, wave.Width * Scale / 2, wave.Height * Scale,
                side * wave.Speed * Scale);
    }
}
