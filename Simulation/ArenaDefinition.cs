using System;
using System.Collections.Generic;

namespace Tower;

public enum ArenaPieceKind { Solid, OneWay, Falling, Breakable, MovingX, MovingY, JumpPad, Wings, Player1, Player2, Archer, Flyer, Flying5 }

public readonly struct ArenaPiece
{
    public ArenaPieceKind Kind { get; }
    public ArenaRect Bounds { get; }
    public int Travel { get; }

    public ArenaPiece(ArenaPieceKind kind, int x, int y, int width, int height, int travel = 0) =>
        (Kind, Bounds, Travel) = (kind, new ArenaRect(x, y, width, height), travel);
}

public sealed class ArenaDefinition
{
    public bool PvP { get; }
    public const int DynamicCapacity = 16;
    private readonly ArenaPiece[] pieces, dynamic;
    private readonly ArenaRect[] solids, oneWays, jumpPads, wings;
    private readonly ArenaPoint[] spawns;
    private readonly ArenaPiece[] enemies;
    public ReadOnlySpan<ArenaPiece> Enemies => enemies;
    public static bool IsEnemySpawn(ArenaPieceKind kind) =>
        kind is ArenaPieceKind.Archer or ArenaPieceKind.Flyer or ArenaPieceKind.Flying5;
    public static (int Width, int Height) EnemySpawnSize(ArenaPieceKind kind) => kind switch
    {
        ArenaPieceKind.Archer => (9, 18),
        ArenaPieceKind.Flyer => (12, 10),
        _ => (36, 30)
    };


    public ReadOnlySpan<ArenaPiece> Pieces => pieces;
    public ReadOnlySpan<ArenaPiece> Dynamic => dynamic;
    public ReadOnlySpan<ArenaRect> Solids => solids;
    public ReadOnlySpan<ArenaRect> OneWays => oneWays;
    public ReadOnlySpan<ArenaRect> JumpPads => jumpPads;
    public ReadOnlySpan<ArenaRect> Wings => wings;
    public ArenaPoint Spawn(int player) => spawns[player];

    public ArenaDefinition(IEnumerable<ArenaPiece> source, bool pvp = false)
    {
        PvP = pvp;
        var all = new List<ArenaPiece>(source);
        if (all.Count > 1024)
            throw new ArgumentException("An arena can contain at most 1024 pieces.");
        var solid = new List<ArenaRect>();
        var oneWay = new List<ArenaRect>();
        var pads = new List<ArenaRect>();
        var pickups = new List<ArenaRect>();
        var moving = new List<ArenaPiece>();
        var enemySpawns = new List<ArenaPiece>();
        var enemyCounts = new int[3];
        spawns = new ArenaPoint[2];
        var assigned = new bool[2];
        foreach (var piece in all)
        {
            var r = piece.Bounds;
            if (!Enum.IsDefined(typeof(ArenaPieceKind), piece.Kind) || r.X < 0 || r.Y < 0 ||
                r.Width <= 0 || r.Height <= 0 || r.Width > CoopWorld.Width || r.Height > CoopWorld.Height ||
                r.X > CoopWorld.Width - r.Width || r.Y > CoopWorld.Height - r.Height)
                throw new ArgumentException("Arena pieces must be inside the 320x240 arena.");
            int travelLimit = piece.Kind == ArenaPieceKind.MovingX ? CoopWorld.Width - r.Right :
                piece.Kind == ArenaPieceKind.MovingY ? CoopWorld.Height - r.Bottom : 0;
            if (piece.Travel < 0 || piece.Travel > travelLimit ||
                (piece.Kind is ArenaPieceKind.MovingX or ArenaPieceKind.MovingY && piece.Travel == 0))
                throw new ArgumentException("Moving platforms need a travel path inside the arena.");

            switch (piece.Kind)
            {
                case ArenaPieceKind.Solid: solid.Add(r); break;
                case ArenaPieceKind.OneWay: oneWay.Add(r); break;
                case ArenaPieceKind.JumpPad: pads.Add(r); break;
                case ArenaPieceKind.Wings: pickups.Add(r); break;
                case ArenaPieceKind.Player1:
                case ArenaPieceKind.Player2:
                    int slot = piece.Kind == ArenaPieceKind.Player1 ? 0 : 1;
                    if (assigned[slot])
                        throw new ArgumentException("Place one spawn marker for each player.");
                    assigned[slot] = true;
                    spawns[slot] = new ArenaPoint(r.X, r.Y);
                    break;
                case ArenaPieceKind.Archer:
                case ArenaPieceKind.Flyer:
                case ArenaPieceKind.Flying5:
                    if (PvP || r.Width != 1 || r.Height != 1)
                        throw new ArgumentException("Enemy spawn markers are single points in PvE levels.");
                    int count = ++enemyCounts[(int)piece.Kind - (int)ArenaPieceKind.Archer];
                    if (count > (piece.Kind == ArenaPieceKind.Flyer ? 2 : 1))
                        throw new ArgumentException("Use at most one Archer, two Flyers, and one Flying5.");
                    enemySpawns.Add(piece);
                    break;
                default: moving.Add(piece); break;
            }
        }
        if (!assigned[0] || !assigned[1])
            throw new ArgumentException("Place one spawn marker for each player.");
        if (moving.Count > DynamicCapacity)
            throw new ArgumentException($"Use at most {DynamicCapacity} falling, breakable, and moving platforms.");
        int spawnDistance = Math.Abs(spawns[0].X - spawns[1].X);
        if (Math.Min(spawnDistance, CoopWorld.Width - spawnDistance) < 9 &&
            Math.Abs(spawns[0].Y - spawns[1].Y) < 18)
            throw new ArgumentException("Separate the two player spawn markers.");
        foreach (var point in spawns)
        {
            foreach (var r in solid)
                CheckSpawn(point, r);
            foreach (var piece in moving)
                CheckSpawn(point, piece.Bounds);
        }
        foreach (var enemy in enemySpawns)
        {
            var point = new ArenaPoint(enemy.Bounds.X, enemy.Bounds.Y);
            var (width, height) = EnemySpawnSize(enemy.Kind);
            foreach (var r in solid)
                CheckSpawn(point, r, width, height);
            foreach (var piece in moving)
                CheckSpawn(point, piece.Bounds, width, height);
        }
        enemies = enemySpawns.ToArray();
        pieces = all.ToArray();
        solids = solid.ToArray();
        oneWays = oneWay.ToArray();
        jumpPads = pads.ToArray();
        wings = pickups.ToArray();
        dynamic = moving.ToArray();
    }

    private static void CheckSpawn(ArenaPoint p, ArenaRect r, int width = 8, int height = 18)
    {
        for (int wrap = -CoopWorld.Width; wrap <= CoopWorld.Width; wrap += CoopWorld.Width)
            if (2 * (p.X + wrap - r.Left) + width > 0 && 2 * (p.X + wrap - r.Right) - width < 0 &&
                p.Y > r.Top && p.Y - height < r.Bottom)
                throw new ArgumentException("Spawn markers must have room above their feet.");
    }

    public static ArenaDefinition Default { get; } = new ArenaDefinition(new ArenaPiece[]
    {
        new(ArenaPieceKind.Player1, 46, 100, 1, 1), new(ArenaPieceKind.Player2, 93, 100, 1, 1),
        new(ArenaPieceKind.Solid, 0, 60, 30, 10), new(ArenaPieceKind.Solid, 80, 50, 30, 10),
        new(ArenaPieceKind.Solid, 140, 60, 40, 10), new(ArenaPieceKind.Solid, 210, 50, 40, 10),
        new(ArenaPieceKind.Solid, 280, 60, 40, 10), new(ArenaPieceKind.Solid, 0, 120, 30, 10),
        new(ArenaPieceKind.Solid, 70, 100, 40, 10), new(ArenaPieceKind.Solid, 190, 100, 80, 10),
        new(ArenaPieceKind.Solid, 280, 120, 40, 10), new(ArenaPieceKind.Solid, 140, 130, 40, 10),
        new(ArenaPieceKind.Solid, 20, 180, 60, 10), new(ArenaPieceKind.Solid, 90, 160, 30, 10),
        new(ArenaPieceKind.Solid, 190, 160, 40, 10), new(ArenaPieceKind.Solid, 240, 180, 60, 10),
        new(ArenaPieceKind.OneWay, 140, 210, 40, 10), new(ArenaPieceKind.JumpPad, 240, 97, 20, 3),
        new(ArenaPieceKind.Falling, 30, 100, 30, 10), new(ArenaPieceKind.Breakable, 110, 80, 10, 30),
        new(ArenaPieceKind.MovingX, 34, 146, 20, 10, 32), new(ArenaPieceKind.MovingY, 150, 150, 20, 10, 40)
    });
}
