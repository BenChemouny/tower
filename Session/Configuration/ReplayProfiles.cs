using System;
using System.IO;
using System.Text.Json;
using Tower.Simulation;

namespace Tower.Session.Configuration;

// Keep the derived presets and their hashes in declaration order. Each profile
// starts with the current validated settings and restores the older rules.
internal static class ReplayProfiles
{
    private static readonly GameplayTuning v73 = GameplayConfiguration.Current with { LegacyCollectorExchange = true };
    private static readonly GameplayTuning v72 = v73 with { LegacyBowRevival = true };
    private static readonly GameplayTuning v71 = v72 with { LegacyBowRefill = true };
    private static readonly GameplayTuning v70 = v71 with { LegacySealContacts = true };
    private static readonly GameplayTuning v69 = v70 with { LegacyNoChakramDashShots = true };
    private static readonly GameplayTuning v68 = v69 with { LegacyPartialLaunchClearance = true };
    private static readonly GameplayTuning v63 = v68 with { LegacyCrushers = true };
    private static readonly GameplayTuning v62 = v63 with { LegacyBossActors = true };
    private static readonly GameplayTuning v61 = v62 with { LegacyBulletContacts = true };
    private static readonly GameplayTuning v60 = v61 with { LegacyLaunchClearance = true };
    private static readonly GameplayTuning singleInventory = v60 with
    {
        LegacySingleInventory = true,
        Peltast = GameplayConfiguration.Current.Peltast with { InventoryCapacity = 1 },
        Chakram = GameplayConfiguration.Current.Chakram with { InventoryCapacity = 1 }
    };

    // Historical recordings always used the built-in return and rescue timings.
    private static readonly GameplayTuning baseline = singleInventory with
    {
        LegacyChakramSelfHits = true,
        Player = GameplayConfiguration.Current.Player with { Respawn = new() }
    };

    // All earlier profiles derive from the v52 assist values. Null omits the
    // new JSON sections from the historical gameplay fingerprints.
    private static readonly GameplayTuning v52 = baseline with
    {
        LegacyShotAssist = true,
        Arrows = baseline.Arrows with { Targeting = null, ArrowLaunchAssistTurn = 2196, ArrowSeekTurn = 36 },
        Peltast = baseline.Peltast with
        {
            Throw = baseline.Peltast.Throw with { Targeting = null, ArrowSeekTurn = 16, ArrowSeekingRange = 70 }
        },
        Enemies = baseline.Enemies with { Archer = baseline.Enemies.Archer with { ShotAssist = null } }
    };

    // Preserve the recorded trajectories from each previous movement tuning pass.
    private static readonly GameplayTuning arrow13x4ReplayTuning = v52 with
    {
        Arrows = v52.Arrows with { ArrowLengthPixels = 13, ArrowThicknessPixels = 4 }
    };
    private static readonly GameplayTuning arrow14x6ReplayTuning = v52 with
    {
        Arrows = v52.Arrows with { ArrowLengthPixels = 14, ArrowThicknessPixels = 6 }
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
        Player = v52.Player with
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
    internal static GameplayTuning LegacyReplayTuning { get; } = preDashShotTuning with { LegacyCorpses = true, LegacyProjectileInteractions = true, LegacyProjectileSafety = true, LegacyDashContacts = true, BellEyeAim = BellEyeAimMode.LockOnAcquisition };
    private static readonly GameplayTuning pulseReplayTuning = preDashShotTuning with { BellEyeAim = BellEyeAimMode.TrackOnPulse };
    private static readonly GameplayTuning shortestRouteReplayTuning = preDashShotTuning with { BellEyeAim = BellEyeAimMode.ShortestRoute };

    private static readonly GameplayFingerprint fingerprintFields =
        new(42, CoopWorld.Width, CoopWorld.Height, preMovementTuning);
    private static readonly GameplayFingerprint continuousRouteFields = fingerprintFields with
    {
        BellEyeTracksContinuousRoute = true
    };
    private static readonly GameplayFingerprint armorFields = continuousRouteFields with
    {
        DashCancelShots = v52.DashCancelShots, WallJumpCancelsDash = v52.WallJumpCancelsDash
    };
    private static readonly GameplayFingerprint slideJumpFields = armorFields with
    {
        SlideJumpPriority = v52.SlideJumpPriority
    };
    internal static string LegacyReplayFingerprint { get; } = GameplayFingerprint.Hash(fingerprintFields, beforeArmor: true);
    private static readonly string pulseReplayFingerprint =
        GameplayFingerprint.Hash(fingerprintFields with { BellEyeTracksEachPulse = true }, beforeArmor: true);
    private static readonly string shortestRouteReplayFingerprint =
        GameplayFingerprint.Hash(fingerprintFields with { BellEyeTracksLastInRangePosition = true }, beforeArmor: true);
    private static readonly string preDashShotFingerprint = GameplayFingerprint.Hash(continuousRouteFields, beforeArmor: true);
    private static readonly string preWallJumpFixFingerprint =
        GameplayFingerprint.Hash(continuousRouteFields with { DashCancelShots = v52.DashCancelShots }, beforeArmor: true);
    private static readonly string preBellEyeArmorFingerprint = GameplayFingerprint.Hash(armorFields, beforeArmor: true);
    private static readonly string preSlideJumpFingerprint = GameplayFingerprint.Hash(armorFields);
    private static readonly string preWallJumpTapBoostFingerprint = GameplayFingerprint.Hash(slideJumpFields);
    private static readonly GameplayFingerprint wallJumpFields = slideJumpFields with { WallJumpTapBoost = v52.WallJumpTapBoost };
    private static readonly string preDodgeJumpPriorityFingerprint = GameplayFingerprint.Hash(wallJumpFields);
    private static readonly GameplayFingerprint dodgeJumpFields = wallJumpFields with { DodgeJumpPriority = v52.DodgeJumpPriority };
    private static readonly string preMovementFingerprint = GameplayFingerprint.Hash(dodgeJumpFields);
    private static readonly string preSecondMovementFingerprint =
        GameplayFingerprint.Hash(dodgeJumpFields with { Tuning = preSecondMovementTuning });
    private static readonly string preSpawnShieldFingerprint =
        GameplayFingerprint.Hash(dodgeJumpFields with { Tuning = preSpawnShieldChange });
    private static readonly string preArrowFingerprint =
        GameplayFingerprint.Hash(dodgeJumpFields with { Tuning = preArrowTuning, UnshieldedPlayerSpawns = true });
    private static readonly GameplayFingerprint expandedArrowFields = dodgeJumpFields with
    {
        Tuning = v52, UnshieldedPlayerSpawns = true, ExpandedArrowContact = true
    };
    private static readonly string arrow13x4Fingerprint =
        GameplayFingerprint.Hash(expandedArrowFields with { Tuning = arrow13x4ReplayTuning });
    private static readonly string arrow14x6Fingerprint =
        GameplayFingerprint.Hash(expandedArrowFields with { Tuning = arrow14x6ReplayTuning });
    private static readonly string bowFingerprint = GameplayFingerprint.Hash(expandedArrowFields);
    private static readonly GameplayFingerprint peltastFields = expandedArrowFields with { Peltast = v52.Peltast with { PerfectBlock = null } };
    private static readonly GameplayFingerprint sharedAimFields = peltastFields with { SharedAimMovement = true };
    private static readonly GameplayTuning spear21Replay = v52 with
    {
        LegacyDashBlocksSpears = true,
        LegacySpearRefill = true,
        Peltast = v52.Peltast with { PerfectBlock = null, Throw = v52.Peltast.Throw with { ArrowLengthPixels = 21 } }
    };
    private static readonly string plantedGuardFingerprint = GameplayFingerprint.Hash(peltastFields);
    private static readonly string sharedAimFingerprint = GameplayFingerprint.Hash(sharedAimFields);
    private static readonly string planted21Fingerprint = GameplayFingerprint.Hash(peltastFields with { Peltast = spear21Replay.Peltast });
    private static readonly string sharedAim21Fingerprint = GameplayFingerprint.Hash(sharedAimFields with { Peltast = spear21Replay.Peltast });
    private static readonly GameplayTuning spear24Replay = v52 with
    {
        LegacyDashBlocksSpears = true,
        Peltast = v52.Peltast with { PerfectBlock = null, Throw = v52.Peltast.Throw with { ArrowLengthPixels = 24 } }
    };
    private static readonly GameplayFingerprint singleSpearFields = sharedAimFields with { PreserveSpearOnRespawn = true };
    private static readonly string spear24Fingerprint = GameplayFingerprint.Hash(singleSpearFields with { Peltast = spear24Replay.Peltast });
    private static readonly string legacySpearDashFingerprint = GameplayFingerprint.Hash(singleSpearFields);
    private static readonly GameplayFingerprint spearFields = singleSpearFields with { PeltastOnlySpearDash = true };
    private static readonly string spearFingerprint = GameplayFingerprint.Hash(spearFields);

    // v43 added the corpse pool.
    private static readonly GameplayTuning pinnedCorpseReplay = v52 with
        { CorpseRules = v52.CorpseRules with { Fade = null } };
    private static readonly string pinnedCorpseFingerprint = GameplayFingerprint.Hash(spearFields with
        { StateVersion = 43, CorpseRules = pinnedCorpseReplay.CorpseRules });
    private static readonly GameplayTuning longHoldReplay = v52 with
        { CorpseRules = v52.CorpseRules with { Fade = new() { DelayTicks = 60, DurationTicks = 30 } } };
    private static readonly string longHoldFingerprint = GameplayFingerprint.Hash(spearFields with
        { StateVersion = 43, CorpseRules = longHoldReplay.CorpseRules });
    private static readonly GameplayFingerprint corpseFields = spearFields with
        { StateVersion = 43, CorpseRules = v52.CorpseRules };
    private static readonly string prePiercingFingerprint = GameplayFingerprint.Hash(corpseFields);
    private static readonly string piercingFingerprint = GameplayFingerprint.Hash(corpseFields with { PiercingSpears = true });

    // v44 added Chakrams.
    private static readonly GameplayFingerprint haloFields = corpseFields with { PiercingSpears = true, StateVersion = 44 };
    private static readonly string HaloBowFingerprint = GameplayFingerprint.Hash(haloFields);
    private static readonly GameplayFingerprint chakramFields = haloFields with { Chakram = v52.Chakram };
    private static readonly string singleColorFingerprint = GameplayFingerprint.Hash(chakramFields);
    private static readonly GameplayFingerprint quarterFields = chakramFields with { ChakramQuarters = true };
    private static readonly string quarterFingerprint = GameplayFingerprint.Hash(quarterFields);
    private static readonly GameplayFingerprint spearPriorityFields = quarterFields with { SpearPriority = true };
    private static readonly string spearPriorityFingerprint = GameplayFingerprint.Hash(spearPriorityFields);

    // v45 added guards and ownership, v46 added moving support, v47 changed contacts.
    private static readonly GameplayFingerprint perfectBlockFields = spearPriorityFields with
        { StateVersion = 45, Peltast = v52.Peltast };
    private static readonly string perfectBlockFingerprint = GameplayFingerprint.Hash(perfectBlockFields);
    private static readonly string ownerColorFingerprint = GameplayFingerprint.Hash(perfectBlockFields with { ChakramQuarters = null });
    private static readonly string supportFingerprint = GameplayFingerprint.Hash(perfectBlockFields with
        { StateVersion = 46, ChakramQuarters = null });
    private static readonly string projectileFingerprint = GameplayFingerprint.Hash(perfectBlockFields with
        { StateVersion = 47, ChakramQuarters = null });
    private static readonly string fadedCarrierFingerprint = GameplayFingerprint.Hash(perfectBlockFields with
        { StateVersion = 48, ChakramQuarters = null });
    private static readonly string velocityFingerprint = GameplayFingerprint.Hash(perfectBlockFields with
        { StateVersion = 49, ChakramQuarters = null });
    private static readonly string activeRingFingerprint = GameplayFingerprint.Hash(perfectBlockFields with
        { StateVersion = 50, ChakramQuarters = null });
    private static readonly string dashContactFingerprint = GameplayFingerprint.Hash(perfectBlockFields with
        { StateVersion = 51, ChakramQuarters = null });
    private static readonly string nearestTargetFingerprint = GameplayFingerprint.Hash(perfectBlockFields with
        { StateVersion = 52, ChakramQuarters = null });
    private static readonly GameplayFingerprint assistFields = perfectBlockFields with
        { StateVersion = 53, ChakramQuarters = null, Tuning = baseline, Peltast = baseline.Peltast };
    private static readonly string assistFingerprint = GameplayFingerprint.Hash(assistFields);
    // The first v53 and v54 releases used narrower cones and disabled seeking on reflection.
    private static readonly GameplayTuning narrowAssist = baseline with
    {
        Arrows = baseline.Arrows with
        {
            ArrowLaunchAssistTurn = 424, ArrowSeekTurn = 20,
            Targeting = new() { LaunchConeDegrees = 22.5m, SeekConeDegrees = 25, SeekAfterPerfectBlock = false }
        },
        Peltast = baseline.Peltast with
        {
            Throw = baseline.Peltast.Throw with
            {
                ArrowSeekTurn = 8, ArrowSeekingRange = 60,
                Targeting = new() { LaunchConeDegrees = 22.5m, SeekConeDegrees = 20, SeekAfterPerfectBlock = false }
            }
        }
    };
    private static readonly GameplayFingerprint narrowFields = assistFields with
        { Tuning = narrowAssist, Peltast = narrowAssist.Peltast };
    private static readonly string narrow53Fingerprint = GameplayFingerprint.Hash(narrowFields);
    private static readonly string narrow54Fingerprint = GameplayFingerprint.Hash(narrowFields with { StateVersion = 54 });
    private static readonly string runFingerprint = GameplayFingerprint.Hash(assistFields with { StateVersion = 54 });
    private static readonly string relayFingerprint = GameplayFingerprint.Hash(assistFields with { StateVersion = 55 });
    private static readonly string noGiftsFingerprint = GameplayFingerprint.Hash(assistFields with { StateVersion = 57 });
    private static readonly string openOvertimeFingerprint = GameplayFingerprint.Hash(assistFields with { StateVersion = 56 });
    private static readonly string originalRevivalFingerprint = GameplayFingerprint.Hash(assistFields with { StateVersion = 58 });
    private static readonly GameplayFingerprint configuredFields = assistFields with { Tuning = singleInventory };
    private static readonly string configuredRevivalFingerprint = GameplayFingerprint.Hash(configuredFields with { StateVersion = 58 });
    private static readonly string singleInventoryFingerprint = GameplayFingerprint.Hash(configuredFields with { StateVersion = 59 });
    private static readonly GameplayFingerprint currentFields = configuredFields with
    {
        StateVersion = CoopWorld.StateVersion, Tuning = GameplayConfiguration.Current,
        Peltast = GameplayConfiguration.Current.Peltast, Chakram = GameplayConfiguration.Current.Chakram
    };
    private static readonly string v60Fingerprint = GameplayFingerprint.Hash(currentFields with { StateVersion = 60 });
    private static readonly string v61Fingerprint = GameplayFingerprint.Hash(currentFields with { StateVersion = 61 });
    private static readonly string v62Fingerprint = GameplayFingerprint.Hash(currentFields with { StateVersion = 62 });
    public static string Fingerprint { get; } = GameplayFingerprint.Hash(currentFields);

    // Keep the historical plain 64-character ID for the shipped profile. A
    // custom workbench profile travels in the same length-prefixed replay field.
    // Re-hash the validated settings before using them, never override live tuning.
    private const string BossPrefix = "/boss74/", V73Prefix = "/boss73/", V72Prefix = "/boss72/", V71Prefix = "/boss71/",
        V70Prefix = "/boss70/", V69Prefix = "/boss69/",
        V68Prefix = "/boss68/", SealPrefix = "/boss67/",
        RackPrefix = "/boss66/", CyclePrefix = "/boss65/", PlatePrefix = "/boss64/", PreviousBossPrefix = "/boss63/";
    private static readonly GameplayFingerprint v73Fields = currentFields with { StateVersion = 73, Tuning = v73 };
    private static readonly string v73Fingerprint = GameplayFingerprint.Hash(v73Fields);
    private static readonly GameplayTuning shipped73 = v73 with { Boss = new BossTuning() };
    private static readonly string shipped73Fingerprint = GameplayFingerprint.Hash(v73Fields with { Tuning = shipped73 });
    private static readonly GameplayFingerprint v72Fields = currentFields with { StateVersion = 72, Tuning = v72 };
    private static readonly string v72Fingerprint = GameplayFingerprint.Hash(v72Fields);
    private static readonly GameplayTuning shipped72 = v72 with { Boss = new BossTuning() };
    private static readonly string shipped72Fingerprint = GameplayFingerprint.Hash(v72Fields with { Tuning = shipped72 });
    private static readonly GameplayFingerprint v71Fields = currentFields with { StateVersion = 71, Tuning = v71 };
    private static readonly string v71Fingerprint = GameplayFingerprint.Hash(v71Fields);
    private static readonly GameplayTuning shipped71 = v71 with { Boss = new BossTuning() };
    private static readonly string shipped71Fingerprint = GameplayFingerprint.Hash(v71Fields with { Tuning = shipped71 });
    private static readonly GameplayFingerprint v70Fields = currentFields with { StateVersion = 70, Tuning = v70 };
    private static readonly string v70Fingerprint = GameplayFingerprint.Hash(v70Fields);
    private static readonly GameplayTuning shipped70 = v70 with { Boss = new BossTuning() };
    private static readonly string shipped70Fingerprint = GameplayFingerprint.Hash(v70Fields with { Tuning = shipped70 });
    private static readonly GameplayFingerprint v69Fields = currentFields with { StateVersion = 69, Tuning = v69 };
    private static readonly string v69Fingerprint = GameplayFingerprint.Hash(v69Fields);
    private static readonly GameplayTuning shipped69 = v69 with { Boss = new BossTuning() };
    private static readonly string shipped69Fingerprint = GameplayFingerprint.Hash(v69Fields with { Tuning = shipped69 });
    private static readonly GameplayFingerprint v68Fields = currentFields with { StateVersion = 68, Tuning = v68 };
    private static readonly string v68Fingerprint = GameplayFingerprint.Hash(v68Fields);
    private static readonly GameplayTuning shipped68 = v68 with { Boss = new BossTuning() };
    private static readonly string shipped68Fingerprint = GameplayFingerprint.Hash(v68Fields with { Tuning = shipped68 });
    private static readonly GameplayFingerprint previousFields = currentFields with { StateVersion = 63, Tuning = v63 };
    private static readonly GameplayFingerprint sealFields = currentFields with
    {
        StateVersion = 67, Tuning = v68 with { LegacyBossSequences = true }
    };
    private static readonly string v67Fingerprint = GameplayFingerprint.Hash(sealFields);
    private static readonly GameplayTuning shipped67 = sealFields.Tuning with { Boss = new BossTuning() };
    private static readonly string shipped67Fingerprint = GameplayFingerprint.Hash(sealFields with { Tuning = shipped67 });
    private static readonly GameplayFingerprint rackFields = currentFields with
    {
        StateVersion = 66, Tuning = v68 with { LegacyCollectorRacks = true }
    };
    private static readonly string v66Fingerprint = GameplayFingerprint.Hash(rackFields);
    private static readonly GameplayTuning shipped66 = rackFields.Tuning with { Boss = new BossTuning() };
    private static readonly string shipped66Fingerprint = GameplayFingerprint.Hash(rackFields with { Tuning = shipped66 });
    private static readonly GameplayFingerprint cycleFields = currentFields with
    {
        StateVersion = 65, Tuning = v68 with { LegacyWeaponPools = true }
    };
    private static readonly string v65Fingerprint = GameplayFingerprint.Hash(cycleFields);
    private static readonly GameplayTuning shipped65 = cycleFields.Tuning with { Boss = new BossTuning() };
    private static readonly string shipped65Fingerprint = GameplayFingerprint.Hash(cycleFields with { Tuning = shipped65 });
    private static readonly GameplayFingerprint plateFields = currentFields with
    {
        StateVersion = 64, Tuning = v68 with { LegacyPlateQueue = true }
    };
    private static readonly string v64Fingerprint = GameplayFingerprint.Hash(plateFields);
    private static readonly GameplayTuning shipped64 = plateFields.Tuning with { Boss = new BossTuning() };
    private static readonly string shipped64Fingerprint = GameplayFingerprint.Hash(plateFields with { Tuning = shipped64 });
    private static readonly string v63Fingerprint = GameplayFingerprint.Hash(previousFields);
    private static readonly GameplayTuning shipped63 = v63 with { Boss = new BossTuning() };
    private static readonly string shipped63Fingerprint = GameplayFingerprint.Hash(previousFields with { Tuning = shipped63 });
    private static readonly GameplayTuning shipped = GameplayConfiguration.Current with { Boss = new BossTuning() };
    private static readonly string shippedFingerprint = GameplayFingerprint.Hash(currentFields with { Tuning = shipped });
    // The original v63 prototype had no Toll section. Null fields are omitted
    // from the canonical hash. Keep the original values for its plain ID too.
    private static readonly GameplayTuning prototype = shipped63 with
    {
        Boss = new BossTuning
        {
            PhaseTwoPercent = 50, Hover = new() { Amplitude = 32, Lift = 8 },
            Defense = new() { Interrupt = InterruptRule.Stagger, Threshold = ThresholdRule.Carry }
        }
    };
    private static readonly string prototypeFingerprint = PrototypeHash(prototype);
    private static string PrototypeHash(GameplayTuning tuning) => GameplayFingerprint.Hash(previousFields with
        { Tuning = tuning with { Boss = tuning.Boss with { Toll = null } } });

    internal static string RecordingId(BossTuning boss)
    {
        if (boss == shipped.Boss) return shippedFingerprint;
        var tuning = GameplayConfiguration.Current with { Boss = BossConfiguration.Validate(boss) };
        return GameplayFingerprint.Hash(currentFields with { Tuning = tuning }) + BossPrefix +
            JsonSerializer.Serialize(boss, BossJson.Default.BossTuning);
    }

    private static bool IncludesBoss(string id) => id.Length > 64 &&
        (id.AsSpan(64).StartsWith(BossPrefix, StringComparison.Ordinal) ||
         id.AsSpan(64).StartsWith(V73Prefix, StringComparison.Ordinal) ||
         id.AsSpan(64).StartsWith(V72Prefix, StringComparison.Ordinal) ||
         id.AsSpan(64).StartsWith(V71Prefix, StringComparison.Ordinal) ||
         id.AsSpan(64).StartsWith(V70Prefix, StringComparison.Ordinal) ||
         id.AsSpan(64).StartsWith(V69Prefix, StringComparison.Ordinal) ||
         id.AsSpan(64).StartsWith(V68Prefix, StringComparison.Ordinal) ||
         id.AsSpan(64).StartsWith(SealPrefix, StringComparison.Ordinal) ||
         id.AsSpan(64).StartsWith(RackPrefix, StringComparison.Ordinal) ||
         id.AsSpan(64).StartsWith(CyclePrefix, StringComparison.Ordinal) ||
         id.AsSpan(64).StartsWith(PlatePrefix, StringComparison.Ordinal) ||
         id.AsSpan(64).StartsWith(PreviousBossPrefix, StringComparison.Ordinal));

    internal static bool HasMatchRules(string fingerprint) => fingerprint == Fingerprint ||
        fingerprint == v73Fingerprint || fingerprint == shipped73Fingerprint ||
        fingerprint == v72Fingerprint || fingerprint == shipped72Fingerprint ||
        fingerprint == v71Fingerprint || fingerprint == shipped71Fingerprint ||
        fingerprint == v70Fingerprint || fingerprint == shipped70Fingerprint ||
        fingerprint == v69Fingerprint || fingerprint == shipped69Fingerprint ||
        fingerprint == v68Fingerprint || fingerprint == shipped68Fingerprint ||
        fingerprint == v67Fingerprint || fingerprint == shipped67Fingerprint ||
        fingerprint == v66Fingerprint || fingerprint == shipped66Fingerprint ||
        fingerprint == v65Fingerprint || fingerprint == shipped65Fingerprint ||
        fingerprint == v64Fingerprint || fingerprint == shipped64Fingerprint ||
        fingerprint == v63Fingerprint || fingerprint == shipped63Fingerprint ||
        fingerprint == shippedFingerprint || fingerprint == prototypeFingerprint || IncludesBoss(fingerprint) ||
        fingerprint == v62Fingerprint || fingerprint == v61Fingerprint || fingerprint == v60Fingerprint || fingerprint == singleInventoryFingerprint ||
        fingerprint == originalRevivalFingerprint || fingerprint == configuredRevivalFingerprint ||
        fingerprint == noGiftsFingerprint || fingerprint == openOvertimeFingerprint;

    private static readonly byte[] fingerprintBytes = Convert.FromHexString(Fingerprint);
    internal static ReadOnlySpan<byte> FingerprintBytes => fingerprintBytes;

    internal static GameplayTuning Resolve(string fingerprint)
    {
        if (fingerprint == Fingerprint)
            return GameplayConfiguration.Current;
        if (fingerprint == v73Fingerprint) return v73;
        if (fingerprint == v72Fingerprint) return v72;
        if (fingerprint == shipped73Fingerprint) return shipped73;
        if (fingerprint == shipped72Fingerprint) return shipped72;
        if (fingerprint == v71Fingerprint) return v71;
        if (fingerprint == shipped71Fingerprint) return shipped71;
        if (fingerprint == v70Fingerprint) return v70;
        if (fingerprint == v69Fingerprint) return v69;
        if (fingerprint == shipped70Fingerprint) return shipped70;
        if (fingerprint == shipped69Fingerprint) return shipped69;
        if (fingerprint == v68Fingerprint) return v68;
        if (fingerprint == shipped68Fingerprint) return shipped68;
        if (fingerprint == v67Fingerprint) return sealFields.Tuning;
        if (fingerprint == shipped67Fingerprint) return shipped67;
        if (fingerprint == v66Fingerprint) return rackFields.Tuning;
        if (fingerprint == shipped66Fingerprint) return shipped66;
        if (fingerprint == v65Fingerprint) return cycleFields.Tuning;
        if (fingerprint == shipped65Fingerprint) return shipped65;
        if (fingerprint == v64Fingerprint) return plateFields.Tuning;
        if (fingerprint == shipped64Fingerprint) return shipped64;
        if (fingerprint == v63Fingerprint) return v63;
        if (fingerprint == shipped63Fingerprint) return shipped63;
        if (fingerprint == shippedFingerprint) return shipped;
        if (fingerprint == prototypeFingerprint) return prototype;
        if (IncludesBoss(fingerprint))
        {
            try
            {
                var json = fingerprint[(64 + BossPrefix.Length)..];
                using var document = JsonDocument.Parse(json);
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("Invalid boss settings in replay.");
                bool old = !document.RootElement.TryGetProperty(nameof(BossTuning.Toll), out _);
                var settings = JsonSerializer.Deserialize(json, BossJson.Default.BossTuning);
                if (old) settings = settings with { Toll = new() };
                bool previous = fingerprint.AsSpan(64).StartsWith(PreviousBossPrefix, StringComparison.Ordinal);
                var fields = previous ? previousFields :
                    fingerprint.AsSpan(64).StartsWith(PlatePrefix, StringComparison.Ordinal) ? plateFields :
                    fingerprint.AsSpan(64).StartsWith(CyclePrefix, StringComparison.Ordinal) ? cycleFields :
                    fingerprint.AsSpan(64).StartsWith(RackPrefix, StringComparison.Ordinal) ? rackFields :
                    fingerprint.AsSpan(64).StartsWith(SealPrefix, StringComparison.Ordinal) ? sealFields :
                    fingerprint.AsSpan(64).StartsWith(V68Prefix, StringComparison.Ordinal) ? v68Fields :
                    fingerprint.AsSpan(64).StartsWith(V69Prefix, StringComparison.Ordinal) ? v69Fields :
                    fingerprint.AsSpan(64).StartsWith(V70Prefix, StringComparison.Ordinal) ? v70Fields :
                    fingerprint.AsSpan(64).StartsWith(V71Prefix, StringComparison.Ordinal) ? v71Fields :
                    fingerprint.AsSpan(64).StartsWith(V72Prefix, StringComparison.Ordinal) ? v72Fields :
                    fingerprint.AsSpan(64).StartsWith(V73Prefix, StringComparison.Ordinal) ? v73Fields : currentFields;
                var restored = fields.Tuning with { Boss = BossConfiguration.Validate(settings) };
                if ((old && previous ? PrototypeHash(restored) : GameplayFingerprint.Hash(fields with { Tuning = restored })) == fingerprint[..64])
                    return restored;
                throw new InvalidDataException("Replay boss tuning does not match its gameplay fingerprint.");
            }
            catch (JsonException error)
            {
                throw new InvalidDataException("Invalid boss settings in replay.", error);
            }
        }
        if (fingerprint == v62Fingerprint)
            return v62;
        if (fingerprint == v61Fingerprint)
            return v61;
        if (fingerprint == v60Fingerprint)
            return v60;
        if (fingerprint == singleInventoryFingerprint)
            return singleInventory;
        if (fingerprint == configuredRevivalFingerprint)
            return singleInventory with { LegacyChakramSelfHits = true };
        if (fingerprint == originalRevivalFingerprint)
            return baseline;
        if (fingerprint == noGiftsFingerprint)
            return baseline with { LegacyNoGifts = true };
        if (fingerprint == openOvertimeFingerprint)
            return baseline with { LegacyOpenOvertime = true };
        if (fingerprint == relayFingerprint)
            return baseline with { LegacySharedLives = true };
        if (fingerprint == runFingerprint)
            return baseline with { LegacyUnscoredPvP = true };
        if (fingerprint == narrow54Fingerprint)
            return narrowAssist with { LegacyUnscoredPvP = true };
        if (fingerprint == narrow53Fingerprint)
            return narrowAssist with { LegacyUnlimitedRespawns = true };
        if (fingerprint == assistFingerprint)
            return baseline with { LegacyUnlimitedRespawns = true };
        if (fingerprint == nearestTargetFingerprint)
            return v52;
        if (fingerprint == dashContactFingerprint)
            return v52 with { LegacyChakramDeflectOnly = true };
        return BeforeChakramCatches(fingerprint) with { LegacyChakramDeflectOnly = true };
    }

    private static GameplayTuning BeforeChakramCatches(string fingerprint)
    {
        if (fingerprint == activeRingFingerprint)
            return v52 with { LegacyDashContacts = true };
        return BeforeDashContacts(fingerprint) with { LegacyDashContacts = true };
    }

    private static GameplayTuning BeforeDashContacts(string fingerprint)
    {
        if (fingerprint == velocityFingerprint)
            return v52 with { LegacyChakramImmunity = true };
        var previous = fingerprint == fadedCarrierFingerprint ? v52 : BeforeVelocityContacts(fingerprint);
        return previous with { LegacyChakramImmunity = true, LegacyProjectileSafety = true };
    }

    private static GameplayTuning BeforeVelocityContacts(string fingerprint)
    {
        if (fingerprint == projectileFingerprint)
            return v52 with { LegacyFadedCarriers = true };
        if (fingerprint == supportFingerprint)
            return v52 with { LegacyProjectileInteractions = true, LegacyFadedCarriers = true };

        return BeforeMovingSupports(fingerprint) with
        {
            LegacyFreeChakrams = true,
            LegacyProjectileInteractions = true,
            LegacyFadedCarriers = true
        };
    }

    private static GameplayTuning BeforeMovingSupports(string fingerprint)
    {
        if (fingerprint == ownerColorFingerprint)
            return v52;
        if (fingerprint == perfectBlockFingerprint)
            return v52 with { LegacyChakramQuarters = true };
        if (fingerprint == spearPriorityFingerprint)
            return v52 with { LegacyChakramQuarters = true, LegacyReflections = true };

        return BeforeSpearPriority(fingerprint) with { LegacySpearPassThrough = true, LegacyReflections = true };
    }

    private static GameplayTuning BeforeSpearPriority(string fingerprint)
    {
        if (fingerprint == quarterFingerprint)
            return v52 with { LegacyChakramQuarters = true };
        if (fingerprint == singleColorFingerprint)
            return v52 with { LegacySingleColorChakram = true };
        if (fingerprint == HaloBowFingerprint)
            return v52 with { LegacySingleColorChakram = true, LegacyHaloBow = true, Chakram = new() };
        if (fingerprint == piercingFingerprint)
            return v52 with { LegacyHalo = true };

        var tuning = fingerprint switch
        {
            var value when value == prePiercingFingerprint => v52,
            var value when value == longHoldFingerprint => longHoldReplay,
            var value when value == pinnedCorpseFingerprint => pinnedCorpseReplay,
            _ => PreviousTuning(fingerprint) with { LegacyCorpses = true }
        };
        return tuning with { LegacySpearContacts = true, LegacyHalo = true };
    }

    private static GameplayTuning PreviousTuning(string fingerprint) => fingerprint switch
    {
        var value when value == spearFingerprint || value == bowFingerprint => v52,
        var value when value == legacySpearDashFingerprint => v52 with { LegacyDashBlocksSpears = true },
        var value when value == spear24Fingerprint => spear24Replay,
        var value when value == planted21Fingerprint => spear21Replay with { LegacyPlantedGuard = true },
        var value when value == sharedAim21Fingerprint => spear21Replay,
        var value when value == plantedGuardFingerprint => v52 with { LegacyPlantedGuard = true, LegacySpearRefill = true, LegacyDashBlocksSpears = true },
        var value when value == sharedAimFingerprint => v52 with { LegacySpearRefill = true, LegacyDashBlocksSpears = true },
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
}
