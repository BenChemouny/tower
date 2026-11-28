using System;
using System.Collections.Generic;

namespace Tower;

[Flags]
public enum CoopInput : ushort
{
    Left = 1, Right = 2, Up = 4, Down = 8, Jump = 16, Shoot = 32, Dodge = 64, ShootAlt = 128, DodgeAlt = 256, SpawnArcher = 512, SpawnFlyer = 1024, SpawnBellEye = 2048
}

// Gameplay state is integer-only. Fields in the snapshot structs are 32-bit words.
public sealed partial class CoopWorld : IMovementWorld
{
    public const int Scale = 256;
    public GameplayTuning Tuning { get; }
    private int MaxArrowAge => Math.Max(Tuning.Arrows.ArrowBurstTicks + 1, Tuning.Arrows.ShooterGraceTicks);
    private int ArrowFallLimit => Tuning.Arrows.ArrowTerminalSpeed * Scale / 60;
    public const int Width = 420, Height = 240;
    public const int TileSize = 10;
    public int ActorWidth => Tuning.Player.ActorWidthPixels;
    public int ActorHeight => Tuning.Player.ActorHeightPixels;
    private int CrouchHeight => Tuning.Player.ActorCrouchHeightPixels;
    // Keep the half pixel when the configured body width is odd.
    private int HalfActor => ActorWidth * Scale / 2;
    public const int PlayerCapacity = 4, EnemyCapacity = 12, ActorCount = PlayerCapacity + EnemyCapacity;
    // Preferred starting slots preserve the existing debug spawn order. Any enemy can use any free slot.
    public const int GroundEnemy = PlayerCapacity, FirstFlyer = GroundEnemy + 1, BellEye = FirstFlyer + 2;
    private const int DynamicTileCount = ArenaDefinition.DynamicCapacity;
    public ArenaDefinition Arena { get; }
    private readonly int[] previousSpawnInputs = new int[PlayerCapacity];
    public int PlayerCount { get; }
    public static bool IsFlyer(ArenaPieceKind kind) => kind is ArenaPieceKind.Flyer or ArenaPieceKind.BellEye;
    public int BodyHeight(int id, Actor actor) => IsFlyer(actor.Kind) ? ArenaDefinition.EnemySpawnSize(actor.Kind).Height :
        actor.Duck != 0 ? CrouchHeight : ActorHeight;
    public int BodyWidth(int id) => IsFlyer(Actors[id].Kind) ? ArenaDefinition.EnemySpawnSize(Actors[id].Kind).Width : ActorWidth;
    public int ArrowOriginHeight(int id, Actor actor) => BodyHeight(id, actor) / 2;
    public const int ArrowCapacity = 80;
    public struct Actor
    {
        public int X, Y, Vx, Vy, Previous, Facing, AimX, AimY, Aiming;
        public int Ammo, Shield, Dash, Cooldown, JumpHold, Coyote, JumpBuffer, Respawn, CatchStop;
        public int DashStarted, Slide, Boost, JumpSpeed, LastPad, Wings, WingUsed;
        public int Health, StaggerUntil, Generation, SpawnWave, SpawnStart, SpawnUntil;
        // For BellEye this tick holds the windup start, cooldown deadline, or defeat tick.
        public int FlyerAttackTick, FlyerTarget;
        public ArenaPieceKind Kind;
        public int CatchVx, CatchVy, MiracleTick, Ledge, Duck, Pressed, WallForce, PatrolX, PatrolY, ProtectedUntil;
        public int LiftVx, LiftVy, LiftTicks;
        public int DodgeDirX, DodgeDirY, WallRetainedVx, WallRetentionTicks;
        public int DodgeBuffer;
        public int WallSlideTicks, WallSlideDir;
        public int LedgeGraceTicks, LedgeGraceDir, LedgeJumpDir;
        public int LedgeJumpSupport; // One-based dynamic tile slot while hopping onto a moving ledge.
    }
    public struct Arrow
    {
        // 0 = free, 1 = flying, 2 = resting, 3 = pending hit.
        public int Mode, Owner, X, Y, Vx, Vy, Age, Cleared, Wrapped, Harmless, Rest, PendingTarget, PendingUntil, Ricochet, PickupDelay;
        public int DeflectUntil, HitMask, SeekTarget, OwnerGeneration;
        public int ImpactHoldUntil;
        // One-based tile slot. Zero means the arrow has no moving support.
        public int SupportTile, SupportOffsetX, SupportOffsetY;
    }
    public struct Tile
    {
        public int X, Y, Mode, Timer, Vy, HitMask;
        public CrusherPhase Crusher;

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
        public int Stomps, Catches, Tinks, Pickups, Crushed, Spawned, Wave, WaveIntroUntil, SlowTicks;
    }

    public bool Solo { get; }
    public bool Seeking { get; set; } = true;
    public readonly Actor[] Actors = new Actor[ActorCount];
    public readonly Arrow[] Arrows = new Arrow[ArrowCapacity];
    public readonly Tile[] Tiles = new Tile[DynamicTileCount];
    private readonly Counters[] counters = new Counters[1];
    public ref Counters Stats => ref counters[0];
    public int Tick => Stats.Tick;
    public int ActionTick => Tick - Stats.SlowTicks;
    public const int WaveIntroTicks = 120, DebugSpawnFadeTicks = 30;
    private readonly int[] introInputs = new int[PlayerCapacity];
    private const int FeatherWords = (ArenaDefinition.PieceCapacity + 31) / 32;
    private readonly int[] collectedWings = new int[FeatherWords];
    public int WaveIntroRemaining => Math.Max(0, Stats.WaveIntroUntil - Tick);
    public bool IsTangible(int id) => Actors[id].Respawn == 0 && Tick >= Actors[id].SpawnUntil;
    private int StartedItemWave => Arena.WavesEnabled && Arena.WaveCount > 0
        ? Math.Clamp(Stats.Wave - 1, 0, Arena.WaveCount - 1) : 0;
    public bool HasFeather(int index) => Arena.Wings[index].Wave <= StartedItemWave &&
        (collectedWings[index / 32] & (1 << (index % 32))) == 0;
    public bool HasJumpPad(int index) => Arena.JumpPads[index].Wave <= StartedItemWave;
    public WorldSound Sounds { get; private set; }
    private readonly List<WorldImpact> impacts = new();
    public IReadOnlyList<WorldImpact> Impacts => impacts;

    private void ReportImpact(ImpactKind kind, int target, int x, int y, int vx, int vy, int source = -1, int jumpPad = 0)
    {
        impacts.Add(new WorldImpact(kind, x, y, vx, vy, target, Actors[target], source,
            source >= 0 ? Actors[source] : default, jumpPad: jumpPad));
    }

    public CoopWorld(GameplayTuning tuning, bool solo = false, ArenaDefinition arena = null, int playerCount = 2)
    {
        Tuning = tuning ?? throw new ArgumentNullException(nameof(tuning));
        PlayerCount = solo ? 1 : playerCount;
        if (PlayerCount is < 1 or > PlayerCapacity)
            throw new ArgumentOutOfRangeException(nameof(playerCount));
        Solo = PlayerCount == 1;
        Arena = arena ?? ArenaDefinition.Default;
        if (PlayerCount > Arena.PlayerSpawnCapacity)
            throw new ArgumentException($"This level has room for only {Arena.PlayerSpawnCapacity} player starts.", nameof(arena));
        for (int i = 0; i < Actors.Length; i++)
            if (i < PlayerCount)
                Spawn(i);
            else
                Actors[i].Respawn = int.MaxValue;
        for (int index = 0; index < Tiles.Length; index++)
        {
            if (index >= Arena.Dynamic.Length)
                Tiles[index].Mode = 4;
            else
                ResetTile(index);
        }
        AdvanceWave();
    }

    private void Spawn(int id)
    {
        Actors[id] = new Actor { X = Arena.Spawn(id).X * Scale, Y = Arena.Spawn(id).Y * Scale,
            Facing = Arena.SpawnFacing(id), Ammo = Tuning.Player.StartingArrows, Shield = 1 };
    }

    public void Step(CoopInput first, CoopInput second) => Step(stackalloc CoopInput[] { first, second });

    public void Step(ReadOnlySpan<CoopInput> inputs)
    {
        if (inputs.Length < PlayerCount)
            throw new ArgumentException("Each active player needs one input.", nameof(inputs));
        Sounds = WorldSound.None;
        impacts.Clear();
        Stats.Tick++;
        AdvanceWave();
        KeepOverlappingSpawnsIntangible();
        if ((WaveIntroRemaining & 1) != 0)
        {
            Stats.SlowTicks++;
            for (int slot = 0; slot < PlayerCount; slot++)
                introInputs[slot] = (int)inputs[slot];
            return;
        }
        Span<CoopInput> effective = stackalloc CoopInput[PlayerCapacity];
        for (int slot = 0; slot < PlayerCount; slot++)
        {
            effective[slot] = inputs[slot] | (CoopInput)introInputs[slot];
            introInputs[slot] = 0;
            ApplySpawnInput(slot, effective[slot]);
        }
        for (int slot = 0; slot < PlayerCount; slot++)
            MoveActor(slot, effective[slot]);

        const uint seed = 0xA19DCD13;
        for (int id = PlayerCapacity; id < Actors.Length; id++)
        {
            if (!IsTangible(id))
                continue;
            if (IsFlyer(Actors[id].Kind))
            {
                bool bellEye = Actors[id].Kind == ArenaPieceKind.BellEye;
                bool pushed = bellEye && StepBellEyePush(id);
                bool attacking = bellEye ? StepBellEyeAttack(id) : StepFlyerAttack(id);
                if (!attacking && !pushed)
                    MoveFlyer(id, seed);
                continue;
            }

            uint noiseId = (uint)(id - PlayerCapacity + 3);
            bool jump = Noise(31, noiseId, seed ^ 0x8ED2A1F1) > 635;
            int run = Noise(57, noiseId, seed);
            CoopInput walker = run < 400 ? CoopInput.Left : run > 625 ? CoopInput.Right : 0;
            var archer = Tuning.Enemies.Archer;
            if (ActionTick % archer.ReactionTicks == 0 && ArcherShouldDodge(id))
                walker |= CoopInput.Dodge;
            MoveActor(id, walker | (jump ? CoopInput.Jump : 0));
            if ((ActionTick + (id - PlayerCapacity) * 11) % archer.ShotIntervalTicks == Math.Min(60, archer.ShotIntervalTicks - 1))
                EnemyShot(id);
        }

        StepTiles();
        StepArrows();
        StepBullets();
    }

    private int Noise(uint wavelength, uint id, uint seed) =>
        IntegerValueNoise.Sample((ulong)ActionTick, wavelength, id, seed);

    private bool Ready(int id)
    {
        ref Actor actor = ref Actors[id];
        if (actor.Respawn == 0)
            return true;
        if (id >= PlayerCapacity || ActionTick < actor.Respawn)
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
        if (ActionTick < a.StaggerUntil)
            return;
        FlightTuning patrol = a.Kind == ArenaPieceKind.Flyer ? Tuning.Enemies.Flyer : Tuning.Enemies.BellEye;
        uint noiseId = (uint)(id - PlayerCapacity + 3);
        int x, y;
        if (a.Kind == ArenaPieceKind.BellEye)
        {
            // Use fixed-point samples and separate channels, keyed by slot and spawn generation.
            uint patrolSeed = unchecked(seed ^ ((uint)a.Generation * 0x9E3779B9u));
            x = a.PatrolX + PatrolOffset(12, (uint)patrol.HorizontalPatrolPeriodTicks, noiseId, patrolSeed);
            y = a.PatrolY + PatrolOffset(5, (uint)patrol.VerticalPatrolPeriodTicks, noiseId, patrolSeed ^ 0x431CB983);
        }
        else
        {
            x = a.PatrolX + (42 * Noise((uint)patrol.HorizontalPatrolPeriodTicks, noiseId, seed) / IntegerValueNoise.Scale - 21) * Scale;
            y = a.PatrolY + (10 * Noise((uint)patrol.VerticalPatrolPeriodTicks, noiseId, seed ^ 0x431CB983) / IntegerValueNoise.Scale - 5) * Scale;
        }
        int speed = SpeedPerTick(patrol.MovementSpeedPixelsPerSecond);
        x = Approach(a.X, x, speed);
        y = Approach(a.Y, y, speed);
        if (!MovementWorld.BlocksActor(a.Y, x, a.Y, false, BodyHeight(id, a), BodyWidth(id)) && !BodyAt(id, x, a.Y))
            a.X = x;
        if (MovementWorld.BlocksActor(a.Y, a.X, y, false, BodyHeight(id, a), BodyWidth(id)))
        {
            if (y > a.Y)
                TouchFallingPlatform(id, a, y);
        }
        else if (!BodyAt(id, a.X, y))
            a.Y = y;
    }

    private int PatrolOffset(int amplitude, uint period, uint id, uint seed) =>
        amplitude * Scale * (2 * Noise(period, id, seed) - IntegerValueNoise.Scale) / IntegerValueNoise.Scale;

    private IMovementWorld MovementWorld => this;

    bool IMovementWorld.BlocksActor(int previousY, int x, int y, bool drop, int height, int width, int ignoreTile)
    {
        if (height == 0) height = ActorHeight;
        int halfWidth = (width == 0 ? ActorWidth : width) * Scale / 2;
        int nextX = Wrap(x, Width * Scale), nextY = Wrap(y, Height * Scale);
        foreach (ArenaRect tile in Arena.Solids)
            if (BodyOverlaps(nextX, nextY, tile, height, halfWidth))
                return true;
        foreach (ArenaRect tile in Arena.MoonGlass)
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
    private static int SpeedPerTick(int pixelsPerSecond) => (pixelsPerSecond * Scale + 30) / 60;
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
