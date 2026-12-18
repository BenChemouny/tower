namespace Tower.Simulation;

public sealed record EnemyTuning
{
    public ArcherTuning Archer { get; init; } = new();
    public FlyingEyeTuning FlyingEye { get; init; } = new();
    public BellEyeTuning BellEye { get; init; } = new();
}

public sealed record ArcherAssistTuning : TargetingTuning
{
    public int ArrowLaunchAssistRange { get; init; } = 36;
    public int ArrowLaunchAssistTurn { get; init; } = 2196;
    public int ArrowSeekingRange { get; init; } = 70;
    public int ArrowSeekTurn { get; init; } = 36;
}

public sealed record ArcherTuning
{
    public ArcherAssistTuning ShotAssist { get; init; } = new()
    {
        LaunchConeDegrees = 65, SeekConeDegrees = 40, PreferAlignedTargets = false
    };
    public int MovementSpeedPixelsPerSecond { get; init; } = 62;
    public int ReactionTicks { get; init; } = 1;
    public int ShotIntervalTicks { get; init; } = 142;
    public int DefeatTicks { get; init; } = 9;
    public int DefeatTravelPixels { get; init; } = 5;
}

public abstract class FlightTuning
{
    public int MovementSpeedPixelsPerSecond { get; init; } = 60;
    public int HorizontalPatrolPeriodTicks { get; init; } = 102;
    public int VerticalPatrolPeriodTicks { get; init; } = 73;
    public abstract int DefeatTicks { get; init; }
    public abstract int DefeatTravelPixels { get; init; }
    public abstract int DefeatFallPixels { get; init; }
}

public sealed class FlyingEyeTuning : FlightTuning
{
    public override int DefeatTicks { get; init; } = 12;
    public override int DefeatTravelPixels { get; init; } = 8;
    public override int DefeatFallPixels { get; init; } = 8;
    public int BulletSpeedPixelsPerSecond { get; init; } = 145;
    public int InitialShotDelayTicks { get; init; } = 60;
    public int ReactionTicks { get; init; } = 15;
    public int ShotIntervalTicks { get; init; } = 120;
    public int ShotIntervalVariationTicks { get; init; } = 12;
    public int ShootingFrameTicks { get; init; } = 5;
    public int ShootingRangePixels { get; init; } = 120;
}

public sealed class BellEyeTuning : FlightTuning
{
    public int Health { get; init; } = 5;
    public int StaggerTicks { get; init; } = 6;
    public int EyeClosingTicks { get; init; } = 15;
    public int EyeClosedTicks { get; init; } = 30;
    public int EyeOpeningTicks { get; init; } = 15;
    public int ShootingRangePixels { get; init; } = 120;
    public int BulletSpeedPixelsPerSecond { get; init; } = 165;
    public int CooldownTicks { get; init; } = 90;
    public override int DefeatTicks { get; init; } = 17;
    public override int DefeatTravelPixels { get; init; } = 5;
    public override int DefeatFallPixels { get; init; } = 12;
}
