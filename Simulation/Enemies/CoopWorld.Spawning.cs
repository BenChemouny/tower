using System;
using System.Collections.Immutable;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private const CoopInput SpawnCommands = CoopInput.SpawnArcher | CoopInput.SpawnFlyingEye | CoopInput.SpawnBellEye;
    private static readonly ImmutableArray<ArenaPoint> SpawnLocations =
    [
        new(46, 75), new(72, 88), new(123, 80), new(165, 105),
        new(198, 84), new(254, 78), new(87, 135), new(224, 142),
        new(128, 201), new(230, 211)
    ];

    public bool HasSpawnSlot(CoopInput command) => command is CoopInput.SpawnArcher or CoopInput.SpawnFlyingEye or CoopInput.SpawnBellEye
        && FindEnemySlot(SpawnKind(command)) >= 0;

    private static ArenaPieceKind SpawnKind(CoopInput command) => command switch
    {
        CoopInput.SpawnArcher => ArenaPieceKind.Archer,
        CoopInput.SpawnFlyingEye => ArenaPieceKind.FlyingEye,
        _ => ArenaPieceKind.BellEye
    };

    private int FindEnemySlot(ArenaPieceKind kind)
    {
        int preferred = kind switch
        {
            ArenaPieceKind.Archer or ArenaPieceKind.ArmorArcher => GroundEnemy,
            ArenaPieceKind.FlyingEye => actors[FirstFlyer].Respawn != int.MaxValue ? FirstFlyer + 1 : FirstFlyer,
            _ => BellEye
        };
        if (EnemySlotAvailable(preferred))
            return preferred;
        for (int id = PlayerCapacity; id < actors.Length; id++)
            if (EnemySlotAvailable(id))
                return id;
        return -1;
    }

    private bool EnemySlotAvailable(int id) =>
        !EncounterPending(id) && actors[id].Respawn == int.MaxValue && BellEyeDefeatAge(actors[id]) < 0;

    private void ApplySpawnInput(int player, CoopInput input)
    {
        var commands = input & SpawnCommands;
        var pressed = commands & ~(CoopInput)previousSpawnInputs[player];
        previousSpawnInputs[player] = (int)commands;
        if ((pressed & CoopInput.SpawnArcher) != 0)
            SpawnEnemy(ArenaPieceKind.Archer, player);
        if ((pressed & CoopInput.SpawnFlyingEye) != 0)
            SpawnEnemy(ArenaPieceKind.FlyingEye, player);
        if ((pressed & CoopInput.SpawnBellEye) != 0)
            SpawnEnemy(ArenaPieceKind.BellEye, player);
    }

    private void SpawnEnemy(ArenaPieceKind kind, int player)
    {
        int id = FindEnemySlot(kind);
        if (id < 0)
            return;

        int start = Noise(1, (uint)(id - PlayerCapacity + 2 + player * 6), 0xB13C65D1) % SpawnLocations.Length;
        var (width, height) = ArenaDefinition.IsArcher(kind)
            ? (ActorWidth, ActorHeight) : ArenaDefinition.EnemySpawnSize(kind);
        for (int offset = 0; offset < SpawnLocations.Length; offset++)
        {
            var location = SpawnLocations[(start + offset) % SpawnLocations.Length];
            int x = location.X * Scale, y = location.Y * Scale;
            if (MovementWorld.BlocksActor(y, x, y, false, height, width) || SpawnOccupied(x, y, width, height))
                continue;
            PlaceEnemy(id, kind, location, 0);
            return;
        }
    }

    public bool WavesCleared => Arena.WavesEnabled && Arena.WaveCount > 0 && counters.Wave > Arena.WaveCount;
    public int WaveEnemiesRemaining
    {
        get
        {
            int alive = 0;
            for (int id = PlayerCapacity; id < actors.Length; id++)
                if ((actors[id].Respawn == 0 || EncounterPending(id)) && actors[id].SpawnWave != 0)
                    alive++;
            return alive;
        }
    }

    private void AdvanceWave()
    {
        if (!Arena.WavesEnabled || WaveIntroRemaining != 0 || Arena.WaveCount == 0 || WavesCleared || WaveEnemiesRemaining != 0)
            return;
        if (counters.Wave == Arena.WaveCount)
        {
            counters.Wave++;
            return;
        }

        int needed = 0, free = 0;
        foreach (var spawn in Arena.Enemies)
            if (spawn.Wave == counters.Wave)
                needed++;
        for (int id = PlayerCapacity; id < actors.Length; id++)
            if (EnemySlotAvailable(id))
                free++;
        if (free < needed)
            return;

        counters.Wave++;
        counters.WaveIntroUntil = Tick + WaveIntroTicks;
        if (InRun && !InRelay && counters.Wave > 1)
            for (int slot = 0; slot < PlayerCount; slot++)
                if (actors[slot].Respawn == int.MaxValue)
                    actors[slot].Respawn = ActionTick;
        foreach (var spawn in Arena.Enemies)
            if (spawn.Wave == counters.Wave - 1)
                PlaceEnemy(FindEnemySlot(spawn.Kind), spawn.Kind,
                    new ArenaPoint(spawn.Bounds.X, spawn.Bounds.Y), counters.Wave, spawn.SpawnFacing, spawn.SpawnDelayTicks, spawn.Boss, spawn.BossLink);
    }

    private void PlaceEnemy(int id, ArenaPieceKind kind, ArenaPoint location, int wave, int facing = 1, int delay = 0, BossMode boss = default, int link = 0)
    {
        int x = location.X * Scale, y = location.Y * Scale;
        // Reserve delayed slots with the rest of the wave. The existing snapshot stores both activation times.
        actors[id] = new Actor
        {
            X = x,
            Y = y,
            Facing = facing,
            PatrolX = x,
            PatrolY = y,
            Kind = kind,
            Generation = actors[id].Generation + 1,
            SpawnWave = wave,
            SpawnStart = delay == 0 ? Tick : counters.WaveIntroUntil + delay,
            SpawnUntil = wave == 0 ? Tick + DebugSpawnFadeTicks : counters.WaveIntroUntil + delay,
            Ammo = ArenaDefinition.IsArcher(kind) ? Tuning.Player.StartingArrows : 0,
            Health = kind == ArenaPieceKind.BellEye ? Tuning.Enemies.BellEye.Health : 1
        };
        InitializeBoss(id, boss, link);
        ClearArrowHitHistory(id);
        // An old shot belongs to the previous generation of this enemy slot.
        if (!Tuning.LegacyProjectileSafety)
            foreach (ref var bullet in bullets.AsSpan())
                if (bullet.Expires != 0 && bullet.Owner == id)
                {
                    bullet.Owner = -1;
                    bullet.ContactMask &= ~Bullet.AtMuzzle;
                }
        foreach (ref var tile in tiles.AsSpan())
            tile.HitMask &= ~(1 << id);
        counters.Spawned++;
    }

    private void KeepOverlappingSpawnsIntangible()
    {
        for (int id = PlayerCapacity; id < actors.Length; id++)
        {
            ref var actor = ref actors[id];
            if (actor.Respawn != 0 || actor.SpawnUntil != Tick || actor.Kind is ArenaPieceKind.Colossus or ArenaPieceKind.Collector)
                continue;
            int width = BodyWidth(id), height = BodyHeight(id, actor);
            if (SpawnOccupied(actor.X, actor.Y, width, height, except: id, tangibleOnly: true) ||
                MovementWorld.BlocksActor(actor.Y, actor.X, actor.Y, false, height, width))
                actor.SpawnUntil++;
        }
    }

    private bool SpawnOccupied(int x, int y, int width, int height, int except = -1, bool tangibleOnly = false)
    {
        for (int i = 0; i < actors.Length; i++)
        {
            var other = actors[i];
            int dy = Difference(y, other.Y, Height);
            if (other.Kind is not (ArenaPieceKind.Colossus or ArenaPieceKind.Collector) && i != except && other.Respawn == 0 && (!tangibleOnly || IsTangible(i)) && Math.Abs(Difference(x, other.X, Width)) < (width + BodyWidth(i)) * Scale / 2 &&
                dy > -height * Scale && dy < BodyHeight(i, other) * Scale)
                return true;
        }
        return false;
    }
}
