using System;
using System.Collections.Generic;

namespace Tower.Simulation;

public enum ArenaPieceKind { Solid, OneWay, Falling, Breakable, MovingX, MovingY, JumpPad, Wings, Player1, Player2, Archer, Flyer, BellEye, Player3, Player4, MoonGlass, Crusher }
public enum CrusherTrigger { Both, Bodies, Arrows }

public readonly struct ArenaPiece
{
    public ArenaPieceKind Kind { get; }
    public ArenaRect Bounds { get; }
    public int Travel { get; }
    public int Wave { get; }
    public bool Flipped { get; }
    public CrusherTrigger Trigger { get; }
    public ArenaRect StartBounds => Flipped && ArenaDefinition.IsMoving(Kind) ?
        new ArenaRect(Bounds.X + (Kind == ArenaPieceKind.MovingX ? Travel : 0),
            Bounds.Y + (Kind == ArenaPieceKind.MovingY ? Travel : 0), Bounds.Width, Bounds.Height) : Bounds;
    public int SpawnFacing => ArenaDefinition.DefaultSpawnFacing(ArenaDefinition.PlayerSpawnSlot(Kind)) * (Flipped ? -1 : 1);

    public ArenaPiece(ArenaPieceKind kind, int x, int y, int width, int height, int travel = 0, int wave = 0,
        bool flipped = false, CrusherTrigger trigger = CrusherTrigger.Both) =>
        (Kind, Bounds, Travel, Wave, Flipped, Trigger) = (kind, new ArenaRect(x, y, width, height), travel, wave, flipped, trigger);
}

public sealed class ArenaDefinition
{
    public bool PvP { get; }
    public bool WavesEnabled { get; }
    public const int PieceCapacity = 1024;
    public const int DynamicCapacity = 16;
    private readonly ArenaPiece[] pieces, dynamic;
    private readonly int[] crushers;
    private readonly ArenaRect[] solids, oneWays, moonGlass;
    private readonly ArenaPiece[] jumpPads, wings;
    private readonly ArenaPoint[] spawns;
    private readonly int[] spawnFacings = new int[CoopWorld.PlayerCapacity];
    private readonly ArenaPiece[] enemies;
    public ReadOnlySpan<ArenaPiece> Enemies => enemies;
    public const int MaxWaves = 16;
    public int WaveCount { get; }
    public int PlayerSpawnCapacity { get; }
    public static int PlayerSpawnSlot(ArenaPieceKind kind) => kind switch
    {
        ArenaPieceKind.Player1 => 0,
        ArenaPieceKind.Player2 => 1,
        ArenaPieceKind.Player3 => 2,
        ArenaPieceKind.Player4 => 3,
        _ => -1
    };
    public static bool IsEnemySpawn(ArenaPieceKind kind) =>
        kind is ArenaPieceKind.Archer or ArenaPieceKind.Flyer or ArenaPieceKind.BellEye;
    public static bool IsSpawn(ArenaPieceKind kind) => PlayerSpawnSlot(kind) >= 0 || IsEnemySpawn(kind);
    internal static int DefaultSpawnFacing(int playerSlot) => playerSlot is 1 or 3 ? -1 : 1;
    public static bool CanFlip(ArenaPieceKind kind) => IsMoving(kind) || IsSpawn(kind);
    public static bool IsWavePiece(ArenaPieceKind kind) =>
        IsEnemySpawn(kind) || kind is ArenaPieceKind.Wings or ArenaPieceKind.JumpPad;
    public static bool IsMoving(ArenaPieceKind kind) => kind is ArenaPieceKind.MovingX or ArenaPieceKind.MovingY;
    public static bool HasVerticalTravel(ArenaPieceKind kind) => kind is ArenaPieceKind.MovingY or ArenaPieceKind.Crusher;
    public static bool HasTravel(ArenaPieceKind kind) => kind == ArenaPieceKind.MovingX || HasVerticalTravel(kind);
    public static bool IsDynamic(ArenaPieceKind kind) => HasTravel(kind) || kind is ArenaPieceKind.Falling or ArenaPieceKind.Breakable;
    public static bool IsTerrain(ArenaPieceKind kind) =>
        kind is ArenaPieceKind.Solid or ArenaPieceKind.OneWay or ArenaPieceKind.MoonGlass || IsDynamic(kind);
    public static (int Width, int Height) EnemySpawnSize(ArenaPieceKind kind) => kind switch
    {
        ArenaPieceKind.Archer => (9, 18),
        ArenaPieceKind.Flyer => (12, 10),
        _ => (36, 30)
    };


    public ReadOnlySpan<ArenaPiece> Pieces => pieces;
    public ReadOnlySpan<ArenaPiece> Dynamic => dynamic;
    internal ReadOnlySpan<int> Crushers => crushers;
    public ReadOnlySpan<ArenaRect> Solids => solids;
    public ReadOnlySpan<ArenaRect> OneWays => oneWays;
    public ReadOnlySpan<ArenaRect> MoonGlass => moonGlass;
    public ReadOnlySpan<ArenaPiece> JumpPads => jumpPads;
    public ReadOnlySpan<ArenaPiece> Wings => wings;
    public ArenaPoint Spawn(int player) => spawns[player];
    public int SpawnFacing(int player) => spawnFacings[player] == 0 ? DefaultSpawnFacing(player) : spawnFacings[player];

    public ArenaDefinition(IEnumerable<ArenaPiece> source, bool pvp = false, bool? wavesEnabled = null)
    {
        PvP = pvp;
        WavesEnabled = wavesEnabled ?? !pvp;
        var all = new List<ArenaPiece>(source);
        if (all.Count > PieceCapacity)
            throw new ArgumentException("An arena can contain at most 1024 pieces.");
        var solid = new List<ArenaRect>();
        var oneWay = new List<ArenaRect>();
        var glass = new List<ArenaRect>();
        var pads = new List<ArenaPiece>();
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
            if (!Enum.IsDefined(typeof(ArenaPieceKind), piece.Kind) || r.X < 0 || r.Y < 0 ||
                r.Width <= 0 || r.Height <= 0 || r.Width > CoopWorld.Width || r.Height > CoopWorld.Height ||
                r.X > CoopWorld.Width - r.Width || r.Y > CoopWorld.Height - r.Height)
                throw new ArgumentException($"Arena pieces must be inside the {CoopWorld.Width}x{CoopWorld.Height} arena.");
            if (piece.Wave < 0 || piece.Wave >= MaxWaves || (piece.Wave != 0 && !IsWavePiece(piece.Kind)))
                throw new ArgumentException("Only enemies, feathers, and jump pads can be assigned to waves 1–16.");
            int travelLimit = piece.Kind == ArenaPieceKind.MovingX ? CoopWorld.Width - r.Right :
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
                case ArenaPieceKind.Solid: solid.Add(r); break;
                case ArenaPieceKind.OneWay: oneWay.Add(r); break;
                case ArenaPieceKind.MoonGlass: glass.Add(r); break;
                case ArenaPieceKind.JumpPad: pads.Add(piece); break;
                case ArenaPieceKind.Wings: pickups.Add(piece); break;
                case ArenaPieceKind.Player1:
                case ArenaPieceKind.Player2:
                case ArenaPieceKind.Player3:
                case ArenaPieceKind.Player4:
                    int slot = PlayerSpawnSlot(piece.Kind);
                    if (assigned[slot])
                        throw new ArgumentException("Place one spawn marker for each player.");
                    assigned[slot] = true;
                    spawns[slot] = new ArenaPoint(r.X, r.Y);
                    spawnFacings[slot] = piece.SpawnFacing;
                    break;
                case ArenaPieceKind.Archer:
                case ArenaPieceKind.Flyer:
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
        if (!assigned[0] || !assigned[1])
            throw new ArgumentException("Place one spawn marker for each player.");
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
                CheckSpawn(point, r, width, height);
            foreach (var r in glass)
                CheckSpawn(point, r, width, height);
            foreach (var piece in moving)
                CheckSpawn(point, piece.StartBounds, width, height);
        }
        enemies = enemySpawns.ToArray();
        pieces = all.ToArray();
        solids = solid.ToArray();
        oneWays = oneWay.ToArray();
        moonGlass = glass.ToArray();
        jumpPads = pads.ToArray();
        wings = pickups.ToArray();
        dynamic = moving.ToArray();
        crushers = crusherIndices.ToArray();
    }

    private static bool EnemyOverlaps(ArenaPoint point, ArenaPiece enemy)
    {
        var (width, height) = EnemySpawnSize(enemy.Kind);
        var r = enemy.Bounds;
        return SpawnOverlaps(point, new ArenaRect(r.X - width / 2, r.Y - height, width, height), 9, 18);
    }

    private static bool SpawnOverlaps(ArenaPoint p, ArenaRect r, int width, int height)
    {
        for (int wrap = -CoopWorld.Width; wrap <= CoopWorld.Width; wrap += CoopWorld.Width)
            if (2 * (p.X + wrap - r.Left) + width > 0 && 2 * (p.X + wrap - r.Right) - width < 0 &&
                p.Y > r.Top && p.Y - height < r.Bottom)
                return true;
        return false;
    }

    private static void CheckSpawn(ArenaPoint p, ArenaRect r, int width = 8, int height = 18)
    {
        if (SpawnOverlaps(p, r, width, height))
            throw new ArgumentException("Spawn markers must have room above their feet.");
    }

    public static ArenaDefinition Default { get; } = new ArenaDefinition(new ArenaPiece[]
    {
        new(ArenaPieceKind.Player1, 60, 100, 1, 1), new(ArenaPieceKind.Player2, 122, 100, 1, 1),
        new(ArenaPieceKind.Solid, 0, 60, 40, 10), new(ArenaPieceKind.Solid, 100, 50, 40, 10),
        new(ArenaPieceKind.Solid, 180, 60, 60, 10), new(ArenaPieceKind.Solid, 280, 50, 50, 10),
        new(ArenaPieceKind.Solid, 370, 60, 50, 10), new(ArenaPieceKind.Solid, 0, 120, 40, 10),
        new(ArenaPieceKind.Solid, 90, 100, 50, 10), new(ArenaPieceKind.Solid, 250, 100, 100, 10),
        new(ArenaPieceKind.Solid, 370, 120, 50, 10), new(ArenaPieceKind.Solid, 180, 130, 60, 10),
        new(ArenaPieceKind.Solid, 30, 180, 70, 10), new(ArenaPieceKind.Solid, 120, 160, 40, 10),
        new(ArenaPieceKind.Solid, 250, 160, 50, 10), new(ArenaPieceKind.Solid, 320, 180, 70, 10),
        new(ArenaPieceKind.OneWay, 180, 210, 60, 10), new(ArenaPieceKind.JumpPad, 318, 97, 20, 3),
        new(ArenaPieceKind.Falling, 40, 100, 30, 10), new(ArenaPieceKind.Breakable, 150, 80, 10, 30),
        new(ArenaPieceKind.MovingX, 50, 146, 20, 10, 32), new(ArenaPieceKind.MovingY, 200, 150, 20, 10, 40)
    });
}
