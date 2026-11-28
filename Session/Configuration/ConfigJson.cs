using System.Text.Json.Serialization;
namespace Tower.Session.Configuration;

// Bind required network profile constructor parameters. Gameplay tuning uses
// its property initializer defaults when older config files omit fields.
[JsonSourceGenerationOptions(
    GenerationMode = JsonSourceGenerationMode.Metadata,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(NetworkProfile.Configuration))]
internal sealed partial class ConfigJson : JsonSerializerContext
{
}
