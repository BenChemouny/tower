namespace Tower;

public sealed class GameplayTuning
{
    public int ActorWidthPixels { get; init; }
    public int ActorHeightPixels { get; init; }
    public int ActorCrouchHeightPixels { get; init; }
    public int ArrowPickupPaddingPixels { get; init; }
    public int ArrowDamageInsetPixels { get; init; }
    public bool TeammateDamage { get; init; } = true;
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
    public int StartingArrows { get; init; } = 3;
    public int ArrowInventoryCapacity { get; init; } = 12;
    public bool ArrowSelfDamage { get; init; } = true;
    public int ArrowSeekTurn { get; init; } = 10;
    public int ArrowTinkRadiusPixels { get; init; } = 3;
    public int ArrowTinkBounceSpeed { get; init; } = 58;
    public int ArrowShieldBounceSpeed { get; init; } = 42;
    public int ArrowBounceHorizontalDragPercent { get; init; } = 20;
    public int ArrowDeflectionGraceTicks { get; init; } = 10;
    public int ArrowDeflectionLethalFallSpeed { get; init; } = 60;
    public bool ShieldDeflectionsCanRearm { get; init; } = true;
    public int ShieldProtectionTicks { get; init; } = 12;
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
    public int JumpSpeed { get; init; }
    public int PadJumpSpeed { get; init; }
    public int WingJumpSpeed { get; init; }
    public int WallJumpSpeed { get; init; }
    public int DodgeSpeed { get; init; }
    public int SlideSpeed { get; init; }
    public int BoostTicks { get; init; }
    public int GroundBoostDrag { get; init; }
    public int AirBoostDrag { get; init; }
    public int MiracleBoostPercent { get; init; }
    public int WallForceTicks { get; init; }
    public int TapBoostPercent { get; init; }
    public int SlideTapBoostPercent { get; init; }
}
