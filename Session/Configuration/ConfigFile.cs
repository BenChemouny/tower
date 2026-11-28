using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Tower.Session.Configuration;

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

    public static T Read<T>(string name, JsonTypeInfo<T> type = null) where T : class
    {
        string path = PathFor(name);
        string text = File.ReadAllText(path);
        var value = type == null ? JsonSerializer.Deserialize<T>(text, Json) : JsonSerializer.Deserialize(text, type);
        return value ?? throw new InvalidDataException($"Expected a JSON object in {path}.");
    }
}
