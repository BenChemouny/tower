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
    public int ActionTick => Tick - run.Started - counters.SlowTicks;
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
        bossCues.Clear();
    }

    private void ReportImpact(ImpactKind kind, int target, int x, int y, int vx, int vy, int source = -1, int jumpPad = 0)
    {
        impacts.Add(new WorldImpact(kind, x, y, vx, vy, target, actors[target], source,
            source >= 0 ? actors[source] : default, jumpPad: jumpPad));
    }

    public CoopWorld(GameplayTuning tuning, bool solo = false, ArenaDefinition arena = null, int playerCount = 2, int peltastMask = 0, int chakramMask = 0, bool playRun = false)
    {
        ArgumentNullException.ThrowIfNull(tuning);
        Arena = arena ?? ArenaDefinition.Default;
        // The validated level is shared by offline play, rollback and both replay readers.
        Tuning = Arena.BossSettings is { } settings ? tuning with { Boss = settings } : tuning;
        if (Arena.BossSettings?.Collector != null && SnapshotVersion < 66)
            throw new ArgumentException("This replay version cannot represent stored weapons.", nameof(arena));
        if (Arena.BossSettings?.Colossus != null && SnapshotVersion < 64)
            throw new ArgumentException("This replay version cannot represent Colossus parts.", nameof(arena));
        chakramSpeed = FixedMath.SpeedPerTick(tuning.Chakram.FlightSpeedPixelsPerSecond);
        chakramSpin = tuning.Chakram.CompileSpin();
        bowAssist = ShotAssist.Compile(tuning.Arrows, tuning);
        spearAssist = ShotAssist.Compile(tuning.Peltast.Throw, tuning);
        archerAssist = tuning.LegacyShotAssist ? bowAssist : ShotAssist.Compile(tuning.Enemies.Archer.ShotAssist);
        Impacts = impacts.AsReadOnly();
        PlayerCount = solo ? 1 : playerCount;
        if (PlayerCount is < 1 or > PlayerCapacity)
            throw new ArgumentOutOfRangeException(nameof(playerCount));
        Solo = PlayerCount == 1;
        if (PlayerCount > Arena.PlayerSpawnCapacity)
            throw new ArgumentException($"This level has room for only {Arena.PlayerSpawnCapacity} player starts.", nameof(arena));
        if (playRun && SnapshotVersion >= 54 && !Arena.PvP && Arena.WavesEnabled && Arena.WaveCount > 0)
            run.Phase = RunPhase.Playing;
        if (playRun && SnapshotVersion >= 55 && Arena.PvP && !Solo)
        {
            relay.Round = 1;
            run.Phase = RunPhase.Playing;
        }
        counters.Wave = tuning.PreviewWave;
        InitializeArena(peltastMask, chakramMask);
    }

    private void InitializeArena(int peltastMask, int chakramMask)
    {
        Array.Clear(bosses);
        Array.Clear(parts);
        Array.Clear(links);
        Array.Clear(sockets);
        Array.Clear(hazards);
        Array.Clear(handPlans);
        partCount = 0;
        for (int i = 0; i < actors.Length; i++)
            if (i < PlayerCount)
            {
                actors[i].Peltast = (peltastMask & (1 << i)) != 0;
                if ((chakramMask & (1 << i)) != 0)
                {
                    actors[i].PatrolX = 2;
                    for (int slot = i; slot < ConfiguredRingSlots; slot += PlayerCapacity)
                        chakrams[slot] = new Chakram { Energy = ChakramEnergy, Controller = i };
                }
                Spawn(i, actors[i].Peltast ? Tuning.Peltast.InventoryCapacity : Tuning.Player.StartingArrows);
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
        if (!InRelay) AdvanceWave();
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

    public void Step(ReadOnlySpan<CoopInput> inputs, bool seeking = true) =>
        Step(inputs, new ShotAssistMode(seeking, seeking));

    public void Step(CoopInput first, CoopInput second, ShotAssistMode assist) =>
        Step(stackalloc CoopInput[] { first, second }, assist);

    public void Step(ReadOnlySpan<CoopInput> inputs, ShotAssistMode assist)
    {
        if (inputs.Length < PlayerCount)
            throw new ArgumentException("Each active player needs one input.", nameof(inputs));
        ClearTickFeedback();
        counters.Tick++;
        if (InRelay && RunEnded)
        {
            StepRelayResult(inputs[0]);
            return;
        }
        if (InRelay && RunTicks <= RoundIntroTicks)
        {
            counters.SlowTicks++;
            return;
        }
        if (RunEnded)
        {
            if ((inputs[0] & RetryRun) == RetryRun)
                RestartRun();
            else if ((inputs[0] & SpawnCommands) == RetryBoss && BossCheckpoint is > 0)
                RestartRun(BossCheckpoint);
            else
                StepCorpses();
            return;
        }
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
            if (!InRun)
                ApplySpawnInput(slot, effective[slot]);
        }
        if (Arena.HasBossTerrain || partCount != 0) PlanBossTerrain();
        for (int slot = 0; slot < PlayerCount; slot++)
        {
            bool wasGuarding = actors[slot].Aiming != 0;
            MoveActor(slot, effective[slot], assist.Launch);
            UpdateGuardWindow(slot, wasGuarding);
        }

        StepEnemies(assist.Launch);
        StepTiles();
        if (SnapshotVersion >= 66) StepHazards();
        if (Tuning.Boss.Collector != null) StepRecovery();
        StepArrows(assist.Flight);
        StepChakrams();
        StepBullets();
        StepCorpses();
        ResolveEncounters();
        if (UsesRevivals) StepRevivals(effective);
        if (InRelay) ResolveRound();
        else if (InRun) ResolveRun();
    }

    private bool Ready(int id)
    {
        ref Actor actor = ref actors[id];
        if (actor.Respawn == 0)
            return true;
        if (id >= PlayerCapacity || ActionTick < actor.Respawn)
            return false;
        int x = Arena.Spawn(id).X * Scale, y = Arena.Spawn(id).Y * Scale;
        int protection = Tuning.Player.Respawn.ProtectionTicks;
        if (UsesRevivals && ReturnByBody(id, protection)) return true;
        if (BodyAt(id, x, y) || InRun && MovementWorld.BlocksActor(y, x, y, false, ActorHeight, ActorWidth))
            return false;
        ReturnPlayer(id, x, y, protection);
        return true;
    }

    private void ReturnPlayer(int id, int x, int y, int protection)
    {
        ref var actor = ref actors[id];
        if (UsesRevivals)
        {
            int index = RevivalBody(id);
            if (UsesBowRevival(id))
            {
                if (CanRecoverEmbeddedArrow(id, index)) CollectArrow(id, index);
                if (actor.Ammo == 0) actor.Ammo = 1;
            }
            if (index >= 0) corpses[index] = default;
            ref var state = ref revivals[id];
            state.DeathTick = state.Progress = state.Donor = state.FallTicks = 0;
            state.GiftTick = 0;
        }
        int ammo = actor.Ammo;
        if (actor.Peltast && Tuning.LegacySpearRefill) ammo = 1;
        if (!actor.Peltast && Tuning.LegacyBowRefill) ammo = Tuning.Player.StartingArrows;
        Spawn(id, ammo);
        if (UsesRevivals) actor.ProtectedUntil = ActionTick + protection;
        actor.X = x;
        actor.Y = y;
        ClearArrowHitHistory(id);
        counters.Respawns++;
    }
}
