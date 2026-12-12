using System.Text.Json.Serialization;

using Tower.Simulation;

namespace Tower.Session.Configuration;

// Bind required network profile constructor parameters. Gameplay tuning uses
// its property initializer defaults when older config files omit fields.
[JsonSourceGenerationOptions(
    GenerationMode = JsonSourceGenerationMode.Metadata,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(NetworkProfile.Configuration))]
[JsonSerializable(typeof(PlayerTuning))]
[JsonSerializable(typeof(ArrowTuning))]
[JsonSerializable(typeof(PeltastTuning))]
[JsonSerializable(typeof(ChakramTuning))]
[JsonSerializable(typeof(TileTuning))]
[JsonSerializable(typeof(GameplayConfiguration.EnemySettings))]
[JsonSerializable(typeof(GameplayConfiguration.GameplayFingerprint))]
internal sealed partial class ConfigJson : JsonSerializerContext
{
}
