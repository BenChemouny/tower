using System;
using System.Buffers;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Tower.Session.Configuration;

internal static class ConfigFile
{
    public static string PathFor(string name)
    {
        string relative = Path.Combine("Config", name);
        return File.Exists(relative) ? relative : Path.Combine(AppContext.BaseDirectory, relative);
    }

    public static T Read<T>(string name, JsonTypeInfo<T> type, T defaults = null,
        ReadOnlySpan<string> existingMembersOnly = default) where T : class
    {
        string path = PathFor(name);
        string text = File.ReadAllText(path);
        var value = defaults == null
            ? JsonSerializer.Deserialize(text, type)
            : DeserializeWithDefaults(text, type, defaults, existingMembersOnly);
        return value ?? throw new InvalidDataException($"Expected a JSON object in {path}.");
    }

    // The .NET 10 source generator can assign zero or null to omitted init-only
    // properties. Supply the model's defaults explicitly before deserialization.
    internal static T DeserializeWithDefaults<T>(string text, JsonTypeInfo<T> type, T defaults,
        ReadOnlySpan<string> existingMembersOnly = default) where T : class
    {
        using var document = JsonDocument.Parse(text);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
            WriteWithDefaults(writer, document.RootElement, JsonSerializer.SerializeToElement(defaults, type), existingMembersOnly);
        return JsonSerializer.Deserialize(buffer.WrittenSpan, type);
    }

    private static void WriteWithDefaults(Utf8JsonWriter writer, JsonElement value, JsonElement defaults,
        ReadOnlySpan<string> existingMembersOnly = default)
    {
        if (value.ValueKind != JsonValueKind.Object || defaults.ValueKind != JsonValueKind.Object)
        {
            value.WriteTo(writer);
            return;
        }

        writer.WriteStartObject();
        foreach (var property in value.EnumerateObject())
        {
            writer.WritePropertyName(property.Name);
            if (defaults.TryGetProperty(property.Name, out var fallback))
                WriteWithDefaults(writer, property.Value, fallback);
            else
                property.Value.WriteTo(writer);
        }
        foreach (var property in defaults.EnumerateObject())
            if (!existingMembersOnly.Contains(property.Name) && !value.TryGetProperty(property.Name, out _))
                property.WriteTo(writer);
        writer.WriteEndObject();
    }
}
