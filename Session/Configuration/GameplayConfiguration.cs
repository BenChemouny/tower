using System;
using System.IO;
using Tower.Simulation;

namespace Tower.Session.Configuration;

internal static class GameplayConfiguration
{
    public static GameplayTuning Current { get; } = Load();
    public static string Fingerprint => ReplayProfiles.Fingerprint;
    internal static GameplayTuning LegacyReplayTuning => ReplayProfiles.LegacyReplayTuning;
    internal static string LegacyReplayFingerprint => ReplayProfiles.LegacyReplayFingerprint;
    internal static GameplayTuning ReplayTuning(string fingerprint) => ReplayProfiles.Resolve(fingerprint);
    internal static ReadOnlySpan<byte> FingerprintBytes => ReplayProfiles.FingerprintBytes;

    internal static PlayerTuning ReadPlayer(string file = "player.json")
    {
        var player = ConfigFile.Read(file, ConfigJson.Default.PlayerTuning, new PlayerTuning());
        ValidatePlayer(player);
        return player;
    }

    private static GameplayTuning Load()
    {
        var player = ReadPlayer();
        var arrows = ConfigFile.Read("arrows.json", ConfigJson.Default.ArrowTuning, new ArrowTuning());

        var peltast = ConfigFile.Read("peltast.json", ConfigJson.Default.PeltastTuning, new PeltastTuning());
        ValidateCapacity(peltast.InventoryCapacity, "peltast.json");
        if (peltast.Throw == null || peltast.GuardRadiusPixels is < 6 or > 40 || peltast.GuardMinDotPercent is < 0 or > 95)
            throw new InvalidDataException("Out-of-range guard settings in peltast.json.");
        ValidateProjectile(arrows, player, "arrows.json");
        if (peltast.PerfectBlock is not { WindowTicks: >= 0 and <= 60, FailedCooldownTicks: >= 0 and <= 600,
            ReflectionSpeedPercent: >= 25 and <= 200 })
            throw new InvalidDataException("Invalid PerfectBlock settings in peltast.json. Use 0–60 window ticks, 0–600 cooldown ticks and 25–200 percent speed.");
        ValidateProjectile(peltast.Throw, player, "peltast.json");
        var chakram = ConfigFile.Read("chakram.json", ConfigJson.Default.ChakramTuning, new ChakramTuning());
        ValidateCapacity(chakram.InventoryCapacity, "chakram.json");
        if (chakram.FlightSpeedPixelsPerSecond is < 1 or > 2400 || chakram.CollisionRadiusPixels is < 1 or > 64 ||
            chakram.Ricochets is < 1 or > 1024 || chakram.SpinAngleDegrees is < -180 or > 180)
            throw new InvalidDataException("Out-of-range flight speed (1–2400), radius (1–64), ricochets (1–1024), or spin angle (−180–180) in chakram.json.");
        var corpses = ConfigFile.Read("corpses.json", ConfigJson.Default.CorpseRules, new CorpseRules());
        if (corpses.Fade is not { DelayTicks: >= 0 and <= 36000, DurationTicks: >= 1 and <= 36000 })
            throw new InvalidDataException("Invalid corpse fade timing in corpses.json.");
        return new GameplayTuning { Boss = BossConfiguration.Read(), CorpseRules = corpses, Player = player, Arrows = arrows, Peltast = peltast, Chakram = chakram, Enemies = LoadEnemies(), Tiles = LoadTiles() };
    }

    internal static void ValidateCapacity(int capacity, string file)
    {
        if (capacity is < 1 or > CoopWorld.MaxWeaponCapacity)
            throw new InvalidDataException($"InventoryCapacity in {file} must be 1–{CoopWorld.MaxWeaponCapacity}.");
    }

    internal static void ValidatePlayer(PlayerTuning player)
    {
        var respawn = player.Respawn ?? throw new InvalidDataException("Expected a Respawn object in player.json.");
        if (respawn.DelayTicks is < 1 or > 36000 || respawn.ReviveHoldTicks is < 1 or > 36000)
            throw new InvalidDataException("Respawn.DelayTicks and ReviveHoldTicks in player.json must be 1–36000 ticks.");
        if (respawn.ProtectionTicks is < 0 or > 36000 || respawn.RevivedProtectionTicks is < 0 or > 36000 ||
            respawn.ReviverProtectionTicks is < 0 or > 36000)
            throw new InvalidDataException("Respawn protection times in player.json must be 0–36000 ticks.");
        if (respawn.ReviveStartDistancePixels < 1 || respawn.ReviveHoldDistancePixels > CoopWorld.Width ||
            respawn.ReviveHoldDistancePixels < respawn.ReviveStartDistancePixels)
            throw new InvalidDataException($"Revive distances in player.json must be 1–{CoopWorld.Width} pixels. ReviveHoldDistancePixels must be at least ReviveStartDistancePixels.");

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
    }

    internal static void ValidateAssist(TargetingTuning targeting, int launchRange, int launchTurn,
        int seekRange, int seekTurn, string file)
    {
        if (targeting is not { LaunchConeDegrees: >= 0 and <= 90, SeekConeDegrees: >= 0 and <= 90 } ||
            launchRange is < 0 or > 60 || launchTurn is < 0 or > 2200 ||
            seekRange is < 0 or > 120 || seekTurn is < 0 or > 64)
            throw new InvalidDataException($"Invalid shot assist in {file}. Use 0–90° cones, launch range 0–60, " +
                "launch turn 0–2200, seeking range 0–120 and seeking turn 0–64.");
    }

    private static void ValidateProjectile(ArrowTuning arrows, PlayerTuning player, string file)
    {
        ValidateAssist(arrows.Targeting, arrows.ArrowLaunchAssistRange, arrows.ArrowLaunchAssistTurn,
            arrows.ArrowSeekingRange, arrows.ArrowSeekTurn, file);
        if (arrows.ArrowPickupPaddingPixels is < 0 or > 8 || arrows.ArrowDamageInsetPixels is < 0 or > 4 ||
            2 * arrows.ArrowDamageInsetPixels >= Math.Min(player.ActorWidthPixels, player.ActorCrouchHeightPixels) ||
            arrows.ArrowLaunchSpeed is < 60 or > 420 || arrows.ArrowLethalSpeed < 15 ||
            arrows.ArrowLethalSpeed >= arrows.ArrowLaunchSpeed ||
            arrows.ArrowLengthPixels is < 1 or > 24 || arrows.ArrowThicknessPixels is < 1 or > 12 ||
            arrows.ArrowBurstTicks is < 1 or > 60 || arrows.ArrowGravity is < 60 or > 900 ||
            arrows.ArrowTerminalSpeed is < 60 or > 420 || arrows.ShooterGraceTicks is < 1 or > 60 ||
            arrows.DeflectedFallDistance is < 1 or > 120 ||
            arrows.ArrowTinkRadiusPixels is < 1 or > 8 ||
            arrows.ArrowTinkBounceSpeed is < 15 or > 240 || arrows.ArrowShieldBounceSpeed is < 15 or > 240 ||
            arrows.ArrowShieldHopSpeed is < 1 or > 240 || arrows.ArrowTinkHopSpeed is < 1 or > 240 ||
            arrows.ArrowTerrainSkimPercent is < 0 or > 50 ||
            arrows.ArrowBounceHorizontalDragPercent is < 0 or > 100 ||
            arrows.ArrowDeflectionGraceTicks is < 1 or > 60 ||
            arrows.ArrowDeflectionLethalFallSpeed < 1 || arrows.ArrowDeflectionLethalFallSpeed > arrows.ArrowTerminalSpeed)
            throw new InvalidDataException($"Missing or out-of-range projectile setting in {file}.");
    }

    private static TileTuning LoadTiles()
    {
        var tiles = ConfigFile.Read("tiles.json", ConfigJson.Default.TileTuning, new TileTuning());
        if (tiles.PadJumpSpeed is < 1 or > 2048 || tiles.Crusher is not { } crusher ||
            crusher.WarningTicks is < 0 or > 600 || crusher.HoldTicks is < 1 or > 600 ||
            crusher.ResetTicks is < 1 or > 600 || crusher.SlamSpeedPixelsPerSecond is < 1 or > 720 ||
            crusher.ReturnSpeedPixelsPerSecond is < 1 or > 720)
            throw new InvalidDataException("Missing or out-of-range value in tiles.json.");
        return tiles;
    }

    internal sealed class EnemySettings
    {
        public ArcherTuning Archer { get; init; } = new();
        public FlyingEyeTuning FlyingEye { get; init; }
        public FlyingEyeTuning Flyer { get; init; }
        public BellEyeTuning BellEye { get; init; }
        public BellEyeTuning Flying5 { get; init; }
    }

    private static EnemyTuning LoadEnemies()
    {
        // Fill nested defaults only for supplied sections so an absent new name cannot mask its legacy alias.
        var settings = ConfigFile.Read("enemies.json", ConfigJson.Default.EnemySettings,
            new EnemySettings { FlyingEye = new(), Flyer = new(), BellEye = new(), Flying5 = new() },
            [nameof(EnemySettings.FlyingEye), nameof(EnemySettings.Flyer), nameof(EnemySettings.BellEye), nameof(EnemySettings.Flying5)]);
        var enemies = new EnemyTuning
        {
            Archer = settings.Archer,
            FlyingEye = settings.FlyingEye ?? settings.Flyer ?? new FlyingEyeTuning(),
            BellEye = settings.BellEye ?? settings.Flying5 ?? new BellEyeTuning()
        };
        static bool ValidPatrol(FlightTuning patrol) => patrol != null &&
            patrol.MovementSpeedPixelsPerSecond is >= 0 and <= 240 &&
            patrol.HorizontalPatrolPeriodTicks is >= 1 and <= 3600 &&
            patrol.VerticalPatrolPeriodTicks is >= 1 and <= 3600 &&
            patrol.DefeatTicks is >= 0 and <= 60 &&
            patrol.DefeatTravelPixels is >= 0 and <= 32 && patrol.DefeatFallPixels is >= 0 and <= 32;

        if (enemies.Archer is not { } archer || enemies.FlyingEye is not { } flyer ||
            archer.MovementSpeedPixelsPerSecond is < 0 or > 240 ||
            archer.ReactionTicks is < 1 or > 600 || archer.ShotIntervalTicks is < 1 or > 3600 ||
            archer.DefeatTicks is < 0 or > 60 || archer.DefeatTravelPixels is < 0 or > 32 ||
            !ValidPatrol(flyer) || enemies.BellEye is not { } boss || !ValidPatrol(boss) ||
            boss.Health is < 1 or > 9 || boss.StaggerTicks is < 0 or > 60 ||
            boss.EyeClosingTicks is < 1 or > 600 || boss.EyeClosedTicks is < 0 or > 600 ||
            boss.EyeOpeningTicks is < 1 or > 600 ||
            boss.ShootingRangePixels is < 1 or > 200 || boss.BulletSpeedPixelsPerSecond is < 1 or > 480 ||
            boss.CooldownTicks is < CoopWorld.BellEyeShootTicks - CoopWorld.BellEyeLastPulse or > 3600 ||
            flyer.BulletSpeedPixelsPerSecond is < 1 or > 480 ||
            flyer.InitialShotDelayTicks is < 1 or > 3600 || flyer.ReactionTicks is < 1 or > 600 ||
            flyer.ShootingFrameTicks is < 1 or > 60 ||
            flyer.ShotIntervalTicks is < 1 or > 3600 || flyer.ShotIntervalVariationTicks is < 0 or > 3600 ||
            flyer.ShotIntervalTicks - flyer.ShotIntervalVariationTicks <= CoopWorld.FlyerAttackPhases * flyer.ShootingFrameTicks ||
            flyer.ShotIntervalTicks + flyer.ShotIntervalVariationTicks > 3600 || flyer.ShootingRangePixels is < 1 or > 200)
            throw new InvalidDataException("Out-of-range enemy settings in enemies.json.");
        var assist = archer.ShotAssist ?? throw new InvalidDataException("Missing Archer.ShotAssist in enemies.json.");
        ValidateAssist(assist, assist.ArrowLaunchAssistRange, assist.ArrowLaunchAssistTurn,
            assist.ArrowSeekingRange, assist.ArrowSeekTurn, "enemies.json");
        return enemies;
    }
}
