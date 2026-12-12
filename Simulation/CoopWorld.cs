using System;
using System.Collections.Generic;

namespace Tower.Simulation;

// Gameplay state is integer-only. Fields in the snapshot structs are 32-bit words.
public sealed partial class CoopWorld : IMovementWorld
{
    public const int Scale = 256;
    public GameplayTuning Tuning { get; }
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
    public int PlayerCount { get; }
    public bool Solo { get; }
    public int Tick => counters.Tick;
    public int ActionTick => Tick - counters.SlowTicks;
    public const int WaveIntroTicks = 120, DebugSpawnFadeTicks = 30;
    public int WaveIntroRemaining => Math.Max(0, counters.WaveIntroUntil - Tick);
    public bool IsTangible(int id) => actors[id].Respawn == 0 && Tick >= actors[id].SpawnUntil;
    private int StartedItemWave => Arena.WavesEnabled && Arena.WaveCount > 0
        ? Math.Clamp(counters.Wave - 1, 0, Arena.WaveCount - 1) : 0;
    // The snapshot reserves one bit per possible piece. Keep the original feather indices.
    private bool Collected(int slot) => (collectedPickups[slot / 32] & (1 << (slot % 32))) != 0;
    private void Collect(int slot) => collectedPickups[slot / 32] |= 1 << (slot % 32);
    public bool HasFeather(int index) => Arena.Feathers[index].Wave <= StartedItemWave && !Collected(index);
    public bool HasBarrier(int index) => Arena.Barriers[index].Wave <= StartedItemWave && !Collected(Arena.Feathers.Length + index);
    public bool HasJumpPad(int index) => Arena.JumpPads[index].Wave <= StartedItemWave;
    public WorldSound Sounds { get; private set; }
    public MovementAction SoloMovement { get; private set; }
    private readonly List<WorldImpact> impacts = new();
    public IReadOnlyList<WorldImpact> Impacts { get; }

    private void ClearTickFeedback()
    {
        Sounds = WorldSound.None;
        SoloMovement = MovementAction.None;
        impacts.Clear();
    }

    private void ReportImpact(ImpactKind kind, int target, int x, int y, int vx, int vy, int source = -1, int jumpPad = 0)
    {
        impacts.Add(new WorldImpact(kind, x, y, vx, vy, target, actors[target], source,
            source >= 0 ? actors[source] : default, jumpPad: jumpPad));
    }

    public CoopWorld(GameplayTuning tuning, bool solo = false, ArenaDefinition arena = null, int playerCount = 2, int peltastMask = 0, int chakramMask = 0)
    {
        Tuning = tuning ?? throw new ArgumentNullException(nameof(tuning));
        chakramSpeed = FixedMath.SpeedPerTick(tuning.Chakram.FlightSpeedPixelsPerSecond);
        chakramSpin = tuning.Chakram.CompileSpin();
        Impacts = impacts.AsReadOnly();
        PlayerCount = solo ? 1 : playerCount;
        if (PlayerCount is < 1 or > PlayerCapacity)
            throw new ArgumentOutOfRangeException(nameof(playerCount));
        Solo = PlayerCount == 1;
        Arena = arena ?? ArenaDefinition.Default;
        if (PlayerCount > Arena.PlayerSpawnCapacity)
            throw new ArgumentException($"This level has room for only {Arena.PlayerSpawnCapacity} player starts.", nameof(arena));
        for (int i = 0; i < actors.Length; i++)
            if (i < PlayerCount)
            {
                actors[i].Peltast = (peltastMask & (1 << i)) != 0;
                if ((chakramMask & (1 << i)) != 0)
                {
                    actors[i].PatrolX = 2;
                    chakrams[i] = new Chakram { Energy = ChakramEnergy, Controller = i };
                }
                Spawn(i, actors[i].Peltast ? 1 : Tuning.Player.StartingArrows);
            }
            else
                actors[i].Respawn = int.MaxValue;
        for (int index = 0; index < tiles.Length; index++)
        {
            if (index >= Arena.Dynamic.Length)
                tiles[index].Mode = 4;
            else
                ResetTile(index);
        }
        AdvanceWave();
    }

    private void Spawn(int id, int ammo)
    {
        guards[id] = default;
        actors[id] = new Actor
        {
            X = Arena.Spawn(id).X * Scale,
            Y = Arena.Spawn(id).Y * Scale,
            Facing = Arena.SpawnFacing(id),
            PatrolX = actors[id].PatrolX,
            Ammo = ChakramOnly(id) ? 0 : ammo,
            Shield = Tuning.LegacySpawnShield ? 1 : 0
        };
    }

    public void Step(CoopInput first, CoopInput second, bool seeking = true) =>
        Step(stackalloc CoopInput[] { first, second }, seeking);

    public void Step(ReadOnlySpan<CoopInput> inputs, bool seeking = true)
    {
        if (inputs.Length < PlayerCount)
            throw new ArgumentException("Each active player needs one input.", nameof(inputs));
        ClearTickFeedback();
        counters.Tick++;
        AdvanceWave();
        KeepOverlappingSpawnsIntangible();
        if ((WaveIntroRemaining & 1) != 0)
        {
            counters.SlowTicks++;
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
        {
            bool wasGuarding = actors[slot].Aiming != 0;
            MoveActor(slot, effective[slot], seeking);
            UpdateGuardWindow(slot, wasGuarding);
        }

        StepEnemies(seeking);
        StepTiles();
        StepArrows(seeking);
        StepChakrams();
        StepBullets();
        StepCorpses();
    }

    private bool Ready(int id)
    {
        ref Actor actor = ref actors[id];
        if (actor.Respawn == 0)
            return true;
        if (id >= PlayerCapacity || ActionTick < actor.Respawn)
            return false;
        if (BodyAt(id, Arena.Spawn(id).X * Scale, Arena.Spawn(id).Y * Scale))
            return false;
        int ammo = Tuning.Player.StartingArrows;
        if (actor.Peltast)
            ammo = Tuning.LegacySpearRefill ? 1 : actor.Ammo;
        Spawn(id, ammo);
        ClearArrowHitHistory(id);
        counters.Respawns++;
        return true;
    }
}
