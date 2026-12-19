using System;
using System.Collections.Generic;

namespace Tower.Simulation;

public enum ArenaPieceKind { SolidBlock, OneWayPlatform, FallingPlatform, BreakableBlock, HorizontalPlatform, VerticalPlatform, JumpPad, Feather, Player1Spawn, Player2Spawn, Archer, FlyingEye, BellEye, Player3Spawn, Player4Spawn, Glass, Crusher, ArmorArcher, GateLantern, Barrier, Colossus, Collector }
// Presentation metadata on authored solids. Order matches the Aseprite atlas.
public enum GroundStyle { Kilnwall, Moonstone, BriarKeep, RoseWindow, Blackforge }
public enum CrusherTrigger { Both, Bodies, Arrows }

public readonly record struct ArenaPiece
{
    public ArenaPieceKind Kind { get; init; }
    public ArenaRect Bounds { get; init; }
    public int Travel { get; init; }
    public int Wave { get; init; }
    public bool Flipped { get; init; }
    public CrusherTrigger Trigger { get; init; }
    public int SpawnDelayTicks { get; init; }
    public GroundStyle GroundStyle { get; init; }
    public int BossLink { get; init; }
    public BossMode Boss { get; init; }
    public int? MountSlot { get; init; }
    public ArenaRect StartBounds => Flipped && ArenaDefinition.IsMoving(Kind) ?
        new ArenaRect(Bounds.X + (Kind == ArenaPieceKind.HorizontalPlatform ? Travel : 0),
            Bounds.Y + (Kind == ArenaPieceKind.VerticalPlatform ? Travel : 0), Bounds.Width, Bounds.Height) : Bounds;
    public int SpawnFacing => ArenaDefinition.DefaultSpawnFacing(ArenaDefinition.PlayerSpawnSlot(Kind)) * (Flipped ? -1 : 1);

    public ArenaPiece(ArenaPieceKind kind, int x, int y, int width, int height, int travel = 0, int wave = 0,
        bool flipped = false, CrusherTrigger trigger = CrusherTrigger.Both, int spawnDelayTicks = 0) =>
        (Kind, Bounds, Travel, Wave, Flipped, Trigger, SpawnDelayTicks) = (kind, new ArenaRect(x, y, width, height), travel, wave, flipped, trigger, spawnDelayTicks);
}

public sealed class ArenaDefinition
{
    public bool PvP { get; }
    public bool WavesEnabled { get; }
    public const int PieceCapacity = 1024;
    public const int DynamicCapacity = 16;
    private readonly ArenaPiece[] pieces, dynamic;
    private readonly int[] crushers;
    private readonly ArenaRect[] solids, oneWays, glassPane;
    private readonly ArenaPiece[] jumpPads, feathers, barriers;
    private readonly ArenaPoint[] spawns;
    private readonly int[] spawnFacings = new int[CoopWorld.PlayerCapacity];
    private readonly ArenaPiece[] enemies;
    public ReadOnlySpan<ArenaPiece> Enemies => enemies;
    public const int MaxBossLink = 99;
    private readonly int[] hands = new int[MaxBossLink + 1];
    private readonly int[] drops = new int[MaxBossLink + 1];
    internal int HandSlot(int link) => hands[link];
    internal int DropSlot(int link) => drops[link];
    public bool HasBossTerrain { get; }
    public BossTuning BossSettings { get; }
    public bool IsBossLevel => BossSettings != null;

    public const int MaxWaves = 16;
    public const int MaxSpawnDelayTicks = 3600;
    public int WaveCount { get; }
    public int PlayerSpawnCapacity { get; }
    public static int PlayerSpawnSlot(ArenaPieceKind kind) => kind switch
    {
        ArenaPieceKind.Player1Spawn => 0,
        ArenaPieceKind.Player2Spawn => 1,
        ArenaPieceKind.Player3Spawn => 2,
        ArenaPieceKind.Player4Spawn => 3,
        _ => -1
    };
    public static bool IsArcher(ArenaPieceKind kind) => kind is ArenaPieceKind.Archer or ArenaPieceKind.ArmorArcher;
    public static bool IsEnemySpawn(ArenaPieceKind kind) =>
        IsArcher(kind) || kind is ArenaPieceKind.FlyingEye or ArenaPieceKind.BellEye or ArenaPieceKind.Colossus or ArenaPieceKind.Collector;
    public static bool IsSpawn(ArenaPieceKind kind) => PlayerSpawnSlot(kind) >= 0 || IsEnemySpawn(kind);
    internal static int DefaultSpawnFacing(int playerSlot) => playerSlot is 1 or 3 ? -1 : 1;
    public static bool CanFlip(ArenaPieceKind kind) => IsMoving(kind) || IsSpawn(kind);
    public static bool IsWavePiece(ArenaPieceKind kind) =>
        IsEnemySpawn(kind) || kind is ArenaPieceKind.Feather or ArenaPieceKind.Barrier or ArenaPieceKind.JumpPad;
    public static bool IsMoving(ArenaPieceKind kind) => kind is ArenaPieceKind.HorizontalPlatform or ArenaPieceKind.VerticalPlatform;
    public static bool HasVerticalTravel(ArenaPieceKind kind) => kind is ArenaPieceKind.VerticalPlatform or ArenaPieceKind.Crusher;
    public static bool HasTravel(ArenaPieceKind kind) => kind == ArenaPieceKind.HorizontalPlatform || HasVerticalTravel(kind);
    public static bool IsDynamic(ArenaPieceKind kind) => HasTravel(kind) || kind is ArenaPieceKind.FallingPlatform or ArenaPieceKind.BreakableBlock;
    public static bool IsTerrain(ArenaPieceKind kind) =>
        kind is ArenaPieceKind.SolidBlock or ArenaPieceKind.OneWayPlatform or ArenaPieceKind.Glass || IsDynamic(kind);
    public static (int Width, int Height) EnemySpawnSize(ArenaPieceKind kind) => kind switch
    {
        ArenaPieceKind.Archer or ArenaPieceKind.ArmorArcher => (9, 18),
        ArenaPieceKind.FlyingEye => (12, 10),
        ArenaPieceKind.Collector => (CoopWorld.LanternWidth, CoopWorld.LanternHeight),
        ArenaPieceKind.Colossus => (40, 40),
        _ => (36, 30)
    };


    public ReadOnlySpan<ArenaPiece> Pieces => pieces;
    public ReadOnlySpan<ArenaPiece> Dynamic => dynamic;
    internal ReadOnlySpan<int> Crushers => crushers;
    public ReadOnlySpan<ArenaRect> Solids => solids;
    public ReadOnlySpan<ArenaRect> OneWays => oneWays;
    public ReadOnlySpan<ArenaRect> Glass => glassPane;
    public ReadOnlySpan<ArenaPiece> JumpPads => jumpPads;
    public ReadOnlySpan<ArenaPiece> Feathers => feathers;
    public ReadOnlySpan<ArenaPiece> Barriers => barriers;
    public ArenaPoint Spawn(int player) => spawns[player];
    public int SpawnFacing(int player) => spawnFacings[player] == 0 ? DefaultSpawnFacing(player) : spawnFacings[player];

    public ArenaDefinition(IEnumerable<ArenaPiece> source, bool pvp = false, bool? wavesEnabled = null, BossTuning bossSettings = null)
    {
        PvP = pvp;
        WavesEnabled = wavesEnabled ?? !pvp;
        BossSettings = bossSettings;
        if (IsBossLevel && (PvP || !WavesEnabled))
            throw new ArgumentException("Boss levels require a PvE arena with waves enabled.");
        var all = new List<ArenaPiece>(source);
        if (all.Count > PieceCapacity)
            throw new ArgumentException("An arena can contain at most 1024 pieces.");
        var solid = new List<ArenaRect>();
        var oneWay = new List<ArenaRect>();
        var glass = new List<ArenaRect>();
        var pads = new List<ArenaPiece>();
        var shields = new List<ArenaPiece>();
        var pickups = new List<ArenaPiece>();
        var moving = new List<ArenaPiece>();
        var crusherIndices = new List<int>();
        var enemySpawns = new List<ArenaPiece>();
        var enemyCounts = new int[MaxWaves];
        spawns = new ArenaPoint[CoopWorld.PlayerCapacity];
        var assigned = new bool[CoopWorld.PlayerCapacity];
        foreach (var piece in all)
        {
            var r = piece.Bounds;
            if (piece.Kind == ArenaPieceKind.Collector)
            {
                if (piece.Boss != BossMode.Collector || BossSettings?.Collector == null || piece.BossLink != 0 ||
                    enemySpawns.Exists(p => p.Wave == piece.Wave && p.Kind == ArenaPieceKind.Collector))
                    throw new ArgumentException("Use one unlinked Collector per wave with its own settings.");
            }
            else if (piece.Kind == ArenaPieceKind.Colossus)
            {
                if (piece.Boss != BossMode.Colossus || BossSettings?.Colossus == null ||
                    enemySpawns.Exists(p => p.Wave == piece.Wave && p.Kind == ArenaPieceKind.Colossus))
                    throw new ArgumentException("Use one Colossus per wave with its own hand settings.");
            }
            else if (!Enum.IsDefined(piece.Boss) || piece.Boss is BossMode.Colossus or BossMode.Collector ||
                piece.Boss != BossMode.Classic && piece.Kind != ArenaPieceKind.BellEye)
                throw new ArgumentException("Boss profile does not match the spawn.");
            if (!Enum.IsDefined(piece.GroundStyle) || piece.Kind != ArenaPieceKind.SolidBlock && piece.GroundStyle != default)
                throw new ArgumentException("Only solid ground supports a ground style.");
            if (piece.SpawnDelayTicks < 0 || piece.SpawnDelayTicks > MaxSpawnDelayTicks ||
                piece.SpawnDelayTicks != 0 && !IsEnemySpawn(piece.Kind))
                throw new ArgumentException("Enemy spawn delay must be between 0 and 60 seconds.");
            if (!Enum.IsDefined(typeof(ArenaPieceKind), piece.Kind) || r.X < 0 || r.Y < 0 ||
                r.Width <= 0 || r.Height <= 0 || r.Width > CoopWorld.Width || r.Height > CoopWorld.Height ||
                r.X > CoopWorld.Width - r.Width || r.Y > CoopWorld.Height - r.Height)
                throw new ArgumentException($"Arena pieces must be inside the {CoopWorld.Width}x{CoopWorld.Height} arena.");
            if (piece.Wave < 0 || piece.Wave >= MaxWaves || (piece.Wave != 0 && !IsWavePiece(piece.Kind)))
                throw new ArgumentException("Only enemies, pickups, and jump pads can be assigned to waves 1–16.");
            int travelLimit = piece.Kind == ArenaPieceKind.HorizontalPlatform ? CoopWorld.Width - r.Right :
                HasVerticalTravel(piece.Kind) ? CoopWorld.Height - r.Bottom : 0;
            if (piece.Travel < 0 || piece.Travel > travelLimit || (HasTravel(piece.Kind) && piece.Travel == 0))
                throw new ArgumentException("Moving platforms need a travel path inside the arena.");
            if (!Enum.IsDefined(typeof(CrusherTrigger), piece.Trigger) ||
                (piece.Trigger != CrusherTrigger.Both && piece.Kind != ArenaPieceKind.Crusher))
                throw new ArgumentException("Only crushers have configurable triggers.");
            if (piece.Flipped && !CanFlip(piece.Kind))
                throw new ArgumentException("Only moving platforms and spawn markers can be flipped.");
            if (IsWavePiece(piece.Kind) && (piece.Wave != 0 || IsEnemySpawn(piece.Kind)))
                WaveCount = Math.Max(WaveCount, piece.Wave + 1);

            switch (piece.Kind)
            {
                case ArenaPieceKind.GateLantern:
                    if (r.Width != 1 || r.Height != 1) throw new ArgumentException("A lantern needs a single anchor point.");
                    break;
                case ArenaPieceKind.SolidBlock: solid.Add(r); break;
                case ArenaPieceKind.OneWayPlatform: oneWay.Add(r); break;
                case ArenaPieceKind.Glass: glass.Add(r); break;
                case ArenaPieceKind.JumpPad: pads.Add(piece); break;
                case ArenaPieceKind.Barrier: shields.Add(piece); break;
                case ArenaPieceKind.Feather: pickups.Add(piece); break;
                case ArenaPieceKind.Player1Spawn:
                case ArenaPieceKind.Player2Spawn:
                case ArenaPieceKind.Player3Spawn:
                case ArenaPieceKind.Player4Spawn:
                    int slot = PlayerSpawnSlot(piece.Kind);
                    if (assigned[slot])
                        throw new ArgumentException("Place one spawn marker for each player.");
                    assigned[slot] = true;
                    spawns[slot] = new ArenaPoint(r.X, r.Y);
                    spawnFacings[slot] = piece.SpawnFacing;
                    break;
                case ArenaPieceKind.ArmorArcher:
                case ArenaPieceKind.Archer:
                case ArenaPieceKind.FlyingEye:
                case ArenaPieceKind.Collector:
                case ArenaPieceKind.Colossus:
                case ArenaPieceKind.BellEye:
                    if (r.Width != 1 || r.Height != 1)
                        throw new ArgumentException("Enemy spawn markers must be single points.");
                    if (++enemyCounts[piece.Wave] > CoopWorld.EnemyCapacity)
                        throw new ArgumentException($"Wave {piece.Wave + 1} supports up to {CoopWorld.EnemyCapacity} enemies.");
                    enemySpawns.Add(piece);
                    break;
                case ArenaPieceKind.Crusher:
                    crusherIndices.Add(moving.Count);
                    moving.Add(piece);
                    break;
                default: moving.Add(piece); break;
            }
        }
        if (IsBossLevel && !enemySpawns.Exists(p => p.Boss != BossMode.Classic))
            throw new ArgumentException("Place a boss in the level.");
        if (enemySpawns.Exists(p => p.Boss == BossMode.Bell) && BossSettings is { } bell)
        {
            if (bell.Toll.LastTollPercent >= bell.PhaseTwoPercent)
                throw new ArgumentException("Last Toll health must be below Pendulum health.");
            for (int players = 1; players <= 4; players++)
                if (bell.Party(players).Health < 3)
                    throw new ArgumentException("Bell Eye needs at least three HP to play all three phases.");
        }
        if (BossSettings?.Colossus is { } handsConfig && enemySpawns.Exists(p => p.Kind == ArenaPieceKind.Colossus))
        {
            bool InHome(ArenaRect r) =>
                handsConfig.HomeY < r.Bottom && handsConfig.HomeY + handsConfig.Height > r.Top &&
                (handsConfig.LeftX < r.Right && handsConfig.LeftX + handsConfig.Width > r.Left ||
                 handsConfig.RightX < r.Right && handsConfig.RightX + handsConfig.Width > r.Left);
            if (solid.Exists(InHome) || glass.Exists(InHome) || moving.Exists(p => InHome(p.StartBounds)))
                throw new ArgumentException("Keep the raised Colossus hands clear of solid terrain.");
        }
        // Stable authored link numbers resolve to one-based dynamic slots.
        var owners = new bool[MaxBossLink + 1];
        foreach (var p in all)
        {
            int link = p.BossLink;
            if (link < 0 || link > MaxBossLink || link == 0 && p.Boss == BossMode.Hand)
                throw new ArgumentException("Choose a valid link for the boss and its platform.");
            if (link == 0) continue;
            if (p.Boss == BossMode.Bell)
                throw new ArgumentException("Bell Eye swings from its own chains. Remove the platform link.");
            if (p.Boss != BossMode.Classic)
            {
                if (owners[link]) throw new ArgumentException($"Two bosses own link {link}.");
                owners[link] = true;
            }
            else if (p.Kind is not (ArenaPieceKind.VerticalPlatform or ArenaPieceKind.FallingPlatform))
                throw new ArgumentException("Only a trial boss, hand, vertical or falling platform can use a boss link.");
        }
        for (int i = 0; i < moving.Count; i++)
        {
            int link = moving[i].BossLink;
            if (link == 0) continue;
            if (!owners[link]) throw new ArgumentException($"Link {link} has no boss.");
            var slots = moving[i].Kind == ArenaPieceKind.VerticalPlatform ? hands : drops;
            if (slots[link] != 0) throw new ArgumentException($"Duplicate platform role for boss link {link}.");
            slots[link] = i + 1;
            HasBossTerrain = true;
        }
        foreach (var p in enemySpawns)
            if (p.Boss == BossMode.Colossus && p.BossLink != 0 && hands[p.BossLink] != 0)
                throw new ArgumentException("Colossus hands are intrinsic. Only a falling bridge may be linked.");
            else if (p.BossLink != 0 && hands[p.BossLink] == 0 && (p.Boss == BossMode.Hand || drops[p.BossLink] == 0))
                throw new ArgumentException($"Link {p.BossLink} needs a matching platform.");
        foreach (var p in all)
            if (p.MountSlot is int slot && (p.Kind != ArenaPieceKind.GateLantern || slot < 0 || slot >= moving.Count))
                throw new ArgumentException("Invalid lantern platform mount.");
        if (!assigned[0] || !assigned[1])
            throw new ArgumentException($"Missing player start P{(assigned[0] ? 2 : 1)}. Place the marker before continuing.");
        if (moving.Count > DynamicCapacity)
            throw new ArgumentException($"Use at most {DynamicCapacity} falling, breakable, and moving platforms.");
        bool OverlapsAssigned(ArenaPoint point, int except)
        {
            for (int i = 0; i < spawns.Length; i++)
            {
                int dx = Math.Abs(point.X - spawns[i].X);
                if (i != except && assigned[i] && Math.Min(dx, CoopWorld.Width - dx) < 9 &&
                    Math.Abs(point.Y - spawns[i].Y) < 18)
                    return true;
            }
            return false;
        }

        for (int i = 0; i < spawns.Length; i++)
        {
            if (!assigned[i])
                continue;
            if (OverlapsAssigned(spawns[i], i))
                throw new ArgumentException("Separate the player spawn markers.");
            foreach (var r in solid)
                CheckSpawn(spawns[i], r);
            foreach (var r in glass)
                CheckSpawn(spawns[i], r);
            foreach (var piece in moving)
                CheckSpawn(spawns[i], piece.StartBounds);
        }
        // Legacy layouts supply two markers. Find deterministic free starts for extra players.
        for (int slot = 2; slot < spawns.Length; slot++)
            if (!assigned[slot])
            {
                bool found = false;
                for (int y = 30; y < CoopWorld.Height && !found; y += 10)
                    for (int x = 15; x < CoopWorld.Width; x += 10)
                    {
                        var point = new ArenaPoint(x, y);
                        if (OverlapsAssigned(point, slot) || solid.Exists(r => SpawnOverlaps(point, r, 9, 18)) ||
                            glass.Exists(r => SpawnOverlaps(point, r, 9, 18)) ||
                            moving.Exists(p => SpawnOverlaps(point, p.StartBounds, 9, 18)) ||
                            WavesEnabled && enemySpawns.Exists(p => EnemyOverlaps(point, p)))
                            continue;
                        spawns[slot] = point;
                        assigned[slot] = found = true;
                        break;
                    }
            }
        PlayerSpawnCapacity = assigned[2] ? (assigned[3] ? 4 : 3) : 2;
        for (int wave = 0; WavesEnabled && wave < WaveCount; wave++)
            if (enemyCounts[wave] == 0)
                throw new ArgumentException($"Wave {wave + 1} needs at least one enemy.");
        foreach (var enemy in enemySpawns)
        {
            var point = new ArenaPoint(enemy.Bounds.X, enemy.Bounds.Y);
            var (width, height) = EnemySpawnSize(enemy.Kind);
            foreach (var r in solid)
                CheckSpawn(point, r, width, height, enemy);
            foreach (var r in glass)
                CheckSpawn(point, r, width, height, enemy);
            foreach (var piece in moving)
                CheckSpawn(point, piece.StartBounds, width, height, enemy);
        }
        enemies = enemySpawns.ToArray();
        pieces = all.ToArray();
        solids = solid.ToArray();
        oneWays = oneWay.ToArray();
        glassPane = glass.ToArray();
        jumpPads = pads.ToArray();
        feathers = pickups.ToArray();
        barriers = shields.ToArray();
        dynamic = moving.ToArray();
        crushers = crusherIndices.ToArray();
    }

    private static bool EnemyOverlaps(ArenaPoint point, ArenaPiece enemy)
    {
        var (width, height) = EnemySpawnSize(enemy.Kind);
        var r = enemy.Bounds;
        return SpawnOverlaps(point, new ArenaRect(r.X - width / 2, r.Y - height, width, height), 9, 18);
    }

    internal static bool SpawnOverlaps(ArenaPoint p, ArenaRect r, int width, int height)
    {
        for (int wrap = -CoopWorld.Width; wrap <= CoopWorld.Width; wrap += CoopWorld.Width)
            if (2 * (p.X + wrap - r.Left) + width > 0 && 2 * (p.X + wrap - r.Right) - width < 0 &&
                p.Y > r.Top && p.Y - height < r.Bottom)
                return true;
        return false;
    }

    private static void CheckSpawn(ArenaPoint p, ArenaRect r, int width = 8, int height = 18, ArenaPiece? enemy = null)
    {
        if (SpawnOverlaps(p, r, width, height))
            throw new ArgumentException(enemy is { } spawn
                ? $"{spawn.Kind} in wave {spawn.Wave + 1} at ({p.X}, {p.Y}) intersects terrain. Move the spawn."
                : $"Player start at ({p.X}, {p.Y}) intersects terrain. Keep the space above its feet clear.");
    }

    public static ArenaDefinition Default { get; } = new ArenaDefinition(new ArenaPiece[]
    {
        new(ArenaPieceKind.Player1Spawn, 60, 100, 1, 1), new(ArenaPieceKind.Player2Spawn, 122, 100, 1, 1),
        new(ArenaPieceKind.SolidBlock, 0, 60, 40, 10), new(ArenaPieceKind.SolidBlock, 100, 50, 40, 10),
        new(ArenaPieceKind.SolidBlock, 180, 60, 60, 10), new(ArenaPieceKind.SolidBlock, 280, 50, 50, 10),
        new(ArenaPieceKind.SolidBlock, 370, 60, 50, 10), new(ArenaPieceKind.SolidBlock, 0, 120, 40, 10),
        new(ArenaPieceKind.SolidBlock, 90, 100, 50, 10), new(ArenaPieceKind.SolidBlock, 250, 100, 100, 10),
        new(ArenaPieceKind.SolidBlock, 370, 120, 50, 10), new(ArenaPieceKind.SolidBlock, 180, 130, 60, 10),
        new(ArenaPieceKind.SolidBlock, 30, 180, 70, 10), new(ArenaPieceKind.SolidBlock, 120, 160, 40, 10),
        new(ArenaPieceKind.SolidBlock, 250, 160, 50, 10), new(ArenaPieceKind.SolidBlock, 320, 180, 70, 10),
        new(ArenaPieceKind.OneWayPlatform, 180, 210, 60, 10), new(ArenaPieceKind.JumpPad, 318, 97, 20, 3),
        new(ArenaPieceKind.FallingPlatform, 40, 100, 30, 10), new(ArenaPieceKind.BreakableBlock, 150, 80, 10, 30),
        new(ArenaPieceKind.HorizontalPlatform, 50, 146, 20, 10, 32), new(ArenaPieceKind.VerticalPlatform, 200, 150, 20, 10, 40)
    });
}
