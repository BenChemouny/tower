using System;
using System.IO;
using Tower.Simulation;

namespace Tower.Session.Configuration;

// Keep the derived presets and their hashes in declaration order. Each profile
// starts with the current validated settings and restores the older rules.
internal static class ReplayProfiles
{
    private static GameplayTuning Current => GameplayConfiguration.Current;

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
    internal static string LegacyReplayFingerprint { get; } = GameplayFingerprint.Hash(fingerprintFields, beforeArmor: true);
    private static readonly string pulseReplayFingerprint =
        GameplayFingerprint.Hash(fingerprintFields with { BellEyeTracksEachPulse = true }, beforeArmor: true);
    private static readonly string shortestRouteReplayFingerprint =
        GameplayFingerprint.Hash(fingerprintFields with { BellEyeTracksLastInRangePosition = true }, beforeArmor: true);
    private static readonly string preDashShotFingerprint = GameplayFingerprint.Hash(continuousRouteFields, beforeArmor: true);
    private static readonly string preWallJumpFixFingerprint =
        GameplayFingerprint.Hash(continuousRouteFields with { DashCancelShots = Current.DashCancelShots }, beforeArmor: true);
    private static readonly string preBellEyeArmorFingerprint = GameplayFingerprint.Hash(armorFields, beforeArmor: true);
    private static readonly string preSlideJumpFingerprint = GameplayFingerprint.Hash(armorFields);
    private static readonly string preWallJumpTapBoostFingerprint = GameplayFingerprint.Hash(slideJumpFields);
    private static readonly GameplayFingerprint wallJumpFields = slideJumpFields with { WallJumpTapBoost = Current.WallJumpTapBoost };
    private static readonly string preDodgeJumpPriorityFingerprint = GameplayFingerprint.Hash(wallJumpFields);
    private static readonly GameplayFingerprint dodgeJumpFields = wallJumpFields with { DodgeJumpPriority = Current.DodgeJumpPriority };
    private static readonly string preMovementFingerprint = GameplayFingerprint.Hash(dodgeJumpFields);
    private static readonly string preSecondMovementFingerprint =
        GameplayFingerprint.Hash(dodgeJumpFields with { Tuning = preSecondMovementTuning });
    private static readonly string preSpawnShieldFingerprint =
        GameplayFingerprint.Hash(dodgeJumpFields with { Tuning = preSpawnShieldChange });
    private static readonly string preArrowFingerprint =
        GameplayFingerprint.Hash(dodgeJumpFields with { Tuning = preArrowTuning, UnshieldedPlayerSpawns = true });
    private static readonly GameplayFingerprint expandedArrowFields = dodgeJumpFields with
    {
        Tuning = Current, UnshieldedPlayerSpawns = true, ExpandedArrowContact = true
    };
    private static readonly string arrow13x4Fingerprint =
        GameplayFingerprint.Hash(expandedArrowFields with { Tuning = arrow13x4ReplayTuning });
    private static readonly string arrow14x6Fingerprint =
        GameplayFingerprint.Hash(expandedArrowFields with { Tuning = arrow14x6ReplayTuning });
    private static readonly string bowFingerprint = GameplayFingerprint.Hash(expandedArrowFields);
    private static readonly GameplayFingerprint peltastFields = expandedArrowFields with { Peltast = Current.Peltast with { PerfectBlock = null } };
    private static readonly GameplayFingerprint sharedAimFields = peltastFields with { SharedAimMovement = true };
    private static readonly GameplayTuning spear21Replay = Current with
    {
        LegacyDashBlocksSpears = true,
        LegacySpearRefill = true,
        Peltast = Current.Peltast with { PerfectBlock = null, Throw = Current.Peltast.Throw with { ArrowLengthPixels = 21 } }
    };
    private static readonly string plantedGuardFingerprint = GameplayFingerprint.Hash(peltastFields);
    private static readonly string sharedAimFingerprint = GameplayFingerprint.Hash(sharedAimFields);
    private static readonly string planted21Fingerprint = GameplayFingerprint.Hash(peltastFields with { Peltast = spear21Replay.Peltast });
    private static readonly string sharedAim21Fingerprint = GameplayFingerprint.Hash(sharedAimFields with { Peltast = spear21Replay.Peltast });
    private static readonly GameplayTuning spear24Replay = Current with
    {
        LegacyDashBlocksSpears = true,
        Peltast = Current.Peltast with { PerfectBlock = null, Throw = Current.Peltast.Throw with { ArrowLengthPixels = 24 } }
    };
    private static readonly GameplayFingerprint singleSpearFields = sharedAimFields with { PreserveSpearOnRespawn = true };
    private static readonly string spear24Fingerprint = GameplayFingerprint.Hash(singleSpearFields with { Peltast = spear24Replay.Peltast });
    private static readonly string legacySpearDashFingerprint = GameplayFingerprint.Hash(singleSpearFields);
    private static readonly GameplayFingerprint spearFields = singleSpearFields with { PeltastOnlySpearDash = true };
    private static readonly string spearFingerprint = GameplayFingerprint.Hash(spearFields);

    // v43 added the corpse pool.
    private static readonly GameplayTuning pinnedCorpseReplay = Current with
        { CorpseRules = Current.CorpseRules with { Fade = null } };
    private static readonly string pinnedCorpseFingerprint = GameplayFingerprint.Hash(spearFields with
        { StateVersion = 43, CorpseRules = pinnedCorpseReplay.CorpseRules });
    private static readonly GameplayTuning longHoldReplay = Current with
        { CorpseRules = Current.CorpseRules with { Fade = new() { DelayTicks = 60, DurationTicks = 30 } } };
    private static readonly string longHoldFingerprint = GameplayFingerprint.Hash(spearFields with
        { StateVersion = 43, CorpseRules = longHoldReplay.CorpseRules });
    private static readonly GameplayFingerprint corpseFields = spearFields with
        { StateVersion = 43, CorpseRules = Current.CorpseRules };
    private static readonly string prePiercingFingerprint = GameplayFingerprint.Hash(corpseFields);
    private static readonly string piercingFingerprint = GameplayFingerprint.Hash(corpseFields with { PiercingSpears = true });

    // v44 added Chakrams.
    private static readonly GameplayFingerprint haloFields = corpseFields with { PiercingSpears = true, StateVersion = 44 };
    private static readonly string HaloBowFingerprint = GameplayFingerprint.Hash(haloFields);
    private static readonly GameplayFingerprint chakramFields = haloFields with { Chakram = Current.Chakram };
    private static readonly string singleColorFingerprint = GameplayFingerprint.Hash(chakramFields);
    private static readonly GameplayFingerprint quarterFields = chakramFields with { ChakramQuarters = true };
    private static readonly string quarterFingerprint = GameplayFingerprint.Hash(quarterFields);
    private static readonly GameplayFingerprint spearPriorityFields = quarterFields with { SpearPriority = true };
    private static readonly string spearPriorityFingerprint = GameplayFingerprint.Hash(spearPriorityFields);

    // v45 added guards and ownership, v46 added moving support, v47 changed contacts.
    private static readonly GameplayFingerprint perfectBlockFields = spearPriorityFields with
        { StateVersion = 45, Peltast = Current.Peltast };
    private static readonly string perfectBlockFingerprint = GameplayFingerprint.Hash(perfectBlockFields);
    private static readonly string ownerColorFingerprint = GameplayFingerprint.Hash(perfectBlockFields with { ChakramQuarters = null });
    private static readonly string supportFingerprint = GameplayFingerprint.Hash(perfectBlockFields with
        { StateVersion = 46, ChakramQuarters = null });
    public static string Fingerprint { get; } = GameplayFingerprint.Hash(perfectBlockFields with
        { StateVersion = CoopWorld.StateVersion, ChakramQuarters = null });

    private static readonly byte[] fingerprintBytes = Convert.FromHexString(Fingerprint);
    internal static ReadOnlySpan<byte> FingerprintBytes => fingerprintBytes;

    internal static GameplayTuning Resolve(string fingerprint)
    {
        if (fingerprint == Fingerprint)
            return Current;
        if (fingerprint == supportFingerprint)
            return Current with { LegacyProjectileInteractions = true };

        return BeforeMovingSupports(fingerprint) with
        {
            LegacyFreeChakrams = true,
            LegacyProjectileInteractions = true
        };
    }

    private static GameplayTuning BeforeMovingSupports(string fingerprint)
    {
        if (fingerprint == ownerColorFingerprint)
            return Current;
        if (fingerprint == perfectBlockFingerprint)
            return Current with { LegacyChakramQuarters = true };
        if (fingerprint == spearPriorityFingerprint)
            return Current with { LegacyChakramQuarters = true, LegacyReflections = true };

        return BeforeSpearPriority(fingerprint) with { LegacySpearPassThrough = true, LegacyReflections = true };
    }

    private static GameplayTuning BeforeSpearPriority(string fingerprint)
    {
        if (fingerprint == quarterFingerprint)
            return Current with { LegacyChakramQuarters = true };
        if (fingerprint == singleColorFingerprint)
            return Current with { LegacySingleColorChakram = true };
        if (fingerprint == HaloBowFingerprint)
            return Current with { LegacySingleColorChakram = true, LegacyHaloBow = true, Chakram = new() };
        if (fingerprint == piercingFingerprint)
            return Current with { LegacyHalo = true };

        var tuning = fingerprint switch
        {
            var value when value == prePiercingFingerprint => Current,
            var value when value == longHoldFingerprint => longHoldReplay,
            var value when value == pinnedCorpseFingerprint => pinnedCorpseReplay,
            _ => PreviousTuning(fingerprint) with { LegacyCorpses = true }
        };
        return tuning with { LegacySpearContacts = true, LegacyHalo = true };
    }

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
}
