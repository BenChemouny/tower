using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tower;

internal sealed record LevelFile(string World, string Name, ArenaDefinition Arena, string Problem = null, bool InvalidPvP = false)
{
    public bool PvP => Arena?.PvP ?? InvalidPvP;
    public string Mode => PvP ? "pvp" : "pve";
    public string Group => $"{Mode.ToUpperInvariant()} / {World}";
    public string Label => $"{Group} / {Name}";
}

internal static class LevelFiles
{
    private sealed record Layout(bool PvP, Piece[] Pieces,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? WavesEnabled = null);
    private sealed record Piece(ArenaPieceKind Kind, int X, int Y, int Width, int Height, int Travel = 0,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Wave = 0,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Flipped = false);
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string UserRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tower", "Levels");

    public static string Encode(ArenaDefinition arena)
    {
        var data = new Piece[arena.Pieces.Length];
        for (int i = 0; i < data.Length; i++)
        {
            var piece = arena.Pieces[i];
            var bounds = piece.Bounds;
            data[i] = new Piece(piece.Kind, bounds.X, bounds.Y, bounds.Width, bounds.Height, piece.Travel, piece.Wave, piece.Flipped);
        }
        return arena.PvP || !arena.WavesEnabled
            ? JsonSerializer.Serialize(new Layout(arena.PvP, data, arena.WavesEnabled == !arena.PvP ? null : arena.WavesEnabled), Json)
            : JsonSerializer.Serialize(data, Json);
    }

    public static ArenaDefinition Decode(string text, bool? pvp = null)
    {
        var layout = text.AsSpan().TrimStart().StartsWith("{", StringComparison.Ordinal)
            ? JsonSerializer.Deserialize<Layout>(text, Json)
            : new Layout(false, JsonSerializer.Deserialize<Piece[]>(text, Json));
        var pieces = layout?.Pieces;
        if (pieces == null || pieces.Any(p => p == null))
            throw new InvalidDataException("The level needs a list of pieces.");
        return new ArenaDefinition(pieces.Select(p => new ArenaPiece(p.Kind, p.X, p.Y, p.Width, p.Height, p.Travel, p.Wave, p.Flipped)),
            pvp ?? layout.PvP, layout.WavesEnabled);
    }

    public static byte[] Fingerprint(ArenaDefinition arena) =>
        SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Encode(arena)));

    public static LevelFile[] List(string userRoot = null)
    {
        var files = new Dictionary<string, LevelFile>(StringComparer.OrdinalIgnoreCase);
        ReadRoot(Path.Combine(AppContext.BaseDirectory, "Levels"), files);
        ReadRoot(userRoot ?? UserRoot, files);
        if (files.Count == 0)
            files.Add("world1/world1-1", new LevelFile("world1", "world1-1", ArenaDefinition.Default));
        return files.Values.OrderBy(f => f.PvP).ThenBy(f => int.Parse(f.World.AsSpan(5)))
            .ThenBy(f => int.Parse(f.Name.AsSpan(f.World.Length + 1))).ToArray();
    }

    private static void ReadRoot(string root, Dictionary<string, LevelFile> files)
    {
        ReadMode(root, files, pvp: false);
        ReadMode(Path.Combine(root, "pve"), files, pvp: false);
        ReadMode(Path.Combine(root, "pvp"), files, pvp: true);
    }

    private static void ReadMode(string root, Dictionary<string, LevelFile> files, bool pvp)
    {
        if (!Directory.Exists(root))
            return;
        foreach (string directory in Directory.GetDirectories(root))
        {
            string world = Path.GetFileName(directory);
            if (!IsWorldName(world))
                continue;
            foreach (string path in Directory.GetFiles(directory, "*.json"))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                if (!IsLevelName(world, name))
                    continue;
                string key = $"{(pvp ? "pvp" : "pve")}/{world}/{name}";
                try
                {
                    files[key] = new LevelFile(world, name, Decode(File.ReadAllText(path), pvp));
                }
                catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or
                                                JsonException or ArgumentException or InvalidDataException)
                {
                    files[key] = new LevelFile(world, name, null, failure.Message, pvp);
                }
            }
        }
    }

    public static string Save(LevelFile file, string userRoot = null)
    {
        if (!IsWorldName(file.World) || !IsLevelName(file.World, file.Name))
            throw new ArgumentException("Use worldN/worldN-N for level names.");
        string folder = Path.Combine(userRoot ?? UserRoot, file.Mode, file.World);
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, file.Name + ".json");
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, Encode(file.Arena));
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
        return path;
    }

    private static bool IsWorldName(string name) =>
        name.StartsWith("world", StringComparison.Ordinal) && IsNumber(name.AsSpan(5));
    private static bool IsLevelName(string world, string name) =>
        name.StartsWith(world + "-", StringComparison.Ordinal) && IsNumber(name.AsSpan(world.Length + 1));
    private static bool IsNumber(ReadOnlySpan<char> number) =>
        int.TryParse(number, System.Globalization.NumberStyles.None, null, out int value) && value > 0;
}
