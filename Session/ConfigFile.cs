using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tower;

internal static class ConfigFile
{
    private static readonly JsonSerializerOptions Json = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    public static string PathFor(string name)
    {
        string relative = Path.Combine("Config", name);
        return File.Exists(relative) ? relative : Path.Combine(AppContext.BaseDirectory, relative);
    }

    public static T Read<T>(string name) where T : class
    {
        string path = PathFor(name);
        return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json)
            ?? throw new InvalidDataException($"Expected a JSON object in {path}.");
    }
}
