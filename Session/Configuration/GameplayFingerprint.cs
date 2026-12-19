using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Tower.Simulation;

namespace Tower.Session.Configuration;

// Property order and historical names are part of the match and recording format.
// Leave optional features null for recordings made before those features existed.
internal sealed record GameplayFingerprint(int StateVersion, int Width, int Height,
    [property: JsonPropertyOrder(1)] GameplayTuning Tuning)
{
    public bool? BellEyeTracksEachPulse { get; init; }
    public bool? BellEyeTracksLastInRangePosition { get; init; }
    public bool? BellEyeTracksContinuousRoute { get; init; }
    public bool? DashCancelShots { get; init; }
    public bool? WallJumpCancelsDash { get; init; }
    public bool? SlideJumpPriority { get; init; }
    public bool? WallJumpTapBoost { get; init; }
    public bool? DodgeJumpPriority { get; init; }
    public bool? UnshieldedPlayerSpawns { get; init; }
    public bool? ExpandedArrowContact { get; init; }
    public PeltastTuning Peltast { get; init; }
    public bool? SharedAimMovement { get; init; }
    public bool? PreserveSpearOnRespawn { get; init; }
    public CorpseRules CorpseRules { get; init; }
    public bool? PeltastOnlySpearDash { get; init; }
    public bool? PiercingSpears { get; init; }
    public ChakramTuning Chakram { get; init; }
    public bool? ChakramQuarters { get; init; }
    public BossTuning Boss { get; init; }
    public bool? SpearPriority { get; init; }

    private static readonly RespawnTuning defaultRespawn = new();
    private static readonly JsonTypeInfo<GameplayFingerprint> preBellEyeArmorJson = CreateFingerprintJson(beforeArmor: true);
    private static readonly JsonTypeInfo<GameplayFingerprint> fingerprintJson = CreateFingerprintJson(beforeArmor: false);

    internal static string Hash(GameplayFingerprint fields, bool beforeArmor = false)
    {
        if (fields.StateVersion >= 63) fields = fields with { Boss = fields.Tuning.Boss };
        var type = beforeArmor ? preBellEyeArmorJson : fingerprintJson;
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(fields, type)));
    }

    private static JsonTypeInfo<GameplayFingerprint> CreateFingerprintJson(bool beforeArmor)
    {
        // Fingerprints retain the original enemy key. Pre-armor replays also omit the eye recovery fields.
        var options = new JsonSerializerOptions
        {
            // Older fingerprints omit fields introduced later, including Fade and PerfectBlock.
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            TypeInfoResolver = ConfigJson.Default.WithAddedModifier(type =>
            {
                // Before v60 both weapons carried one. Keep that canonical representation.
                if (type.Type == typeof(PeltastTuning) || type.Type == typeof(ChakramTuning))
                    type.Properties.Single(p => p.Name == nameof(ChakramTuning.InventoryCapacity)).ShouldSerialize =
                        static (_, value) => (int)value != 1;
                // The original v58 rules baked these values into the simulation.
                // Only overrides change the bytes negotiated with peers.
                if (type.Type == typeof(PlayerTuning))
                    type.Properties.Single(p => p.Name == nameof(PlayerTuning.Respawn)).ShouldSerialize =
                        static (_, value) => (RespawnTuning)value != defaultRespawn;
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
}
