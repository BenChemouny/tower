using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tower.Session.Configuration;

namespace Tower.Presentation;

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

    public int CatchHoldFrames { get; init; } = 3;
    public int ClashHoldFrames { get; init; } = 3;
    public int DefeatHoldFrames { get; init; } = 5;
    public int PerfectBlockFlashFrames { get; init; } = 4;
    public int PerfectBlockHoldFrames { get; init; } = 3;
    public float PerfectBlockShakePixels { get; init; } = 2;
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
    public int ContactShadowReachPixels { get; init; } = 24;
    public float ContactShadowIntensity { get; init; } = .75f;
    public int DustCount { get; init; } = 5;
    public int JumpDustCount { get; init; } = 3;
    public int WallJumpDustCount { get; init; } = 3;
    public int CatchSparkCount { get; init; } = 5;
    public int ClashSparksPerDirection { get; init; } = 5;
    public int ShieldSparkCount { get; init; } = 7;
    public int DefeatSparkCount { get; init; } = 10;
    public int ParticleLifeFrames { get; init; } = 10;
    public int ComboWindowFrames { get; init; } = 45;
    public int ComboPitchSteps { get; init; } = 3;
    public float ComboPitchSemitones { get; init; } = 2;
    public float PitchVariationPercent { get; init; } = 7;
    public float CatchLayerVolume { get; init; } = .10f;
    // Accepted for older gamefeel.json files. Arcade blocks use a single clip.
    public float ShieldLayerVolume { get; init; } = .09f;
    public float DefeatLayerVolume { get; init; } = .10f;
    public int CrusherShakeFrames { get; init; } = 7;
    public float CrusherShakePixels { get; init; } = 2;
    public int CrusherDustPerSide { get; init; } = 4;
    public float CrusherWarningVolume { get; init; } = .22f;
    public float CrusherSlamVolume { get; init; } = .36f;

    public static GameFeelTuning Read(string path)
    {
        var t = ConfigFile.DeserializeWithDefaults(File.ReadAllText(path), GameFeelJson.Default.GameFeelTuning, new GameFeelTuning());
        if (t == null || t.DashTrail is not { Valid: true } || !Duration(t.CatchHoldFrames) || !Duration(t.ClashHoldFrames) ||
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
