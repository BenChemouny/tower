using System;

namespace Tower;

[Flags]
public enum CoopInput : ushort
{
    Left = 1, Right = 2, Up = 4, Down = 8, Jump = 16, Shoot = 32, Dodge = 64, ShootAlt = 128, DodgeAlt = 256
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
    public const int GroundEnemy = 2, FirstFlyer = 3, ActorCount = 5;
    private const int FlyerWidth = 12;
    public static bool IsFlyer(int id) => id >= FirstFlyer;
    public int BodyHeight(int id, Actor actor) =>
        IsFlyer(id) ? 10 : actor.Duck != 0 ? CrouchHeight : ActorHeight;
    public int BodyWidth(int id) => IsFlyer(id) ? FlyerWidth : ActorWidth;
    public int ArrowOriginHeight(int id, Actor actor) => BodyHeight(id, actor) / 2;
    public const int ArrowCapacity = 80;
    public struct Actor
    {
        public int X, Y, Vx, Vy, Previous, Facing, AimX, AimY, Aiming;
        public int Ammo, Shield, Dash, Cooldown, JumpHold, Coyote, JumpBuffer, Respawn, CatchStop;
        public int DashStarted, Slide, Boost, JumpSpeed, LastPad, Wings, WingUsed;
        public int CatchVx, CatchVy, MiracleTick, Ledge, Duck, Pressed, WallForce;
    }
    public struct Arrow
    {
        // 0 = free, 1 = flying, 2 = resting, 3 = pending hit.
        public int Mode, Owner, X, Y, Vx, Vy, Age, Cleared, Wrapped, Harmless, Rest, PendingTarget, PendingUntil, Ricochet, PickupDelay;
        // One-based tile slot. Zero means the arrow has no moving support.
        public int SupportTile, SupportOffsetY;
    }
    public struct Tile
    {
        public int X, Y, Mode, Timer, Vy, HitMask;
    }
    public struct Counters
    {
        public int Tick, Hits, Shots, EnemyShots, BrokenTiles, FallenTiles, Wraps, Respawns;
        public int Stomps, Catches, Tinks, Pickups;
    }

    private static readonly ArenaPoint[] Spawns = { new(46, 100), new(93, 100), new(237, 100), new(72, 88), new(198, 84) };
    private static readonly ArenaRect[] platforms =
    {
        new(0, 60, 30, 10), new(80, 50, 30, 10), new(140, 60, 40, 10),
        new(210, 50, 40, 10), new(280, 60, 40, 10),
        new(0, 120, 30, 10), new(70, 100, 40, 10), new(190, 100, 80, 10),
        new(280, 120, 40, 10), new(140, 130, 40, 10),
        new(20, 180, 60, 10), new(90, 160, 30, 10),
        new(190, 160, 40, 10), new(240, 180, 60, 10)
    };
    public static ReadOnlySpan<ArenaRect> Platforms => platforms;
    public static readonly ArenaRect Ghost = new(140, 210, 40, 10);
    public static readonly ArenaRect JumpPad = new(240, 97, 20, 3);
    public static readonly ArenaRect WingsPickup = new(150, 115, 15, 14);
    public bool Solo { get; }
    public bool Seeking { get; set; } = true;
    public readonly Actor[] Actors = new Actor[ActorCount];
    public readonly Arrow[] Arrows = new Arrow[ArrowCapacity];
    public readonly Tile[] Tiles = new Tile[2];
    private readonly Counters[] counters = new Counters[1];
    public ref Counters Stats => ref counters[0];
    public int Tick => Stats.Tick;

    public CoopWorld(GameplayTuning tuning, bool solo = false)
    {
        Tuning = tuning ?? throw new ArgumentNullException(nameof(tuning));
        Solo = solo;
        for (int i = 0; i < Actors.Length; i++)
            Spawn(i);
        if (Solo)
            Actors[1].Respawn = int.MaxValue;
        Tiles[0] = new Tile { X = 30 * Scale, Y = 100 * Scale };
        Tiles[1] = new Tile { X = 110 * Scale, Y = 80 * Scale };
    }

    private void Spawn(int id)
    {
        Actors[id] = new Actor { X = Spawns[id].X * Scale, Y = Spawns[id].Y * Scale,
            Facing = id == 1 ? -1 : 1, Ammo = id < 2 ? 4 : 0, Shield = id < 2 ? 1 : 0 };
    }

    public void Step(CoopInput first, CoopInput second)
    {
        Stats.Tick++;
        MoveActor(0, first);
        if (!Solo)
            MoveActor(1, second);

        const uint seed = 0xA19DCD13;
        bool jump = Noise(31, 3, seed ^ 0x8ED2A1F1) > 635;
        int run = Noise(57, 3, seed);
        CoopInput walker = run < 400 ? CoopInput.Left : run > 625 ? CoopInput.Right : 0;
        MoveActor(GroundEnemy, walker | (jump ? CoopInput.Jump : 0));
        MoveFlyer(FirstFlyer, 59, 85, seed);
        MoveFlyer(FirstFlyer + 1, 171, 80, seed);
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
        if (Tick < actor.Respawn)
            return false;
        if (BodyAt(id, Spawns[id].X * Scale, Spawns[id].Y * Scale))
            return false;
        Spawn(id);
        Stats.Respawns++;
        return true;
    }

    private void MoveFlyer(int id, int left, int top, uint seed)
    {
        if (!Ready(id))
            return;
        ref Actor a = ref Actors[id];
        int x = (left + 42 * Noise(102, (uint)(id + 1), seed) / IntegerValueNoise.Scale) * Scale;
        int y = (top + 10 * Noise(73, (uint)(id + 1), seed ^ 0x431CB983) / IntegerValueNoise.Scale) * Scale;
        // The patrol lies in an open corridor above the platforms.
        x = Approach(a.X, x, Scale);
        y = Approach(a.Y, y, Scale);
        if (!BodyAt(id, x, a.Y))
            a.X = x;
        if (!BodyAt(id, a.X, y))
            a.Y = y;
    }

    private bool BlocksActor(int previousY, int x, int y, bool drop, int height = 0)
    {
        if (height == 0) height = ActorHeight;
        int nextX = Wrap(x, Width * Scale), nextY = Wrap(y, Height * Scale);
        foreach (ArenaRect tile in Platforms)
            if (BodyOverlaps(nextX, nextY, tile, height))
                return true;
        for (int i = 0; i < Tiles.Length; i++)
            if (Tiles[i].Mode <= 1 && BodyOverlaps(nextX, nextY, TileRect(i), height))
                return true;
        return !drop && y > previousY && previousY <= Ghost.Top * Scale &&
            y > Ghost.Top * Scale && nextX + HalfActor > Ghost.Left * Scale &&
            nextX - HalfActor < Ghost.Right * Scale;
    }

    public ArenaRect TileRect(int index) => new(Tiles[index].X / Scale, Tiles[index].Y / Scale,
        index == 0 ? 30 : TileSize, index == 0 ? TileSize : 30);
    private bool BodyOverlaps(int x, int y, ArenaRect rect, int height) =>
        BodyAtX(x, y, rect, height) || BodyAtX(x - Width * Scale, y, rect, height) || BodyAtX(x + Width * Scale, y, rect, height);
    private bool BodyAtX(int x, int y, ArenaRect rect, int height) =>
        x + HalfActor > rect.Left * Scale && x - HalfActor < rect.Right * Scale &&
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
