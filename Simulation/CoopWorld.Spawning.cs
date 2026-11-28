using System;

namespace Tower;

public sealed partial class CoopWorld
{
    private const CoopInput SpawnCommands = CoopInput.SpawnArcher | CoopInput.SpawnFlyer | CoopInput.SpawnBellEye;
    private static readonly ArenaPoint[] SpawnLocations =
    {
        new(46, 75), new(72, 88), new(123, 80), new(165, 105),
        new(198, 84), new(254, 78), new(87, 135), new(224, 142),
        new(128, 201), new(230, 211)
    };

    public bool HasSpawnSlot(CoopInput command) => command is CoopInput.SpawnArcher or CoopInput.SpawnFlyer or CoopInput.SpawnBellEye
        && FindEnemySlot(SpawnKind(command)) >= 0;

    private static ArenaPieceKind SpawnKind(CoopInput command) => command switch
    {
        CoopInput.SpawnArcher => ArenaPieceKind.Archer,
        CoopInput.SpawnFlyer => ArenaPieceKind.Flyer,
        _ => ArenaPieceKind.BellEye
    };

    private int FindEnemySlot(ArenaPieceKind kind)
    {
        int preferred = kind switch
        {
            ArenaPieceKind.Archer => GroundEnemy,
            ArenaPieceKind.Flyer => Actors[FirstFlyer].Respawn != int.MaxValue ? FirstFlyer + 1 : FirstFlyer,
            _ => BellEye
        };
        if (EnemySlotAvailable(preferred))
            return preferred;
        for (int id = PlayerCapacity; id < Actors.Length; id++)
            if (EnemySlotAvailable(id))
                return id;
        return -1;
    }

    private bool EnemySlotAvailable(int id) =>
        Actors[id].Respawn == int.MaxValue && BellEyeDeathFrame(Actors[id]) < 0;

    private void ApplySpawnInput(int player, CoopInput input)
    {
        var commands = input & SpawnCommands;
        var pressed = commands & ~(CoopInput)previousSpawnInputs[player];
        previousSpawnInputs[player] = (int)commands;
        if ((pressed & CoopInput.SpawnArcher) != 0)
            SpawnEnemy(ArenaPieceKind.Archer, player);
        if ((pressed & CoopInput.SpawnFlyer) != 0)
            SpawnEnemy(ArenaPieceKind.Flyer, player);
        if ((pressed & CoopInput.SpawnBellEye) != 0)
            SpawnEnemy(ArenaPieceKind.BellEye, player);
    }

    private void SpawnEnemy(ArenaPieceKind kind, int player)
    {
        int id = FindEnemySlot(kind);
        if (id < 0)
            return;

        int start = Noise(1, (uint)(id - PlayerCapacity + 2 + player * 6), 0xB13C65D1) % SpawnLocations.Length;
        var (width, height) = kind == ArenaPieceKind.Archer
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

    public bool WavesCleared => Arena.WavesEnabled && Arena.WaveCount > 0 && Stats.Wave > Arena.WaveCount;
    public int WaveEnemiesRemaining
    {
        get
        {
            int alive = 0;
            for (int id = PlayerCapacity; id < Actors.Length; id++)
                if (Actors[id].Respawn == 0 && Actors[id].SpawnWave != 0)
                    alive++;
            return alive;
        }
    }

    private void AdvanceWave()
    {
        if (!Arena.WavesEnabled || WaveIntroRemaining != 0 || Arena.WaveCount == 0 || WavesCleared || WaveEnemiesRemaining != 0)
            return;
        if (Stats.Wave == Arena.WaveCount)
        {
            Stats.Wave++;
            return;
        }

        int needed = 0, free = 0;
        foreach (var spawn in Arena.Enemies)
            if (spawn.Wave == Stats.Wave)
                needed++;
        for (int id = PlayerCapacity; id < Actors.Length; id++)
            if (EnemySlotAvailable(id))
                free++;
        if (free < needed)
            return;

        Stats.Wave++;
        Stats.WaveIntroUntil = Tick + WaveIntroTicks;
        foreach (var spawn in Arena.Enemies)
            if (spawn.Wave == Stats.Wave - 1)
                PlaceEnemy(FindEnemySlot(spawn.Kind), spawn.Kind,
                    new ArenaPoint(spawn.Bounds.X, spawn.Bounds.Y), Stats.Wave, spawn.SpawnFacing);
    }

    private void PlaceEnemy(int id, ArenaPieceKind kind, ArenaPoint location, int wave, int facing = 1)
    {
        int x = location.X * Scale, y = location.Y * Scale;
        Actors[id] = new Actor { X = x, Y = y, Facing = facing, PatrolX = x, PatrolY = y, Kind = kind,
            Generation = Actors[id].Generation + 1, SpawnWave = wave, SpawnStart = Tick,
            SpawnUntil = wave == 0 ? Tick + DebugSpawnFadeTicks : Stats.WaveIntroUntil,
            Ammo = kind == ArenaPieceKind.Archer ? Tuning.Player.StartingArrows : 0,
            Health = kind == ArenaPieceKind.BellEye ? Tuning.Enemies.BellEye.Health : 1 };
        ClearArrowHitHistory(id);
        foreach (ref var tile in Tiles.AsSpan())
            tile.HitMask &= ~(1 << id);
        Stats.Spawned++;
    }

    private void KeepOverlappingSpawnsIntangible()
    {
        for (int id = PlayerCapacity; id < Actors.Length; id++)
        {
            ref var actor = ref Actors[id];
            if (actor.Respawn != 0 || actor.SpawnUntil != Tick)
                continue;
            int width = BodyWidth(id), height = BodyHeight(id, actor);
            if (SpawnOccupied(actor.X, actor.Y, width, height, except: id, tangibleOnly: true) ||
                MovementWorld.BlocksActor(actor.Y, actor.X, actor.Y, false, height, width))
                actor.SpawnUntil++;
        }
    }

    private bool SpawnOccupied(int x, int y, int width, int height, int except = -1, bool tangibleOnly = false)
    {
        for (int i = 0; i < Actors.Length; i++)
        {
            var other = Actors[i];
            int dy = Difference(y, other.Y, Height);
            if (i != except && other.Respawn == 0 && (!tangibleOnly || IsTangible(i)) && Math.Abs(Difference(x, other.X, Width)) < (width + BodyWidth(i)) * Scale / 2 &&
                dy > -height * Scale && dy < BodyHeight(i, other) * Scale)
                return true;
        }
        return false;
    }
}
