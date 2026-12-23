namespace Tower.Simulation;

internal enum BellEyeAimMode
{
    ContinuousRoute,
    ShortestRoute,
    TrackOnPulse,
    LockOnAcquisition
}

public sealed record CorpseFadeTuning
{
    public int DelayTicks { get; init; } = 30;
    public int DurationTicks { get; init; } = 30;
}

public sealed record CorpseRules
{
    public bool Players { get; init; } = true;
    public bool Archer { get; init; } = true;
    public bool ArmorArcher { get; init; } = true;
    public bool FlyingEye { get; init; } = true;
    public bool BellEye { get; init; }
    public CorpseFadeTuning Fade { get; init; } = new();
}

public sealed record GameplayTuning
{
    internal CorpseRules CorpseRules { get; init; } = new();
    internal MatchRules Rules { get; init; } = MatchRules.Default;
    internal bool LegacySingleInventory { get; init; }
    internal bool LegacyLaunchClearance { get; init; }
    internal bool LegacyPartialLaunchClearance { get; init; }
    internal bool LegacyNoChakramDashShots { get; init; }
    internal bool LegacySealContacts { get; init; }
    internal bool LegacyBowRefill { get; init; }
    internal bool LegacyCollectorExchange { get; init; }
    internal bool LegacyBowRevival { get; init; }
    internal BossTuning Boss { get; init; } = new();
    internal int PreviewHP { get; init; }
    internal int PreviewArmor { get; init; } = -1;
    internal int PreviewSwing { get; init; }
    internal int PreviewBeat { get; init; }
    internal int PreviewWave { get; init; }
    internal BossPreviewMode BossPreview { get; init; }
    internal bool PracticeSafe { get; init; }
    internal int StartBossPhase { get; init; } = 1;
    internal bool BossInvincible { get; init; }
    internal BossAttack ForceAttack { get; init; }
    internal bool LegacyBossSequences { get; init; }
    internal bool LegacyCollectorRacks { get; init; }
    internal bool LegacyWeaponPools { get; init; }
    internal bool LegacyPlateQueue { get; init; }
    internal bool LegacyCrushers { get; init; }
    internal bool LegacyBossActors { get; init; }
    internal bool LegacyBulletContacts { get; init; }
    internal bool LegacyChakramSelfHits { get; init; }
    internal bool LegacyNoGifts { get; init; }
    internal bool LegacyOpenOvertime { get; init; }
    internal bool LegacySharedLives { get; init; }
    internal bool LegacyUnscoredPvP { get; init; }
    internal bool LegacyUnlimitedRespawns { get; init; }
    internal bool LegacyShotAssist { get; init; }
    internal bool LegacyChakramDeflectOnly { get; init; }
    internal bool LegacyDashContacts { get; init; }
    internal bool LegacyChakramImmunity { get; init; }
    internal bool LegacyProjectileSafety { get; init; }
    internal bool LegacyFadedCarriers { get; init; }
    internal bool LegacyProjectileInteractions { get; init; }
    internal bool LegacyFreeChakrams { get; init; }
    internal bool LegacyChakramQuarters { get; init; }
    internal bool LegacyReflections { get; init; }
    internal bool LegacySpearPassThrough { get; init; }
    internal bool LegacySingleColorChakram { get; init; }
    internal bool LegacyHaloBow { get; init; }
    internal ChakramTuning Chakram { get; init; } = new();
    internal bool LegacyHalo { get; init; }
    internal bool LegacyCorpses { get; init; }
    internal BellEyeAimMode BellEyeAim { get; init; }
    internal bool BellEyeArmorCycle { get; init; } = true;
    internal bool DashCancelShots { get; init; } = true;
    internal bool WallJumpCancelsDash { get; init; } = true;
    internal bool SlideJumpPriority { get; init; } = true;
    internal bool WallJumpTapBoost { get; init; } = true;
    internal bool ExpandedArrowContact { get; init; } = true;
    internal bool LegacySpearContacts { get; init; }
    internal bool LegacyDashBlocksSpears { get; init; }
    internal bool LegacySpearRefill { get; init; }
    internal bool LegacyPlantedGuard { get; init; }
    internal bool LegacySpawnShield { get; init; }
    internal bool DodgeJumpPriority { get; init; } = true;
    public PlayerTuning Player { get; init; } = new();
    internal PeltastTuning Peltast { get; init; } = new();
    public ArrowTuning Arrows { get; init; } = new();
    public EnemyTuning Enemies { get; init; } = new();
    public TileTuning Tiles { get; init; } = new();
}

public sealed record RespawnTuning
{
    public int DelayTicks { get; init; } = 90;
    public int ProtectionTicks { get; init; } = 60;
    public int ReviveStartDistancePixels { get; init; } = 16;
    public int ReviveHoldDistancePixels { get; init; } = 24;
    public int ReviveHoldTicks { get; init; } = 30;
    public int RevivedProtectionTicks { get; init; } = 90;
    public int ReviverProtectionTicks { get; init; } = 30;
}

public sealed record PlayerTuning
{
    public int StartingArrows { get; init; } = 3;
    public int ArrowInventoryCapacity { get; init; } = 12;
    public RespawnTuning Respawn { get; init; } = new();
    public int ShieldProtectionTicks { get; init; } = 12;
    public int ShieldRecoilPercent { get; init; } = 45;
    public int ShieldRecoilLiftSpeed { get; init; } = 54;
    public int CatchStopTicks { get; init; }
    public int JumpBufferTicks { get; init; }
    public int DodgeBufferTicks { get; init; } = 3;
    public int JumpStepUpPixels { get; init; } = 2;
    public int HyperCarryCapPixelsPerSecond { get; init; } = 420;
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
    public int LedgeHangDepthPixels { get; init; } = 16;
    public int WallSlideStartSpeedPixelsPerSecond { get; init; } = 30;
    public int WallSlideMaxSpeedPixelsPerSecond { get; init; } = 96;
    public int WallSlideRampTicks { get; init; } = 110;
    public int LedgeJumpGraceTicks { get; init; } = 12;
    public int RunSpeedPixelsPerSecond { get; init; } = 90;
    public int RunJumpBoost { get; init; } = 100;
    public int LedgeJumpInwardSpeedPixelsPerSecond { get; init; } = 90;
    public int LiftMomentumTicks { get; init; } = 10;
    public int MaxLiftBoostXPixelsPerSecond { get; init; } = 250;
    public int MaxLiftBoostUpPixelsPerSecond { get; init; } = 130;
    public int WallRetentionTicks { get; init; } = 4;
    public int SuperJumpHorizontalSpeedPixelsPerSecond { get; init; } = 260;
    public int SuperJumpVerticalSpeedPixelsPerSecond { get; init; } = 105;
    public int SuperWallJumpHorizontalSpeedPixelsPerSecond { get; init; } = 170;
    public int SuperWallJumpVerticalSpeedPixelsPerSecond { get; init; } = 160;
    public int HyperHorizontalSpeedPercent { get; init; } = 125;
    public int HyperVerticalSpeedPercent { get; init; } = 50;
    public int DodgeLandingSlideBoostPercent { get; init; } = 120;
    public int WallContactDistancePixels { get; init; } = 1;
    public int WallSlideFloorClearancePixels { get; init; } = 5;
    public int LedgeSideProbePixels { get; init; } = 2;
    public int LedgeSearchHeightPixels { get; init; } = 9;
    public int LedgeFloorClearancePixels { get; init; } = 5;
    public int DodgeCornerCorrectionPixels { get; init; } = 4;
    public int CeilingCornerCorrectionPixels { get; init; } = 4;
    public int UpwardDodgeCeilingCornerCorrectionPixels { get; init; } = 5;
    public int StompBounceSpeed { get; init; } = 420;
}

public sealed record PeltastTuning
{
    public int InventoryCapacity { get; init; } = 1;
    public ArrowTuning Throw { get; init; } = new()
    {
        ArrowLaunchAssistTurn = 320, ArrowSeekTurn = 16
    };
    public int GuardRadiusPixels { get; init; } = 16;
    public int GuardMinDotPercent { get; init; } = 20;
    public PerfectBlockTuning PerfectBlock { get; init; } = new();
}

public sealed record PerfectBlockTuning
{
    public int WindowTicks { get; init; } = 6;
    public int FailedCooldownTicks { get; init; } = 20;
    public bool ResetCooldownOnSuccess { get; init; } = true;
    public bool ReflectMultipleProjectiles { get; init; } = true;
    public bool RestoreChakramEnergy { get; init; } = true;
    public int ReflectionSpeedPercent { get; init; } = 100;
}

public record TargetingTuning
{
    public decimal LaunchConeDegrees { get; init; } = 65;
    public decimal SeekConeDegrees { get; init; } = 40;
    public bool PreferAlignedTargets { get; init; } = true;
}

public sealed record PlayerTargetingTuning : TargetingTuning
{
    public bool SeekAfterPerfectBlock { get; init; } = true;
}

public sealed record ArrowTuning
{
    internal const int TipAnchorNumerator = 13;
    internal const int TipAnchorDenominator = 14;

    public bool TeammateDamage { get; init; } = true;
    public bool ArrowSelfDamage { get; init; } = true;
    public PlayerTargetingTuning Targeting { get; init; } = new();
    public int ArrowLaunchAssistRange { get; init; } = 36;
    public int ArrowLaunchAssistTurn { get; init; } = 2196;
    public int ArrowSeekTurn { get; init; } = 36;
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
    public int ArrowSeekingRange { get; init; } = 70;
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
