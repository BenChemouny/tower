using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

using Tower.Simulation;

namespace Tower.Session.Configuration;

internal static class GameplayConfiguration
{
    public static GameplayTuning Current { get; } = Load();
    public static string Fingerprint { get; } =
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { CoopWorld.StateVersion, CoopWorld.Width, CoopWorld.Height, Tuning = Current })));
    private static readonly byte[] fingerprintBytes = Convert.FromHexString(Fingerprint);
    internal static ReadOnlySpan<byte> FingerprintBytes => fingerprintBytes;

    private static GameplayTuning Load()
    {
        var player = ConfigFile.Read<PlayerTuning>("player.json");
        var arrows = ConfigFile.Read<ArrowTuning>("arrows.json");

        if (player.ActorWidthPixels is < 3 or > 20 ||
            player.ActorHeightPixels is < 3 or > 32 || player.ActorCrouchHeightPixels < 3 ||
            player.ActorCrouchHeightPixels > player.ActorHeightPixels ||
            player.LedgeHangDepthPixels is < 1 or > 32 ||
            player.WallSlideStartSpeedPixelsPerSecond < 0 || player.WallSlideMaxSpeedPixelsPerSecond > 480 ||
            player.WallSlideMaxSpeedPixelsPerSecond < player.WallSlideStartSpeedPixelsPerSecond ||
            player.WallSlideRampTicks < 1 || player.LedgeJumpGraceTicks is < 0 or int.MaxValue ||
            player.RunSpeedPixelsPerSecond is < 1 or > 480 || player.RunJumpBoost is < 0 or > 2048 ||
            player.LedgeJumpInwardSpeedPixelsPerSecond is < 1 or > 480 ||
            player.LiftMomentumTicks < 0 || player.WallRetentionTicks < 0 ||
            player.MaxLiftBoostXPixelsPerSecond is < 0 or > 480 || player.MaxLiftBoostUpPixelsPerSecond is < 0 or > 480 ||
            player.SuperJumpHorizontalSpeedPixelsPerSecond is < 1 or > 480 ||
            player.SuperJumpVerticalSpeedPixelsPerSecond is < 1 or > 480 ||
            player.SuperWallJumpHorizontalSpeedPixelsPerSecond is < 1 or > 480 ||
            player.SuperWallJumpVerticalSpeedPixelsPerSecond is < 1 or > 480 ||
            player.HyperHorizontalSpeedPercent is < 1 or > 200 || player.HyperVerticalSpeedPercent is < 1 or > 200 ||
            player.DodgeLandingSlideBoostPercent is < 1 or > 200 || player.StompBounceSpeed is < 1 or > 2048 ||
            player.WallContactDistancePixels is < 1 or > 16 || player.LedgeSideProbePixels is < 1 or > 16 ||
            player.WallSlideFloorClearancePixels is < 1 or > 32 || player.LedgeFloorClearancePixels is < 1 or > 32 ||
            player.LedgeSearchHeightPixels is < 0 or > 32 ||
            player.DodgeCornerCorrectionPixels is < 0 or > 16 || player.CeilingCornerCorrectionPixels is < 0 or > 16 ||
            player.UpwardDodgeCeilingCornerCorrectionPixels is < 0 or > 16 ||
            player.ArrowInventoryCapacity is < 1 or > 12 || player.StartingArrows < 0 ||
            player.StartingArrows > player.ArrowInventoryCapacity ||
            player.ShieldProtectionTicks is < 0 or > 60 ||
            player.ShieldRecoilPercent is < 0 or > 100 || player.ShieldRecoilLiftSpeed is < 0 or > 240 ||
            player.CatchStopTicks is < 1 or > 30 ||
            player.JumpBufferTicks is < 1 or > 60 || player.CoyoteTicks is < 1 or > 60 ||
            player.DodgeBufferTicks is < 0 or > 60 || player.JumpStepUpPixels is < 0 or > 16 ||
            player.HyperCarryCapPixelsPerSecond is < 0 or > 480 ||
            player.DodgeCoyoteTicks < player.CoyoteTicks || player.DodgeCoyoteTicks > 60 ||
            player.DodgeTicks is < 2 or > 60 || player.DodgeHoldTicks is < 0 or > 30 ||
            player.DodgeCooldownTicks is < 1 or > 120 || player.HitGraceTicks is < 1 or > 12 ||
            player.JumpHoldTicks is < 1 or > 60 || player.WingJumpHoldTicks is < 1 or > 60 ||
            player.GroundRunAcceleration is < 1 or > 256 || player.AirRunAcceleration is < 1 or > 256 ||
            player.GroundRunBraking is < 1 or > 256 || player.AirRunBraking is < 1 or > 256 ||
            player.JumpGravity is < 1 or > 256 || player.HeldJumpGravity < 0 ||
            player.HeldJumpGravity > player.JumpGravity || player.FallSpeed is < 1 or > 2048 ||
            player.FastFallSpeed < player.FallSpeed || player.FastFallSpeed > 2048 ||
            player.DodgeSpeedRetentionPercent is < 70 or > 100 ||
            player.JumpSpeed is < 1 or > 2048 ||
            player.WingJumpSpeed is < 1 or > 2048 || player.WallJumpSpeed is < 1 or > 2048 ||
            player.DodgeSpeed is < 1 or > 2048 || player.SlideSpeed is < 1 or > 2048 ||
            player.BoostTicks is < 1 or > 120 || player.GroundBoostDrag is < 1 or > 256 ||
            player.AirBoostDrag is < 1 or > 256 || player.MiracleBoostPercent is < 0 or > 100 ||
            player.WallForceTicks is < 1 or > 60 || player.TapBoostPercent is < 100 or > 150 ||
            player.SlideTapBoostPercent < player.TapBoostPercent || player.SlideTapBoostPercent > 160)
            throw new InvalidDataException("Missing or out-of-range value in player.json.");
        if (arrows.ArrowPickupPaddingPixels is < 0 or > 8 || arrows.ArrowDamageInsetPixels is < 0 or > 4 ||
            2 * arrows.ArrowDamageInsetPixels >= Math.Min(player.ActorWidthPixels, player.ActorCrouchHeightPixels) ||
            arrows.ArrowLaunchSpeed is < 60 or > 420 || arrows.ArrowLethalSpeed < 15 ||
            arrows.ArrowLethalSpeed >= arrows.ArrowLaunchSpeed ||
            arrows.ArrowLengthPixels is < 1 or > 24 || arrows.ArrowThicknessPixels is < 1 or > 12 ||
            arrows.ArrowBurstTicks is < 1 or > 60 || arrows.ArrowGravity is < 60 or > 900 ||
            arrows.ArrowTerminalSpeed is < 60 or > 420 || arrows.ShooterGraceTicks is < 1 or > 60 ||
            arrows.ArrowSeekingRange is < 1 or > 120 || arrows.DeflectedFallDistance is < 1 or > 120 ||
            arrows.ArrowLaunchAssistRange is < 0 or > 60 || arrows.ArrowLaunchAssistTurn is < 0 or > 256 ||
            arrows.ArrowSeekTurn is < 0 or > 64 || arrows.ArrowTinkRadiusPixels is < 1 or > 8 ||
            arrows.ArrowTinkBounceSpeed is < 15 or > 240 || arrows.ArrowShieldBounceSpeed is < 15 or > 240 ||
            arrows.ArrowShieldHopSpeed is < 1 or > 240 || arrows.ArrowTinkHopSpeed is < 1 or > 240 ||
            arrows.ArrowTerrainSkimPercent is < 0 or > 50 ||
            arrows.ArrowBounceHorizontalDragPercent is < 0 or > 100 ||
            arrows.ArrowDeflectionGraceTicks is < 1 or > 60 ||
            arrows.ArrowDeflectionLethalFallSpeed < 1 || arrows.ArrowDeflectionLethalFallSpeed > arrows.ArrowTerminalSpeed)
            throw new InvalidDataException("Missing or out-of-range value in arrows.json. Check the arrow zones against player.json.");

        return new GameplayTuning { Player = player, Arrows = arrows, Enemies = LoadEnemies(), Tiles = LoadTiles() };
    }

    private static TileTuning LoadTiles()
    {
        var tiles = ConfigFile.Read<TileTuning>("tiles.json");
        if (tiles.PadJumpSpeed is < 1 or > 2048 || tiles.Crusher is not { } crusher ||
            crusher.WarningTicks is < 0 or > 600 || crusher.HoldTicks is < 1 or > 600 ||
            crusher.ResetTicks is < 1 or > 600 || crusher.SlamSpeedPixelsPerSecond is < 1 or > 720 ||
            crusher.ReturnSpeedPixelsPerSecond is < 1 or > 720)
            throw new InvalidDataException("Missing or out-of-range value in tiles.json.");
        return tiles;
    }

    private sealed class EnemySettings
    {
        public ArcherTuning Archer { get; init; } = new();
        public FlyerTuning Flyer { get; init; } = new();
        public BellEyeTuning BellEye { get; init; }
        public BellEyeTuning Flying5 { get; init; }
    }

    private static EnemyTuning LoadEnemies()
    {
        var settings = ConfigFile.Read<EnemySettings>("enemies.json");
        var enemies = new EnemyTuning
        {
            Archer = settings.Archer,
            Flyer = settings.Flyer,
            BellEye = settings.BellEye ?? settings.Flying5 ?? new BellEyeTuning()
        };
        static bool ValidPatrol(FlightTuning patrol) => patrol != null &&
            patrol.MovementSpeedPixelsPerSecond is >= 0 and <= 240 &&
            patrol.HorizontalPatrolPeriodTicks is >= 1 and <= 3600 &&
            patrol.VerticalPatrolPeriodTicks is >= 1 and <= 3600 &&
            patrol.DefeatTicks is >= 0 and <= 60 &&
            patrol.DefeatTravelPixels is >= 0 and <= 32 && patrol.DefeatFallPixels is >= 0 and <= 32;

        if (enemies.Archer is not { } archer || enemies.Flyer is not { } flyer ||
            archer.MovementSpeedPixelsPerSecond is < 0 or > 240 ||
            archer.ReactionTicks is < 1 or > 600 || archer.ShotIntervalTicks is < 1 or > 3600 ||
            archer.DefeatTicks is < 0 or > 60 || archer.DefeatTravelPixels is < 0 or > 32 ||
            !ValidPatrol(flyer) || enemies.BellEye is not { } boss || !ValidPatrol(boss) ||
            boss.Health is < 1 or > 9 || boss.StaggerTicks is < 0 or > 60 ||
            boss.ShootingRangePixels is < 1 or > 200 || boss.BulletSpeedPixelsPerSecond is < 1 or > 480 ||
            boss.CooldownTicks is < CoopWorld.BellEyeShootTicks - CoopWorld.BellEyeLastPulse or > 3600 ||
            flyer.BulletSpeedPixelsPerSecond is < 1 or > 480 ||
            flyer.InitialShotDelayTicks is < 1 or > 3600 || flyer.ReactionTicks is < 1 or > 600 ||
            flyer.ShootingFrameTicks is < 1 or > 60 ||
            flyer.ShotIntervalTicks is < 1 or > 3600 || flyer.ShotIntervalVariationTicks is < 0 or > 3600 ||
            flyer.ShotIntervalTicks - flyer.ShotIntervalVariationTicks <= CoopWorld.FlyerAttackPhases * flyer.ShootingFrameTicks ||
            flyer.ShotIntervalTicks + flyer.ShotIntervalVariationTicks > 3600 || flyer.ShootingRangePixels is < 1 or > 200)
            throw new InvalidDataException("Out-of-range enemy settings in enemies.json.");
        return enemies;
    }
}
