using System;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    public const int MaxWeaponCapacity = 3;
    private const int RingSlots = PlayerCapacity * MaxWeaponCapacity;
    public const int ArrowCapacity = 80;
    public const int BulletCapacity = 32;
    // The first slots belong to individual arrows. Loose bodies have a separate
    // pool, so a burst of defeats can never evict a body pinned to an arrow.
    private const int LooseCorpseCapacity = 32, CorpseCapacity = ArrowCapacity + LooseCorpseCapacity;
    public const int CorpseLifetime = 180;
    private const int PickupWords = (ArenaDefinition.PieceCapacity + 31) / 32;

    // Keep the authoritative storage together in Save / Load order.
    private Counters counters;
    private readonly Actor[] actors = new Actor[ActorCount];
    private readonly Arrow[] arrows = new Arrow[ArrowCapacity];
    private readonly Bullet[] bullets = new Bullet[BulletCapacity];
    private readonly Tile[] tiles = new Tile[DynamicTileCount + PartCapacity];
    private readonly int[] previousSpawnInputs = new int[PlayerCapacity];
    private readonly int[] introInputs = new int[PlayerCapacity];
    private readonly int[] collectedPickups = new int[PickupWords];
    private readonly Corpse[] corpses = new Corpse[CorpseCapacity];
    private readonly Chakram[] chakrams = new Chakram[RingSlots];
    private readonly GuardTiming[] guards = new GuardTiming[PlayerCapacity];
    private readonly ChakramSupport[] chakramSupports = new ChakramSupport[RingSlots];

    // One-based original thrower for a ring transferred to another recovery slot. Zero uses its slot.
    private readonly int[] chakramThrowers = new int[RingSlots];

    private RunState run;
    private readonly PlayerResult[] results = new PlayerResult[PlayerCapacity];
    private RelayState relay;
    private readonly int[] points = new int[PlayerCapacity];
    private readonly RevivalState[] revivals = new RevivalState[PlayerCapacity];

    private readonly BossState[] bosses = new BossState[EnemyCapacity];
    public ReadOnlySpan<BossState> Bosses => bosses;
    internal BossState[] FixtureBosses => bosses;

    public ReadOnlySpan<Actor> Actors => actors;
    public ReadOnlySpan<Arrow> Arrows => arrows;
    public ReadOnlySpan<Tile> Tiles => tiles.AsSpan(0, DynamicTileCount);
    public ReadOnlySpan<Bullet> Bullets => bullets;
    public ReadOnlySpan<Corpse> Corpses => corpses;
    public ReadOnlySpan<Chakram> Chakrams => chakrams.AsSpan(0, ConfiguredRingSlots);
    public Counters Stats => counters;

    // Headless fixtures seed states that would otherwise need long input sequences.
    internal Actor[] FixtureActors => actors;
    internal Chakram[] FixtureChakrams => chakrams;
    internal Arrow[] FixtureArrows => arrows;
    internal Tile[] FixtureTiles => tiles;
    internal Bullet[] FixtureBullets => bullets;
    internal ref Counters FixtureStats => ref counters;
}
