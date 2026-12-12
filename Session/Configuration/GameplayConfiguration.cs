using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

using Tower.Simulation;

namespace Tower.Session.Configuration;

internal static class GameplayConfiguration
{
    public static GameplayTuning Current { get; } = Load();
    // Preserve the recorded trajectories from each previous movement tuning pass.
    private static readonly GameplayTuning arrow13x4ReplayTuning = Current with
    {
        Arrows = Current.Arrows with { ArrowLengthPixels = 13, ArrowThicknessPixels = 4 }
    };
    private static readonly GameplayTuning arrow14x6ReplayTuning = Current with
    {
        Arrows = Current.Arrows with { ArrowLengthPixels = 14, ArrowThicknessPixels = 6 }
    };
    private static readonly GameplayTuning preArrowTuning = arrow14x6ReplayTuning with
    {
        ExpandedArrowContact = false,
        Arrows = arrow14x6ReplayTuning.Arrows with
        {
            ArrowLaunchAssistRange = 28, ArrowLaunchAssistTurn = 128, ArrowSeekTurn = 32,
            ArrowSeekingRange = 72, ArrowBurstTicks = 15
        }
    };
    private static readonly GameplayTuning preSpawnShieldChange = preArrowTuning with { LegacySpawnShield = true };
    private static readonly GameplayTuning preSecondMovementTuning = preSpawnShieldChange with
    {
        Player = Current.Player with
        {
            AirBoostDrag = 5,
            HyperVerticalSpeedPercent = 80
        }
    };
    private static readonly GameplayTuning preMovementTuning = preSecondMovementTuning with
    {
        Player = preSecondMovementTuning.Player with
        {
            HyperCarryCapPixelsPerSecond = 420,
            DodgeSpeedRetentionPercent = 95,
            GroundBoostDrag = 60,
            SuperJumpHorizontalSpeedPixelsPerSecond = 260,
            SuperJumpVerticalSpeedPixelsPerSecond = 105,
            HyperVerticalSpeedPercent = 50
        }
    };
    private static readonly GameplayTuning preDodgeJumpPriorityTuning = preMovementTuning with { DodgeJumpPriority = false };
    private static readonly GameplayTuning preWallJumpTapBoostTuning = preDodgeJumpPriorityTuning with { WallJumpTapBoost = false };
    private static readonly GameplayTuning preSlideJumpTuning = preWallJumpTapBoostTuning with { SlideJumpPriority = false };
    private static readonly GameplayTuning preBellEyeArmorTuning = preSlideJumpTuning with { BellEyeArmorCycle = false };
    private static readonly GameplayTuning preWallJumpFixTuning = preBellEyeArmorTuning with { WallJumpCancelsDash = false };
    private static readonly GameplayTuning preDashShotTuning = preWallJumpFixTuning with { DashCancelShots = false };
    internal static GameplayTuning LegacyReplayTuning { get; } = preDashShotTuning with { LegacyCorpses = true, LegacyProjectileInteractions = true, BellEyeAim = BellEyeAimMode.LockOnAcquisition };
    private static readonly GameplayTuning pulseReplayTuning = preDashShotTuning with { BellEyeAim = BellEyeAimMode.TrackOnPulse };
    private static readonly GameplayTuning shortestRouteReplayTuning = preDashShotTuning with { BellEyeAim = BellEyeAimMode.ShortestRoute };
    internal sealed record GameplayFingerprint(int StateVersion, int Width, int Height,
        [property: JsonPropertyOrder(1)] GameplayTuning Tuning)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? BellEyeTracksEachPulse { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? BellEyeTracksLastInRangePosition { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? BellEyeTracksContinuousRoute { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? DashCancelShots { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? WallJumpCancelsDash { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? SlideJumpPriority { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? WallJumpTapBoost { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? DodgeJumpPriority { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? UnshieldedPlayerSpawns { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? ExpandedArrowContact { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public PeltastTuning Peltast { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? SharedAimMovement { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? PreserveSpearOnRespawn { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public CorpseRules CorpseRules { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? PeltastOnlySpearDash { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? PiercingSpears { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ChakramTuning Chakram { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? ChakramQuarters { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? SpearPriority { get; init; }
    }

    private static readonly JsonTypeInfo<GameplayFingerprint> preBellEyeArmorJson = CreateFingerprintJson(beforeArmor: true);
    private static readonly JsonTypeInfo<GameplayFingerprint> fingerprintJson = CreateFingerprintJson(beforeArmor: false);
    private static readonly GameplayFingerprint fingerprintFields =
        new(42, CoopWorld.Width, CoopWorld.Height, preMovementTuning);
    private static readonly GameplayFingerprint continuousRouteFields = fingerprintFields with
    {
        BellEyeTracksContinuousRoute = true
    };
    private static readonly GameplayFingerprint armorFields = continuousRouteFields with
    {
        DashCancelShots = Current.DashCancelShots, WallJumpCancelsDash = Current.WallJumpCancelsDash
    };
    private static readonly GameplayFingerprint slideJumpFields = armorFields with
    {
        SlideJumpPriority = Current.SlideJumpPriority
    };
    internal static string LegacyReplayFingerprint { get; } = HashFingerprint(fingerprintFields, preBellEyeArmorJson);
    private static readonly string pulseReplayFingerprint =
        HashFingerprint(fingerprintFields with { BellEyeTracksEachPulse = true }, preBellEyeArmorJson);
    private static readonly string shortestRouteReplayFingerprint =
        HashFingerprint(fingerprintFields with { BellEyeTracksLastInRangePosition = true }, preBellEyeArmorJson);
    private static readonly string preDashShotFingerprint = HashFingerprint(continuousRouteFields, preBellEyeArmorJson);
    private static readonly string preWallJumpFixFingerprint =
        HashFingerprint(continuousRouteFields with { DashCancelShots = Current.DashCancelShots }, preBellEyeArmorJson);
    private static readonly string preBellEyeArmorFingerprint = HashFingerprint(armorFields, preBellEyeArmorJson);
    private static readonly string preSlideJumpFingerprint = HashFingerprint(armorFields, fingerprintJson);
    private static readonly string preWallJumpTapBoostFingerprint = HashFingerprint(slideJumpFields, fingerprintJson);
    private static readonly GameplayFingerprint wallJumpFields = slideJumpFields with { WallJumpTapBoost = Current.WallJumpTapBoost };
    private static readonly string preDodgeJumpPriorityFingerprint = HashFingerprint(wallJumpFields, fingerprintJson);
    private static readonly GameplayFingerprint dodgeJumpFields = wallJumpFields with { DodgeJumpPriority = Current.DodgeJumpPriority };
    private static readonly string preMovementFingerprint = HashFingerprint(dodgeJumpFields, fingerprintJson);
    private static readonly string preSecondMovementFingerprint =
        HashFingerprint(dodgeJumpFields with { Tuning = preSecondMovementTuning }, fingerprintJson);
    private static readonly string preSpawnShieldFingerprint =
        HashFingerprint(dodgeJumpFields with { Tuning = preSpawnShieldChange }, fingerprintJson);
    private static readonly string preArrowFingerprint =
        HashFingerprint(dodgeJumpFields with { Tuning = preArrowTuning, UnshieldedPlayerSpawns = true }, fingerprintJson);
    private static readonly GameplayFingerprint expandedArrowFields = dodgeJumpFields with
    {
        Tuning = Current, UnshieldedPlayerSpawns = true, ExpandedArrowContact = true
    };
    private static readonly string arrow13x4Fingerprint =
        HashFingerprint(expandedArrowFields with { Tuning = arrow13x4ReplayTuning }, fingerprintJson);
    private static readonly string arrow14x6Fingerprint =
        HashFingerprint(expandedArrowFields with { Tuning = arrow14x6ReplayTuning }, fingerprintJson);
    private static readonly string bowFingerprint = HashFingerprint(expandedArrowFields, fingerprintJson);
    private static readonly GameplayFingerprint peltastFields = expandedArrowFields with { Peltast = Current.Peltast with { PerfectBlock = null } };
    private static readonly GameplayFingerprint sharedAimFields = peltastFields with { SharedAimMovement = true };
    private static readonly GameplayTuning spear21Replay = Current with
    {
        LegacyDashBlocksSpears = true,
        LegacySpearRefill = true,
        Peltast = Current.Peltast with { PerfectBlock = null, Throw = Current.Peltast.Throw with { ArrowLengthPixels = 21 } }
    };
    private static readonly string plantedGuardFingerprint = HashFingerprint(peltastFields, fingerprintJson);
    private static readonly string sharedAimFingerprint = HashFingerprint(sharedAimFields, fingerprintJson);
    private static readonly string planted21Fingerprint = HashFingerprint(peltastFields with { Peltast = spear21Replay.Peltast }, fingerprintJson);
    private static readonly string sharedAim21Fingerprint = HashFingerprint(sharedAimFields with { Peltast = spear21Replay.Peltast }, fingerprintJson);
    private static readonly GameplayTuning spear24Replay = Current with
    {
        LegacyDashBlocksSpears = true,
        Peltast = Current.Peltast with { PerfectBlock = null, Throw = Current.Peltast.Throw with { ArrowLengthPixels = 24 } }
    };
    private static readonly GameplayFingerprint singleSpearFields = sharedAimFields with { PreserveSpearOnRespawn = true };
    private static readonly string spear24Fingerprint = HashFingerprint(singleSpearFields with { Peltast = spear24Replay.Peltast }, fingerprintJson);
    private static readonly string legacySpearDashFingerprint = HashFingerprint(singleSpearFields, fingerprintJson);
    private static readonly GameplayFingerprint spearFields = singleSpearFields with { PeltastOnlySpearDash = true };
    private static readonly string spearFingerprint = HashFingerprint(spearFields, fingerprintJson);
    private static readonly GameplayTuning pinnedCorpseReplay = Current with
    { CorpseRules = Current.CorpseRules with { Fade = null } };
    private static readonly string pinnedCorpseFingerprint = HashFingerprint(spearFields with
    { StateVersion = 43, CorpseRules = pinnedCorpseReplay.CorpseRules }, fingerprintJson);
    private static readonly GameplayTuning longHoldReplay = Current with
    { CorpseRules = Current.CorpseRules with { Fade = new() { DelayTicks = 60, DurationTicks = 30 } } };
    private static readonly string longHoldFingerprint = HashFingerprint(spearFields with
    { StateVersion = 43, CorpseRules = longHoldReplay.CorpseRules }, fingerprintJson);
    private static readonly GameplayFingerprint corpseFields = spearFields with
    { StateVersion = 43, CorpseRules = Current.CorpseRules };
    private static readonly string prePiercingFingerprint = HashFingerprint(corpseFields, fingerprintJson);
    private static readonly string piercingFingerprint = HashFingerprint(corpseFields with { PiercingSpears = true }, fingerprintJson);
    private static readonly GameplayFingerprint haloFields = corpseFields with { PiercingSpears = true, StateVersion = 44 };
    private static readonly string HaloBowFingerprint = HashFingerprint(haloFields, fingerprintJson);
    private static readonly GameplayFingerprint chakramFields = haloFields with { Chakram = Current.Chakram };
    private static readonly string singleColorFingerprint = HashFingerprint(chakramFields, fingerprintJson);
    private static readonly GameplayFingerprint quarterFields = chakramFields with { ChakramQuarters = true };
    private static readonly string quarterFingerprint = HashFingerprint(quarterFields, fingerprintJson);
    private static readonly GameplayFingerprint spearPriorityFields = quarterFields with { SpearPriority = true };
    private static readonly string spearPriorityFingerprint = HashFingerprint(spearPriorityFields, fingerprintJson);
    private static readonly GameplayFingerprint perfectBlockFields = spearPriorityFields with
        { StateVersion = 45, Peltast = Current.Peltast };
    private static readonly string perfectBlockFingerprint = HashFingerprint(perfectBlockFields, fingerprintJson);
    private static readonly string ownerColorFingerprint = HashFingerprint(perfectBlockFields with { ChakramQuarters = null }, fingerprintJson);
    private static readonly string supportFingerprint = HashFingerprint(perfectBlockFields with
        { StateVersion = 46, ChakramQuarters = null }, fingerprintJson);
    public static string Fingerprint { get; } = HashFingerprint(perfectBlockFields with
        { StateVersion = CoopWorld.StateVersion, ChakramQuarters = null }, fingerprintJson);
    private static readonly byte[] fingerprintBytes = Convert.FromHexString(Fingerprint);
    internal static ReadOnlySpan<byte> FingerprintBytes => fingerprintBytes;

    internal static GameplayTuning ReplayTuning(string fingerprint) => fingerprint == Fingerprint ? Current :
        (fingerprint == supportFingerprint ? Current : PreviousSupportTuning(fingerprint) with { LegacyFreeChakrams = true })
            with { LegacyProjectileInteractions = true };

    private static GameplayTuning PreviousSupportTuning(string fingerprint) => fingerprint == ownerColorFingerprint ? Current :
        fingerprint == perfectBlockFingerprint ? Current with { LegacyChakramQuarters = true } :
        (fingerprint == spearPriorityFingerprint ? Current with { LegacyChakramQuarters = true } :
            PreviousProjectileTuning(fingerprint) with { LegacySpearPassThrough = true }) with { LegacyReflections = true };

    private static GameplayTuning PreviousProjectileTuning(string fingerprint) => fingerprint == quarterFingerprint ? Current with { LegacyChakramQuarters = true } :
        fingerprint == singleColorFingerprint ? Current with { LegacySingleColorChakram = true } :
        fingerprint == HaloBowFingerprint ? Current with { LegacySingleColorChakram = true, LegacyHaloBow = true, Chakram = new() } :
        fingerprint == piercingFingerprint ? Current with { LegacyHalo = true } :
        (fingerprint == prePiercingFingerprint ? Current :
        fingerprint == longHoldFingerprint ? longHoldReplay :
        fingerprint == pinnedCorpseFingerprint ? pinnedCorpseReplay :
        PreviousTuning(fingerprint) with { LegacyCorpses = true }) with { LegacySpearContacts = true, LegacyHalo = true };

    private static GameplayTuning PreviousTuning(string fingerprint) => fingerprint switch
    {
        var value when value == spearFingerprint || value == bowFingerprint => Current,
        var value when value == legacySpearDashFingerprint => Current with { LegacyDashBlocksSpears = true },
        var value when value == spear24Fingerprint => spear24Replay,
        var value when value == planted21Fingerprint => spear21Replay with { LegacyPlantedGuard = true },
        var value when value == sharedAim21Fingerprint => spear21Replay,
        var value when value == plantedGuardFingerprint => Current with { LegacyPlantedGuard = true, LegacySpearRefill = true, LegacyDashBlocksSpears = true },
        var value when value == sharedAimFingerprint => Current with { LegacySpearRefill = true, LegacyDashBlocksSpears = true },
        var value when value == arrow13x4Fingerprint => arrow13x4ReplayTuning,
        var value when value == arrow14x6Fingerprint => arrow14x6ReplayTuning,
        var value when value == preArrowFingerprint => preArrowTuning,
        var value when value == preSpawnShieldFingerprint => preSpawnShieldChange,
        var value when value == preSecondMovementFingerprint => preSecondMovementTuning,
        var value when value == preMovementFingerprint => preMovementTuning,
        var value when value == preDodgeJumpPriorityFingerprint => preDodgeJumpPriorityTuning,
        var value when value == preWallJumpTapBoostFingerprint => preWallJumpTapBoostTuning,
        var value when value == preSlideJumpFingerprint => preSlideJumpTuning,
        var value when value == preBellEyeArmorFingerprint => preBellEyeArmorTuning,
        var value when value == preWallJumpFixFingerprint => preWallJumpFixTuning,
        var value when value == preDashShotFingerprint => preDashShotTuning,
        var value when value == shortestRouteReplayFingerprint => shortestRouteReplayTuning,
        var value when value == pulseReplayFingerprint => pulseReplayTuning,
        var value when value == LegacyReplayFingerprint => LegacyReplayTuning,
        _ => throw new InvalidDataException("This replay requires the matching simulation build and settings.")
    };

    private static JsonTypeInfo<GameplayFingerprint> CreateFingerprintJson(bool beforeArmor)
    {
        // Fingerprints retain the original enemy key. Pre-armor replays also omit the eye recovery fields.
        var options = new JsonSerializerOptions
        {
            // Older fingerprints omit fields introduced later, including Fade and PerfectBlock.
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            TypeInfoResolver = ConfigJson.Default.WithAddedModifier(type =>
            {
                if (type.Type == typeof(EnemyTuning))
                    type.Properties.Single(p => p.Name == nameof(EnemyTuning.FlyingEye)).Name = "Flyer";
                if (!beforeArmor || type.Type != typeof(BellEyeTuning))
                    return;
                foreach (var property in type.Properties)
                    if (property.Name is nameof(BellEyeTuning.EyeClosingTicks) or
                        nameof(BellEyeTuning.EyeClosedTicks) or nameof(BellEyeTuning.EyeOpeningTicks))
                        property.ShouldSerialize = static (_, _) => false;
            })
        };
        options.MakeReadOnly();
        return (JsonTypeInfo<GameplayFingerprint>)options.GetTypeInfo(typeof(GameplayFingerprint));
    }

    private static string HashFingerprint(GameplayFingerprint fingerprint, JsonTypeInfo<GameplayFingerprint> type) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(fingerprint, type)));

    private static GameplayTuning Load()
    {
        var player = ConfigFile.Read("player.json", ConfigJson.Default.PlayerTuning, new PlayerTuning());
        var arrows = ConfigFile.Read("arrows.json", ConfigJson.Default.ArrowTuning, new ArrowTuning());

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
        var peltast = ConfigFile.Read("peltast.json", ConfigJson.Default.PeltastTuning, new PeltastTuning());
        if (peltast.Throw == null || peltast.GuardRadiusPixels is < 6 or > 40 || peltast.GuardMinDotPercent is < 0 or > 95)
            throw new InvalidDataException("Out-of-range guard settings in peltast.json.");
        ValidateProjectile(arrows, player, "arrows.json");
        if (peltast.PerfectBlock is not { WindowTicks: >= 0 and <= 60, FailedCooldownTicks: >= 0 and <= 600,
            ReflectionSpeedPercent: >= 25 and <= 200 })
            throw new InvalidDataException("Invalid PerfectBlock settings in peltast.json. Use 0–60 window ticks, 0–600 cooldown ticks and 25–200 percent speed.");
        ValidateProjectile(peltast.Throw, player, "peltast.json");
        var chakram = ConfigFile.Read("chakram.json", ConfigJson.Default.ChakramTuning, new ChakramTuning());
        if (chakram.FlightSpeedPixelsPerSecond is < 1 or > 2400 || chakram.CollisionRadiusPixels is < 1 or > 64 ||
            chakram.Ricochets is < 1 or > 1024 || chakram.SpinAngleDegrees is < -180 or > 180)
            throw new InvalidDataException("Out-of-range flight speed (1–2400), radius (1–64), ricochets (1–1024), or spin angle (−180–180) in chakram.json.");
        var corpses = ConfigFile.Read("corpses.json", ConfigJson.Default.CorpseRules, new CorpseRules());
        if (corpses.Fade is not { DelayTicks: >= 0 and <= 36000, DurationTicks: >= 1 and <= 36000 })
            throw new InvalidDataException("Invalid corpse fade timing in corpses.json.");
        return new GameplayTuning { CorpseRules = corpses, Player = player, Arrows = arrows, Peltast = peltast, Chakram = chakram, Enemies = LoadEnemies(), Tiles = LoadTiles() };
    }

    private static void ValidateProjectile(ArrowTuning arrows, PlayerTuning player, string file)
    {
        if (arrows.ArrowPickupPaddingPixels is < 0 or > 8 || arrows.ArrowDamageInsetPixels is < 0 or > 4 ||
            2 * arrows.ArrowDamageInsetPixels >= Math.Min(player.ActorWidthPixels, player.ActorCrouchHeightPixels) ||
            arrows.ArrowLaunchSpeed is < 60 or > 420 || arrows.ArrowLethalSpeed < 15 ||
            arrows.ArrowLethalSpeed >= arrows.ArrowLaunchSpeed ||
            arrows.ArrowLengthPixels is < 1 or > 24 || arrows.ArrowThicknessPixels is < 1 or > 12 ||
            arrows.ArrowBurstTicks is < 1 or > 60 || arrows.ArrowGravity is < 60 or > 900 ||
            arrows.ArrowTerminalSpeed is < 60 or > 420 || arrows.ShooterGraceTicks is < 1 or > 60 ||
            arrows.ArrowSeekingRange is < 1 or > 120 || arrows.DeflectedFallDistance is < 1 or > 120 ||
            arrows.ArrowLaunchAssistRange is < 0 or > 60 || arrows.ArrowLaunchAssistTurn is < 0 or > 2200 ||
            arrows.ArrowSeekTurn is < 0 or > 64 || arrows.ArrowTinkRadiusPixels is < 1 or > 8 ||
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
        return enemies;
    }
}
