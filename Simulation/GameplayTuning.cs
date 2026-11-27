namespace Tower;

public sealed record GameplayTuning
{
    public PlayerTuning Player { get; init; } = new();
    public ArrowTuning Arrows { get; init; } = new();
    public EnemyTuning Enemies { get; init; } = new();
    public TileTuning Tiles { get; init; } = new();
}

public sealed record PlayerTuning
{
    public int StartingArrows { get; init; } = 3;
    public int ArrowInventoryCapacity { get; init; } = 12;
    public int ShieldProtectionTicks { get; init; } = 12;
    public int ShieldRecoilPercent { get; init; } = 45;
    public int ShieldRecoilLiftSpeed { get; init; } = 54;
    public int CatchStopTicks { get; init; }
    public int JumpBufferTicks { get; init; }
    public int CoyoteTicks { get; init; }
    public int DodgeCoyoteTicks { get; init; }
    public int DodgeTicks { get; init; }
    public int DodgeHoldTicks { get; init; }
    public int DodgeCooldownTicks { get; init; }
    public int HitGraceTicks { get; init; }
    public int JumpHoldTicks { get; init; }
    public int WingJumpHoldTicks { get; init; }
    public int GroundRunAcceleration { get; init; } = 72;
    public int AirRunAcceleration { get; init; } = 46;
    public int GroundRunBraking { get; init; } = 72;
    public int AirRunBraking { get; init; } = 46;
    public int JumpGravity { get; init; } = 64;
    public int HeldJumpGravity { get; init; } = 0;
    public int FallSpeed { get; init; } = 680;
    public int FastFallSpeed { get; init; } = 1024;
    public int DodgeSpeedRetentionPercent { get; init; } = 100;
    public int JumpSpeed { get; init; }
    public int WingJumpSpeed { get; init; }
    public int WallJumpSpeed { get; init; }
    public int DodgeSpeed { get; init; }
    public int SlideSpeed { get; init; }
    public int BoostTicks { get; init; }
    public int GroundBoostDrag { get; init; }
    public int AirBoostDrag { get; init; }
    public int MiracleBoostPercent { get; init; }
    public int TapBoostPercent { get; init; }
    public int SlideTapBoostPercent { get; init; }
    public int WallForceTicks { get; init; }
    public int ActorWidthPixels { get; init; }
    public int ActorHeightPixels { get; init; }
    public int ActorCrouchHeightPixels { get; init; }
}

public sealed record ArrowTuning
{
    public bool TeammateDamage { get; init; } = true;
    public bool ArrowSelfDamage { get; init; } = true;
    public int ArrowLaunchAssistRange { get; init; } = 28;
    public int ArrowLaunchAssistTurn { get; init; } = 128;
    public int ArrowSeekTurn { get; init; } = 32;
    public int ArrowTinkRadiusPixels { get; init; } = 3;
    public int ArrowTinkBounceSpeed { get; init; } = 58;
    public int ArrowShieldBounceSpeed { get; init; } = 42;
    public int ArrowShieldHopSpeed { get; init; } = 90;
    public int ArrowTinkHopSpeed { get; init; } = 108;
    public int ArrowTerrainSkimPercent { get; init; } = 18;
    public int ArrowBounceHorizontalDragPercent { get; init; } = 20;
    public int ArrowDeflectionGraceTicks { get; init; } = 10;
    public int ArrowDeflectionLethalFallSpeed { get; init; } = 60;
    public bool ShieldDeflectionsCanRearm { get; init; } = true;
    public int ArrowLethalSpeed { get; init; } = 45;
    public int ArrowLaunchSpeed { get; init; }
    public int ArrowLengthPixels { get; init; }
    public int ArrowThicknessPixels { get; init; }
    public int ArrowBurstTicks { get; init; }
    public int ArrowGravity { get; init; }
    public int ArrowTerminalSpeed { get; init; }
    public int ShooterGraceTicks { get; init; }
    public int ArrowSeekingRange { get; init; }
    public int DeflectedFallDistance { get; init; }
    public int ArrowPickupPaddingPixels { get; init; }
    public int ArrowDamageInsetPixels { get; init; }
}

public sealed record TileTuning
{
    public int PadJumpSpeed { get; init; }
    public CrusherTuning Crusher { get; init; } = new();
}

public sealed record CrusherTuning
{
    public int WarningTicks { get; init; } = 18;
    public int HoldTicks { get; init; } = 12;
    public int ResetTicks { get; init; } = 18;
    public int SlamSpeedPixelsPerSecond { get; init; } = 360;
    public int ReturnSpeedPixelsPerSecond { get; init; } = 120;
}
