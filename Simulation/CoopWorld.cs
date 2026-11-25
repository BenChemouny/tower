using System;
using System.Collections.Generic;

namespace Tower;

[Flags]
public enum CoopInput : ushort
{
    Left = 1, Right = 2, Up = 4, Down = 8, Jump = 16, Shoot = 32, Dodge = 64, ShootAlt = 128, DodgeAlt = 256, SpawnArcher = 512, SpawnFlyer = 1024, SpawnFlying5 = 2048
}

// Gameplay state is integer-only. Fields in the snapshot structs are 32-bit words.
public sealed partial class CoopWorld
{
    public const int Scale = 256;
    public GameplayTuning Tuning { get; }
    private int MaxArrowAge => Math.Max(Tuning.ArrowBurstTicks + 1, Tuning.ShooterGraceTicks);
    private int ArrowFallLimit => Tuning.ArrowTerminalSpeed * Scale / 60;
    public const int Width = 320, Height = 240;
    public const int TileSize = 10;
    public int ActorWidth => Tuning.ActorWidthPixels;
    public int ActorHeight => Tuning.ActorHeightPixels;
    private int CrouchHeight => Tuning.ActorCrouchHeightPixels;
    // Keep the half pixel when the configured body width is odd.
    private int HalfActor => ActorWidth * Scale / 2;
    public const int GroundEnemy = 2, FirstFlyer = 3, Flying5 = 5, ActorCount = 6;
    private const int FlyerWidth = 12;
    private const int DynamicTileCount = ArenaDefinition.DynamicCapacity;
    public ArenaDefinition Arena { get; }
    private readonly int[] previousSpawnInputs = new int[2];
    public static bool IsFlyer(int id) => id >= FirstFlyer;
    public int BodyHeight(int id, Actor actor) =>
        id == Flying5 ? 30 : IsFlyer(id) ? 10 : actor.Duck != 0 ? CrouchHeight : ActorHeight;
    public int BodyWidth(int id) => id == Flying5 ? 3 * FlyerWidth : IsFlyer(id) ? FlyerWidth : ActorWidth;
    public int ArrowOriginHeight(int id, Actor actor) => BodyHeight(id, actor) / 2;
    public const int ArrowCapacity = 80;
    public struct Actor
    {
        public int X, Y, Vx, Vy, Previous, Facing, AimX, AimY, Aiming;
        public int Ammo, Shield, Dash, Cooldown, JumpHold, Coyote, JumpBuffer, Respawn, CatchStop;
        public int DashStarted, Slide, Boost, JumpSpeed, LastPad, Wings, WingUsed;
        public int Health, StaggerUntil;
        public int CatchVx, CatchVy, MiracleTick, Ledge, Duck, Pressed, WallForce, PatrolX, PatrolY, ProtectedUntil;
    }
    public struct Arrow
    {
        // 0 = free, 1 = flying, 2 = resting, 3 = pending hit.
        public int Mode, Owner, X, Y, Vx, Vy, Age, Cleared, Wrapped, Harmless, Rest, PendingTarget, PendingUntil, Ricochet, PickupDelay;
        public int DeflectUntil, HitMask, SeekTarget;
        // One-based tile slot. Zero means the arrow has no moving support.
        public int SupportTile, SupportOffsetX, SupportOffsetY;
    }
    public struct Tile
    {
        public int X, Y, Mode, Timer, Vy, HitMask;

        // Breakable blocks use the same snapshot slot that falling blocks use for their countdown.
        public int BreakHits
        {
            get => Timer;
            set => Timer = value;
        }
    }
    public struct Counters
    {
        public int Tick, Hits, Shots, EnemyShots, BrokenTiles, FallenTiles, Wraps, Respawns;
        public int Stomps, Catches, Tinks, Pickups, Crushed, Spawned;
    }

    public bool Solo { get; }
    public bool Seeking { get; set; } = true;
    public readonly Actor[] Actors = new Actor[ActorCount];
    public readonly Arrow[] Arrows = new Arrow[ArrowCapacity];
    public readonly Tile[] Tiles = new Tile[DynamicTileCount];
    private readonly Counters[] counters = new Counters[1];
    public ref Counters Stats => ref counters[0];
    public int Tick => Stats.Tick;
    public WorldSound Sounds { get; private set; }
    private readonly List<WorldImpact> impacts = new();
    public IReadOnlyList<WorldImpact> Impacts => impacts;

    private void ReportImpact(ImpactKind kind, int target, int x, int y, int vx, int vy, int source = -1, int jumpPad = 0)
    {
        impacts.Add(new WorldImpact(kind, x, y, vx, vy, target, Actors[target], source,
            source >= 0 ? Actors[source] : default, jumpPad: jumpPad));
    }

    public CoopWorld(GameplayTuning tuning, bool solo = false, ArenaDefinition arena = null)
    {
        Tuning = tuning ?? throw new ArgumentNullException(nameof(tuning));
        Solo = solo;
        Arena = arena ?? ArenaDefinition.Default;
        Spawn(0);
        Spawn(1);
        for (int i = GroundEnemy; i < Actors.Length; i++)
            Actors[i].Respawn = int.MaxValue;
        if (Solo)
            Actors[1].Respawn = int.MaxValue;
        for (int index = 0; index < Tiles.Length; index++)
        {
            if (index >= Arena.Dynamic.Length)
                Tiles[index].Mode = 4;
            else
                ResetTile(index);
        }
        SpawnLevelEnemies();
    }

    private void Spawn(int id)
    {
        Actors[id] = new Actor { X = Arena.Spawn(id).X * Scale, Y = Arena.Spawn(id).Y * Scale,
            Facing = id == 1 ? -1 : 1, Ammo = id < 2 ? Tuning.StartingArrows : 0, Shield = id < 2 ? 1 : 0 };
    }

    public void Step(CoopInput first, CoopInput second)
    {
        Sounds = WorldSound.None;
        impacts.Clear();
        Stats.Tick++;
        ApplySpawnInput(0, first);
        if (!Solo)
            ApplySpawnInput(1, second);
        MoveActor(0, first);
        if (!Solo)
            MoveActor(1, second);

        const uint seed = 0xA19DCD13;
        bool jump = Noise(31, 3, seed ^ 0x8ED2A1F1) > 635;
        int run = Noise(57, 3, seed);
        CoopInput walker = run < 400 ? CoopInput.Left : run > 625 ? CoopInput.Right : 0;
        if (GroundEnemyShouldDodge())
            walker |= CoopInput.Dodge;
        MoveActor(GroundEnemy, walker | (jump ? CoopInput.Jump : 0));
        for (int id = FirstFlyer; id < Actors.Length; id++)
            MoveFlyer(id, seed);
        if (Tick % 142 == 60)
            EnemyShot(GroundEnemy);

        StepTiles();
        StepArrows();
    }

    private int Noise(uint wavelength, uint id, uint seed) =>
        IntegerValueNoise.Sample((ulong)Tick, wavelength, id, seed);

    private bool Ready(int id)
    {
        ref Actor actor = ref Actors[id];
        if (actor.Respawn == 0)
            return true;
        if (id >= GroundEnemy || Tick < actor.Respawn)
            return false;
        if (BodyAt(id, Arena.Spawn(id).X * Scale, Arena.Spawn(id).Y * Scale))
            return false;
        Spawn(id);
        ClearArrowHitHistory(id);
        Stats.Respawns++;
        return true;
    }

    private void MoveFlyer(int id, uint seed)
    {
        if (!Ready(id))
            return;
        ref Actor a = ref Actors[id];
        if (Tick < a.StaggerUntil)
            return;
        int x = a.PatrolX + (42 * Noise(102, (uint)(id + 1), seed) / IntegerValueNoise.Scale - 21) * Scale;
        int y = a.PatrolY + (10 * Noise(73, (uint)(id + 1), seed ^ 0x431CB983) / IntegerValueNoise.Scale - 5) * Scale;
        // The patrol lies in an open corridor above the platforms.
        x = Approach(a.X, x, Scale);
        y = Approach(a.Y, y, Scale);
        if (!BlocksActor(a.Y, x, a.Y, false, BodyHeight(id, a), BodyWidth(id)) && !BodyAt(id, x, a.Y))
            a.X = x;
        if (BlocksActor(a.Y, a.X, y, false, BodyHeight(id, a), BodyWidth(id)))
        {
            if (y > a.Y)
                TouchFallingPlatform(id, a, y);
        }
        else if (!BodyAt(id, a.X, y))
            a.Y = y;
    }

    private bool BlocksActor(int previousY, int x, int y, bool drop, int height = 0, int width = 0, int ignoreTile = -1)
    {
        if (height == 0) height = ActorHeight;
        int halfWidth = (width == 0 ? ActorWidth : width) * Scale / 2;
        int nextX = Wrap(x, Width * Scale), nextY = Wrap(y, Height * Scale);
        foreach (ArenaRect tile in Arena.Solids)
            if (BodyOverlaps(nextX, nextY, tile, height, halfWidth))
                return true;
        for (int i = 0; i < Tiles.Length; i++)
            if (i != ignoreTile && Tiles[i].Mode <= 1 && TileOverlapsBody(i, nextX, nextY, height, halfWidth))
                return true;
        if (!drop && y > previousY)
            foreach (var platform in Arena.OneWays)
                if (previousY <= platform.Top * Scale && y > platform.Top * Scale &&
                    OverlapsTileWidth(nextX, platform.Left * Scale, halfWidth, platform.Width * Scale))
                    return true;
        return false;
    }

    private int TileWidth(int index) => Arena.Dynamic[index].Bounds.Width;
    private int TileHeight(int index) => Arena.Dynamic[index].Bounds.Height;

    public ArenaRect TileRect(int index) => new(Tiles[index].X / Scale, Tiles[index].Y / Scale,
        TileWidth(index), TileHeight(index));
    private bool BodyOverlaps(int x, int y, ArenaRect rect, int height, int halfWidth) =>
        BodyAtX(x, y, rect, height, halfWidth) || BodyAtX(x - Width * Scale, y, rect, height, halfWidth) ||
        BodyAtX(x + Width * Scale, y, rect, height, halfWidth);
    private static bool BodyAtX(int x, int y, ArenaRect rect, int height, int halfWidth) =>
        x + halfWidth > rect.Left * Scale && x - halfWidth < rect.Right * Scale &&
        y > rect.Top * Scale && y - height * Scale < rect.Bottom * Scale;
    private static bool InRect(int x, int y, ArenaRect rect) =>
        x >= rect.Left * Scale && x < rect.Right * Scale && y >= rect.Top * Scale && y < rect.Bottom * Scale;
    private static int Approach(int value, int target, int delta) =>
        value + Math.Clamp(target - value, -delta, delta);
    private static int Axis(CoopInput input, CoopInput positive, CoopInput negative) =>
        (input.HasFlag(positive) ? 1 : 0) - (input.HasFlag(negative) ? 1 : 0);
    private static bool Pressed(CoopInput now, CoopInput previous, CoopInput key) =>
        (now & key) != 0 && (previous & key) == 0;
    private static int Slice(int value, int step, int total) =>
        value * (step + 1) / total - value * step / total;
    private static int Wrap(int value, int period) => (value % period + period) % period;
    private static int Difference(int from, int to, int period) =>
        Wrap(to - from + period * Scale / 2, period * Scale) - period * Scale / 2;
}
