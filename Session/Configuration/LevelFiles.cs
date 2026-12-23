using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

using Tower.Simulation;

namespace Tower.Session.Configuration;

internal enum TutorialKind { None, Basics, Bow, Peltast, Chakram }
internal enum ArenaBackdrop { CumulusBlue, CrescentDrift, LancetChapel }

internal sealed record LevelFile(string World, string Name, ArenaDefinition Arena, string Problem = null, bool InvalidPvP = false)
{
    public bool PvP => Arena?.PvP ?? InvalidPvP;
    public bool IsBossLevel => Arena?.IsBossLevel == true;
    public BossDirection Presentation { get; init; }
    public LightingScene Lighting { get; init; }
    public ArenaBackdrop? BackgroundOverride { get; init; }
    public ArenaBackdrop Background => BackgroundOverride ?? DefaultBackground;
    public ArenaBackdrop DefaultBackground => this switch
    {
        { PvP: true } => ArenaBackdrop.CrescentDrift,
        { World: "world1", Name: "world1-2" } => ArenaBackdrop.CrescentDrift,
        { World: "world2", Name: "world2-1" or "world2-2" } => ArenaBackdrop.LancetChapel,
        _ => ArenaBackdrop.CumulusBlue
    };

    public TutorialKind Tutorial => !PvP && World == LevelFiles.Tutorials ? LevelFiles.Lesson(Name) : TutorialKind.None;

    public string Mode => PvP ? "pvp" : "pve";
    public string Group => $"{Mode.ToUpperInvariant()} / {World}";
    public string Label => $"{Group} / {Name}";
}

internal static partial class LevelFiles
{
    private sealed record Layout(bool PvP, Piece[] Pieces,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? WavesEnabled = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ArenaBackdrop? Background = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LightingScene Lighting = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? Boss = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BossDirection Presentation = null);
    private sealed record Piece(ArenaPieceKind Kind, int X, int Y, int Width, int Height, int Travel = 0,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Wave = 0,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Flipped = false,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] CrusherTrigger Trigger = CrusherTrigger.Both,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int SpawnDelayTicks = 0,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? MountSlot = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LocalLight[] Lights = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] GroundStyle GroundStyle = default,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] BossMode Boss = default,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int BossLink = 0);
    [JsonSourceGenerationOptions(
        GenerationMode = JsonSourceGenerationMode.Metadata,
        PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = new[] { typeof(LevelPieceKindConverter), typeof(JsonStringEnumConverter<CrusherTrigger>), typeof(LevelBackdropConverter),
            typeof(JsonStringEnumConverter<BossMode>), typeof(JsonStringEnumConverter<CollectorShot>), typeof(JsonStringEnumConverter<HandAttack>), typeof(JsonStringEnumConverter<LeadHand>), typeof(JsonStringEnumConverter<GroundStyle>),
            typeof(JsonStringEnumConverter<BossOrder>), typeof(JsonStringEnumConverter<Easing>),
            typeof(JsonStringEnumConverter<Formation>), typeof(JsonStringEnumConverter<TargetPolicy>), typeof(JsonStringEnumConverter<InterruptRule>),
            typeof(JsonStringEnumConverter<ThresholdRule>), typeof(JsonStringEnumConverter<ShowTrack>),
            typeof(JsonStringEnumConverter<ShowCurve>), typeof(JsonStringEnumConverter<EntranceStyle>),
            typeof(JsonStringEnumConverter<BossMoment>) })]
    [JsonSerializable(typeof(BossTuning))]
    [JsonSerializable(typeof(Layout))]
    [JsonSerializable(typeof(Piece[]))]
    private sealed partial class LevelJson : JsonSerializerContext
    {
    }

    private sealed class LevelBackdropConverter : JsonConverter<ArenaBackdrop>
    {
        private static readonly JsonConverter<ArenaBackdrop> EnumConverter = (JsonConverter<ArenaBackdrop>)
            new JsonStringEnumConverter<ArenaBackdrop>().CreateConverter(typeof(ArenaBackdrop), new JsonSerializerOptions());

        private static readonly Dictionary<string, ArenaBackdrop> FormerNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["SwitchbackPass"] = ArenaBackdrop.CumulusBlue,
            ["TidebellReach"] = ArenaBackdrop.CrescentDrift,
            ["Cinderworks"] = ArenaBackdrop.LancetChapel,
            ["LanternCenote"] = ArenaBackdrop.LancetChapel,
            ["MeridianWatch"] = ArenaBackdrop.CrescentDrift
        };

        public override ArenaBackdrop Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String && FormerNames.TryGetValue(reader.GetString().Trim(), out var mapped))
                return mapped;
            var value = EnumConverter.Read(ref reader, type, options);
            // The previous converter also accepted numeric IDs. The first three still map directly.
            return (int)value switch
            {
                3 => ArenaBackdrop.LancetChapel,
                4 => ArenaBackdrop.CrescentDrift,
                _ => value
            };
        }

        public override void Write(Utf8JsonWriter writer, ArenaBackdrop value, JsonSerializerOptions options) =>
            EnumConverter.Write(writer, value, options);
    }

    // Level files use the current names. Match and replay hashes keep the historical wire spelling.
    private static readonly Dictionary<ArenaPieceKind, string> WireNames = new()
    {
        [ArenaPieceKind.SolidBlock] = "Solid", [ArenaPieceKind.OneWayPlatform] = "OneWay",
        [ArenaPieceKind.FallingPlatform] = "Falling", [ArenaPieceKind.BreakableBlock] = "Breakable",
        [ArenaPieceKind.HorizontalPlatform] = "MovingX", [ArenaPieceKind.VerticalPlatform] = "MovingY",
        [ArenaPieceKind.Feather] = "Wings", [ArenaPieceKind.Glass] = "MoonGlass",
        [ArenaPieceKind.Player1Spawn] = "Player1", [ArenaPieceKind.Player2Spawn] = "Player2",
        [ArenaPieceKind.Player3Spawn] = "Player3", [ArenaPieceKind.Player4Spawn] = "Player4",
        [ArenaPieceKind.FlyingEye] = "Flyer", [ArenaPieceKind.ArmorArcher] = "RedPavise"
    };

    private static readonly Dictionary<string, ArenaPieceKind> LegacyNames = WireNames
        .ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.OrdinalIgnoreCase);

    private class LevelPieceKindConverter : JsonConverter<ArenaPieceKind>
    {
        private static readonly JsonConverter<ArenaPieceKind> EnumConverter = (JsonConverter<ArenaPieceKind>)
            new JsonStringEnumConverter<ArenaPieceKind>().CreateConverter(typeof(ArenaPieceKind), new JsonSerializerOptions());

        public override ArenaPieceKind Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                string name = reader.GetString().Trim();
                if (string.Equals(name, "Flying5", StringComparison.OrdinalIgnoreCase))
                    return ArenaPieceKind.BellEye;
                if (LegacyNames.TryGetValue(name, out var kind))
                    return kind;
            }
            return EnumConverter.Read(ref reader, type, options);
        }

        public override void Write(Utf8JsonWriter writer, ArenaPieceKind value, JsonSerializerOptions options) =>
            EnumConverter.Write(writer, value, options);
    }

    private sealed class WireKindConverter : LevelPieceKindConverter
    {
        public override void Write(Utf8JsonWriter writer, ArenaPieceKind value, JsonSerializerOptions options)
        {
            if (WireNames.TryGetValue(value, out string name))
                writer.WriteStringValue(name);
            else
                base.Write(writer, value, options);
        }
    }

    // New families must not change the canonical JSON of an existing Bell arena.
    private static readonly LevelJson BossLevelJson = new(new JsonSerializerOptions(LevelJson.Default.Options)
        { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull });
    private static readonly LevelJson FingerprintJson = CreateFingerprintJson();

    private static LevelJson CreateFingerprintJson()
    {
        var options = new JsonSerializerOptions(LevelJson.Default.Options) { NewLine = "\r\n" };
        options.Converters.Insert(0, new WireKindConverter());
        return new LevelJson(options);
    }

    private static readonly string Root = Path.Combine(
        File.Exists(Path.Combine(Environment.CurrentDirectory, "Tower.sln"))
            ? Environment.CurrentDirectory : OperatingSystem.IsBrowser() ? "/Content" : AppContext.BaseDirectory,
        "Levels");

    public static string Encode(ArenaDefinition arena) => Encode(arena, LevelJson.Default);

    internal static ArenaDefinition LoadMovementLab() =>
        Decode(File.ReadAllText(Path.Combine(Root, "training", "movement-lab.json")));

    private static int LightOffset(int position, int origin, int size) =>
        (position - origin + size + size / 2) % size - size / 2;

    private static int LightPosition(int offset, int origin, int size) =>
        (origin + offset % size + size) % size;

    private static string Encode(ArenaDefinition arena, LevelJson json, ArenaBackdrop? background = null, LightingScene lighting = null,
        BossDirection presentation = null)
    {
        var data = new List<Piece>(arena.Pieces.Length);
        var attachments = lighting?.Lights?.Where(l => l.OwnerPiece.HasValue).ToLookup(l => l.OwnerPiece.Value);
        if (attachments?.Count > 0)
            lighting = lighting with { Lights = lighting.Lights.Where(l => !l.OwnerPiece.HasValue).ToArray() };
        for (int i = 0; i < arena.Pieces.Length; i++)
        {
            var piece = arena.Pieces[i];
            var bounds = piece.Bounds;
            if (json == FingerprintJson && piece.Kind == ArenaPieceKind.GateLantern) continue;
            var anchor = piece.StartBounds.Center;
            var lights = attachments?[i].Select(l => l with { X = LightOffset(l.X, anchor.X, CoopWorld.Width),
                Y = LightOffset(l.Y, anchor.Y, CoopWorld.Height) }).ToArray();
            data.Add(new Piece(piece.Kind, bounds.X, bounds.Y, bounds.Width, bounds.Height, piece.Travel, piece.Wave, piece.Flipped, piece.Trigger, piece.SpawnDelayTicks, piece.MountSlot,
                lights is { Length: > 0 } ? lights : null, json == FingerprintJson ? default : piece.GroundStyle, piece.Boss, piece.BossLink));
        }
        JsonElement? boss = arena.IsBossLevel
            ? JsonSerializer.SerializeToElement(BossConfiguration.Validate(arena.BossSettings), BossLevelJson.BossTuning)
            : null;
        return boss.HasValue || lighting != null || background.HasValue || arena.PvP || !arena.WavesEnabled
            ? JsonSerializer.Serialize(new Layout(arena.PvP, data.ToArray(), arena.WavesEnabled == !arena.PvP ? null : arena.WavesEnabled,
                background, lighting, boss, presentation), json.Layout)
            : JsonSerializer.Serialize(data.ToArray(), json.PieceArray);
    }

    public static ArenaDefinition Decode(string text, bool? pvp = null) => Decode(text, pvp, out _, out _, out _);

    private static ArenaDefinition Decode(string text, bool? pvp, out ArenaBackdrop? background, out LightingScene lighting,
        out BossDirection presentation)
    {
        var layout = text.AsSpan().TrimStart().StartsWith("{", StringComparison.Ordinal)
            ? JsonSerializer.Deserialize(text, LevelJson.Default.Layout)
            : new Layout(false, JsonSerializer.Deserialize(text, LevelJson.Default.PieceArray));
        background = layout?.Background;
        if (background is { } choice && !Enum.IsDefined(choice))
            throw new InvalidDataException("Unknown level background.");
        var pieces = layout?.Pieces;
        if (pieces == null || pieces.Any(p => p == null))
            throw new InvalidDataException("The level needs a list of pieces.");
        var authored = pieces.Select(p => new ArenaPiece(p.Kind, p.X, p.Y, p.Width, p.Height, p.Travel, p.Wave,
            p.Flipped, p.Trigger, p.SpawnDelayTicks) { MountSlot = p.MountSlot, GroundStyle = p.GroundStyle, Boss = p.Boss, BossLink = p.BossLink }).ToList();
        lighting = layout.Lighting;
        if (lighting?.Lights is { } lights && lights.Any(l => l?.Fixture == "GateLantern"))
        {
            var migrated = (LocalLight[])lights.Clone();
            for (int i = 0; i < lights.Length; i++)
            {
                var l = lights[i];
                if (l?.Fixture != "GateLantern") continue;
                migrated[i] = l with { Fixture = null, PlatformSlot = null, OwnerPiece = authored.Count };
                authored.Add(new ArenaPiece(ArenaPieceKind.GateLantern, l.X, l.Y, 1, 1) { MountSlot = l.PlatformSlot });
            }
            lighting = lighting with { Lights = migrated };
        }
        if (pieces.Any(p => p.Lights is { Length: > 0 }))
        {
            lighting ??= new LightingScene("#101020");
            var combined = new List<LocalLight>(lighting.Lights ?? []);
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i].Lights == null) continue;
                var anchor = authored[i].StartBounds.Center;
                foreach (var l in pieces[i].Lights)
                {
                    if (l == null || l.Fixture != null) throw new InvalidDataException("Invalid attached light.");
                    combined.Add(l with { OwnerPiece = i, X = LightPosition(l.X, anchor.X, CoopWorld.Width),
                        Y = LightPosition(l.Y, anchor.Y, CoopWorld.Height) });
                }
            }
            lighting = lighting with { Lights = combined.ToArray() };
        }
        var boss = layout.Boss is { } value
            ? BossConfiguration.Validate(ConfigFile.DeserializeWithDefaults(value.GetRawText(), LevelJson.Default.BossTuning,
                value.ValueKind == JsonValueKind.Object && value.TryGetProperty("collector", out _) ? CollectorSettings.Defaults() :
                value.ValueKind == JsonValueKind.Object && value.TryGetProperty("colossus", out var guardian) &&
                    guardian.ValueKind == JsonValueKind.Object && guardian.TryGetProperty("stroke", out _)
                    ? ColossusSettings.LegacyDefaults() : new BossTuning()))
            : null;
        presentation = boss != null ? layout.Presentation?.Validate() : null;
        var arena = new ArenaDefinition(authored, pvp ?? layout.PvP, layout.WavesEnabled, boss);
        lighting?.Validate(arena);
        return arena;
    }

    public static byte[] Fingerprint(ArenaDefinition arena) =>
        SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Encode(arena, FingerprintJson)));

    public const string Tutorials = "tutorials";
    internal static TutorialKind Lesson(string name) => name switch
    {
        "basics" => TutorialKind.Basics,
        "bow" => TutorialKind.Bow,
        "peltast" => TutorialKind.Peltast,
        "chakram" => TutorialKind.Chakram,
        _ => TutorialKind.None
    };

    public static LevelFile[] List(string root = null, bool includeStudies = false)
    {
        root ??= Root;
        var files = new Dictionary<string, LevelFile>(StringComparer.OrdinalIgnoreCase);
        ReadRoot(root, files);
        if (includeStudies)
        {
            ReadMode(Path.Combine(root, "training"), files, pvp: false, studies: true);
            ReadMode(Path.Combine(root, "studies"), files, pvp: false, studies: true);
        }
        return files.Values.OrderBy(f => f.PvP).ThenBy(f => IsStudyWorld(f.World))
            .ThenBy(f => f.World == Tutorials ? 0 : int.Parse(f.World.AsSpan(IsStudyWorld(f.World) ? "visuals_".Length : "world".Length)))
            .ThenBy(f => f.Tutorial == TutorialKind.None ? int.MaxValue : (int)f.Tutorial)
            .ThenBy(f => f.World == Tutorials || f.Name == f.World ? 0 : int.Parse(f.Name.AsSpan(f.World.Length + 1))).ToArray();
    }

    private static void ReadRoot(string root, Dictionary<string, LevelFile> files)
    {
        ReadMode(root, files, pvp: false);
        ReadMode(Path.Combine(root, "pve"), files, pvp: false);
        ReadMode(Path.Combine(root, "pvp"), files, pvp: true);
    }

    private static void ReadMode(string root, Dictionary<string, LevelFile> files, bool pvp, bool studies = false)
    {
        if (!Directory.Exists(root))
            return;
        foreach (string directory in Directory.GetDirectories(root))
        {
            string world = Path.GetFileName(directory);
            if (studies ? !IsStudyWorld(world) || StudyFolder(world) != Path.GetFileName(root) : !IsWorldName(world))
                continue;
            foreach (string path in Directory.GetFiles(directory, "*.json"))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                if (!IsLevelName(world, name))
                    continue;
                string key = $"{(pvp ? "pvp" : "pve")}/{world}/{name}";
                try
                {
                    var arena = Decode(File.ReadAllText(path), pvp, out var background, out var lighting, out var presentation);
                    files[key] = new LevelFile(world, name, arena) { BackgroundOverride = background, Lighting = lighting, Presentation = presentation };
                }
                catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or
                                                JsonException or ArgumentException or InvalidDataException)
                {
                    files[key] = new LevelFile(world, name, null, failure.Message, pvp);
                }
            }
        }
    }

    public static string Save(LevelFile file, string root = null)
    {
        file.Lighting?.Validate(file.Arena);
        bool study = !file.PvP && IsStudyWorld(file.World);
        if ((!study && !IsWorldName(file.World)) || !IsLevelName(file.World, file.Name))
            throw new ArgumentException("Use worldN/worldN-N for levels, visuals_N for visual studies, or a named room in tutorials.");
        string folder = Path.Combine(root ?? Root, study ? StudyFolder(file.World) : file.Mode, file.World);
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, file.Name + ".json");
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, Encode(file.Arena, LevelJson.Default, file.BackgroundOverride, file.Lighting,
                file.IsBossLevel ? file.Presentation?.Validate() : null));
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
        LocalSaveStore.Persist?.Invoke(path);
        return path;
    }

    private static bool IsWorldName(string name) =>
        name.StartsWith("world", StringComparison.Ordinal) && IsNumber(name.AsSpan(5));
    private static string StudyFolder(string world) => world == Tutorials ? "studies" : "training";
    public static bool IsStudyWorld(string name) => name == Tutorials ||
        name.StartsWith("visuals_", StringComparison.Ordinal) && IsNumber(name.AsSpan("visuals_".Length));
    private static bool IsLevelName(string world, string name) =>
        (world == Tutorials && Lesson(name) != TutorialKind.None) ||
        (name == world && IsStudyWorld(world)) ||
        name.StartsWith(world + "-", StringComparison.Ordinal) && IsNumber(name.AsSpan(world.Length + 1));
    private static bool IsNumber(ReadOnlySpan<char> number) =>
        int.TryParse(number, System.Globalization.NumberStyles.None, null, out int value) && value > 0;
}
