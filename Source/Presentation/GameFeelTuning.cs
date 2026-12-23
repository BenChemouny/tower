using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tower.Session.Configuration;

namespace Tower.Presentation;

internal sealed record ChalkPuffTuning
{
    public float Opacity { get; init; } = .80f;
    public int RunningSpeedPixelsPerSecond { get; init; } = 45;
    public int HeavyLandingSpeedPixelsPerSecond { get; init; } = 155;

    internal bool Valid => Opacity is >= 0 and <= 1 &&
        RunningSpeedPixelsPerSecond is >= 1 and <= 1000 &&
        HeavyLandingSpeedPixelsPerSecond is >= 1 and <= 1000;
}

internal sealed record HeelPuffTuning
{
    public float RunOpacity { get; init; } = .80f;
    public float BrakeOpacity { get; init; } = .80f;
    public float TurnaroundOpacity { get; init; } = .80f;
    public int MinimumSpeedPixelsPerSecond { get; init; } = 70;

    internal bool Valid => RunOpacity is >= 0 and <= 1 && BrakeOpacity is >= 0 and <= 1 &&
        TurnaroundOpacity is >= 0 and <= 1 && MinimumSpeedPixelsPerSecond is >= 1 and <= 1000;
}

internal sealed record ChalkBloomTuning
{
    public float SlideOpacity { get; init; } = .80f;
    public float WallJumpOpacity { get; init; } = .80f;
    public float LedgeGrabOpacity { get; init; } = .80f;
    public int SlideIntervalTicks { get; init; } = 11;
    public int ExtraSlideFlecks { get; init; } = 2;

    internal bool Valid => SlideOpacity is >= 0 and <= 1 && WallJumpOpacity is >= 0 and <= 1 &&
        LedgeGrabOpacity is >= 0 and <= 1 && SlideIntervalTicks is >= 1 and <= 120 &&
        ExtraSlideFlecks is >= 0 and <= 4;
}

internal sealed record ChalkRollTuning
{
    public float PushOffOpacity { get; init; } = .80f;
    public float SkimOpacity { get; init; } = .80f;
    public float SettleOpacity { get; init; } = .80f;
    public int SkimIntervalTicks { get; init; } = 5;

    internal bool Valid => PushOffOpacity is >= 0 and <= 1 && SkimOpacity is >= 0 and <= 1 &&
        SettleOpacity is >= 0 and <= 1 && SkimIntervalTicks is >= 1 and <= 120;
}

internal sealed record FlintTuning
{
    public float ArrowOpacity { get; init; } = 1;
    public float SpearOpacity { get; init; } = 1;

    internal bool Valid => ArrowOpacity is >= 0 and <= 1 && SpearOpacity is >= 0 and <= 1;
}

internal sealed record CrossfireTuning
{
    public float ClashOpacity { get; init; } = 1;
    public float CatchOpacity { get; init; } = 1;
    public float DeflectOpacity { get; init; } = 1;

    internal bool Valid => ClashOpacity is >= 0 and <= 1 && CatchOpacity is >= 0 and <= 1 &&
        DeflectOpacity is >= 0 and <= 1;
}

internal sealed record OrbitTuning
{
    public float RicochetOpacity { get; init; } = 1;
    public float LowSpinOpacity { get; init; } = 1;
    public float ExhaustOpacity { get; init; } = 1;
    public float TrailOpacity { get; init; } = 1;
    public float ArcOpacity { get; init; } = 1;
    public float RestOpacity { get; init; } = 1;
    public int TrailLengthPixels { get; init; } = 14;
    public int LowSpinTrailPixels { get; init; } = 10;

    internal bool Valid => RicochetOpacity is >= 0 and <= 1 && LowSpinOpacity is >= 0 and <= 1 &&
        ExhaustOpacity is >= 0 and <= 1 && TrailOpacity is >= 0 and <= 1 &&
        ArcOpacity is >= 0 and <= 1 && RestOpacity is >= 0 and <= 1 &&
        TrailLengthPixels is >= 0 and <= 32 && LowSpinTrailPixels is >= 0 and <= 32;
}

internal sealed record WaveguardTuning
{
    public float BlockOpacity { get; init; } = 1;
    public float PerfectBlockOpacity { get; init; } = 1;
    public float BarrierBreakOpacity { get; init; } = 1;

    internal bool Valid => BlockOpacity is >= 0 and <= 1 && PerfectBlockOpacity is >= 0 and <= 1 &&
        BarrierBreakOpacity is >= 0 and <= 1;
}

internal sealed record EmberCutTuning
{
    public float DamageOpacity { get; init; } = 1;
    public int DamageTicks { get; init; } = 15;
    public float EnemyDefeatOpacity { get; init; } = 1;
    public int EnemyDefeatTicks { get; init; } = 27;

    internal bool Valid => DamageOpacity is >= 0 and <= 1 && EnemyDefeatOpacity is >= 0 and <= 1 &&
        DamageTicks is >= 1 and <= 120 && EnemyDefeatTicks is >= 1 and <= 120;
}

internal sealed record StarfallTuning
{
    public float PlayerDeathOpacity { get; init; } = 1;
    public int PlayerDeathTicks { get; init; } = 27;
    public float BossDefeatOpacity { get; init; } = 1;
    public int BossDefeatTicks { get; init; } = 36;

    internal bool Valid => PlayerDeathOpacity is >= 0 and <= 1 && BossDefeatOpacity is >= 0 and <= 1 &&
        PlayerDeathTicks is >= 1 and <= 120 && BossDefeatTicks is >= 1 and <= 120;
}

internal sealed record DashTrailTuning
{
    public string Style { get; init; } = "Echo";
    public float EchoTint { get; init; } = .30f;
    public float EchoOpacity { get; init; } = .83f;
    public int EchoSpacingTicks { get; init; } = 3;
    public int EchoLifetimeTicks { get; init; } = 10;
    public float PhantomOpacity { get; init; } = .40f;
    public int PhantomDelayTicks { get; init; } = 5;
    public int PhantomStreakLength { get; init; } = 31;

    internal bool Valid => Style is "Echo" or "Phantom" or "Off" &&
        EchoTint is >= 0 and <= 1 && EchoOpacity is >= 0 and <= 1 &&
        EchoSpacingTicks is >= 1 and <= 30 && EchoLifetimeTicks is >= 1 and <= 30 &&
        PhantomOpacity is >= 0 and <= 1 && PhantomDelayTicks is >= 1 and <= 30 &&
        PhantomStreakLength is >= 0 and <= 64;
}

// This file is read only by the host. It is outside gameplay fingerprints and rollback state.
internal sealed partial record GameFeelTuning
{
    [JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
    [JsonSerializable(typeof(GameFeelTuning))]
    private sealed partial class GameFeelJson : JsonSerializerContext
    {
    }

    public static GameFeelTuning Current { get; } = Load();

    public float MusicVolume { get; init; }
    public float BossVolume { get; init; } = .82f;
    public float CombatVolume { get; init; } = 1;
    public float InterfaceVolume { get; init; } = 1;
    public bool ShowSealGaps { get; init; } = true;
    public bool ReducedMotion { get; init; }
    public bool ReducedFlashes { get; init; }
    public int BossParticleBudget { get; init; } = 128;
    public int CatchHoldFrames { get; init; } = 3;
    public int ClashHoldFrames { get; init; } = 3;
    public int DefeatHoldFrames { get; init; } = 5;
    public int PerfectBlockFlashFrames { get; init; } = 4;
    public int PerfectBlockHoldFrames { get; init; } = 3;
    public float PerfectBlockShakePixels { get; init; } = 2;
    // Accept legacy spark counts in older settings files. The authored sheets use opacity.
    public int PerfectBlockSparkCount { get; init; } = 16;
    public int FlashFrames { get; init; } = 2;
    public int LightShakeFrames { get; init; } = 6;
    public float LightShakePixels { get; init; } = 1;
    public int DefeatShakeFrames { get; init; } = 10;
    public float DefeatShakePixels { get; init; } = 3;
    public int StretchFrames { get; init; } = 6;
    public float JumpScaleX { get; init; } = .86f;
    public float JumpScaleY { get; init; } = 1.17f;
    public float LandScaleX { get; init; } = 1.24f;
    public float LandScaleY { get; init; } = .78f;
    public DashTrailTuning DashTrail { get; init; } = new();
    public ChalkPuffTuning ChalkPuff { get; init; } = new();
    public HeelPuffTuning HeelPuff { get; init; } = new();
    public ChalkBloomTuning ChalkBloom { get; init; } = new();
    public ChalkRollTuning ChalkRoll { get; init; } = new();
    public FlintTuning Flint { get; init; } = new();
    public CrossfireTuning Crossfire { get; init; } = new();
    public OrbitTuning Orbit { get; init; } = new();
    public WaveguardTuning Waveguard { get; init; } = new();
    public EmberCutTuning EmberCut { get; init; } = new();
    public StarfallTuning Starfall { get; init; } = new();
    public int ContactShadowReachPixels { get; init; } = 24;
    public float ContactShadowIntensity { get; init; } = .75f;
    public int DustCount { get; init; } = 5;
    public int JumpDustCount { get; init; } = 3;
    public int WallJumpDustCount { get; init; } = 3;
    public int ShieldSparkCount { get; init; } = 7;
    // Accept legacy catch, clash and defeat settings in older files.
    public int CatchSparkCount { get; init; } = 5;
    public int ClashSparksPerDirection { get; init; } = 5;
    public int DefeatSparkCount { get; init; } = 10;
    public int ParticleLifeFrames { get; init; } = 10;
    public int ComboWindowFrames { get; init; } = 45;
    public int ComboPitchSteps { get; init; } = 3;
    public float ComboPitchSemitones { get; init; } = 2;
    public float PitchVariationPercent { get; init; } = 7;
    public float CatchLayerVolume { get; init; } = .16f;
    // Accepted for older gamefeel.json files. Arcade blocks use a single clip.
    public float ShieldLayerVolume { get; init; } = .09f;
    public float DefeatLayerVolume { get; init; } = .08f;
    public int CrusherShakeFrames { get; init; } = 7;
    public float CrusherShakePixels { get; init; } = 2;
    public int CrusherDustPerSide { get; init; } = 4;
    public float CrusherWarningVolume { get; init; } = .42f;
    public float CrusherSlamVolume { get; init; } = .28f;

    public static GameFeelTuning Read(string path)
    {
        var t = ConfigFile.DeserializeWithDefaults(File.ReadAllText(path), GameFeelJson.Default.GameFeelTuning, new GameFeelTuning());
        if (t == null || t.BossParticleBudget is < 0 or > 256 || !InRange(t.MusicVolume, 0, 1) ||
            !InRange(t.BossVolume, 0, 1) || !InRange(t.CombatVolume, 0, 1) || !InRange(t.InterfaceVolume, 0, 1) ||
            t.DashTrail is not { Valid: true } || t.ChalkPuff is not { Valid: true } ||
            t.HeelPuff is not { Valid: true } || t.ChalkBloom is not { Valid: true } ||
            t.ChalkRoll is not { Valid: true } ||
            t.Flint is not { Valid: true } ||
            t.Crossfire is not { Valid: true } ||
            t.Orbit is not { Valid: true } ||
            t.Waveguard is not { Valid: true } ||
            t.EmberCut is not { Valid: true } || t.Starfall is not { Valid: true } ||
            !Duration(t.CatchHoldFrames) || !Duration(t.ClashHoldFrames) ||
            !Duration(t.PerfectBlockFlashFrames) || !Duration(t.PerfectBlockHoldFrames) ||
            !InRange(t.PerfectBlockShakePixels, 0, 12) || !Count(t.PerfectBlockSparkCount) ||
            !Duration(t.DefeatHoldFrames) || !Duration(t.FlashFrames) || !Duration(t.LightShakeFrames) ||
            !Duration(t.DefeatShakeFrames) || !Duration(t.StretchFrames) ||
            !InRange(t.LightShakePixels, 0, 12) || !InRange(t.DefeatShakePixels, 0, 12) ||
            !InRange(t.JumpScaleX, .25f, 2) || !InRange(t.JumpScaleY, .25f, 2) ||
            !InRange(t.LandScaleX, .25f, 2) || !InRange(t.LandScaleY, .25f, 2) ||
            // The shadow column mask reserves three extra bits for terrain sampling.
            t.ContactShadowReachPixels is < 1 or > 60 || !InRange(t.ContactShadowIntensity, 0, 1) ||
            !Count(t.DustCount) || !Count(t.JumpDustCount) || !Count(t.WallJumpDustCount) ||
            !Count(t.CatchSparkCount) || !Count(t.ClashSparksPerDirection) ||
            !Count(t.ShieldSparkCount) || !Count(t.DefeatSparkCount) || t.ParticleLifeFrames is < 1 or > 120 ||
            t.ComboWindowFrames is < 0 or > 600 || t.ComboPitchSteps is < 0 or > 12 ||
            !InRange(t.ComboPitchSemitones, 0, 12) || !InRange(t.PitchVariationPercent, 0, 30) ||
            !InRange(t.CatchLayerVolume, 0, 1) || !InRange(t.ShieldLayerVolume, 0, 1) ||
            !InRange(t.DefeatLayerVolume, 0, 1) || !Duration(t.CrusherShakeFrames) ||
            !InRange(t.CrusherShakePixels, 0, 12) || !Count(t.CrusherDustPerSide) ||
            !InRange(t.CrusherWarningVolume, 0, 1) || !InRange(t.CrusherSlamVolume, 0, 1))
            throw new InvalidDataException("An effect setting is out of range.");
        return t;
    }

    private static bool Duration(int frames) => frames is >= 0 and <= 120;
    private static bool Count(int count) => count is >= 0 and <= 32;
    private static bool InRange(float value, float min, float max) => value >= min && value <= max;

    private static GameFeelTuning Load()
    {
        const string name = "gamefeel.json";
        try
        {
            return Read(ConfigFile.PathFor(name));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            Console.Error.WriteLine($"Using default game feel settings: {failure.Message}");
            return new GameFeelTuning();
        }
    }
}
