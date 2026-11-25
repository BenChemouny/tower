using System;

namespace Tower;

public sealed partial class CoopWorld
{
    private const CoopInput SpawnCommands = CoopInput.SpawnArcher | CoopInput.SpawnFlyer | CoopInput.SpawnFlying5;
    private static readonly ArenaPoint[] SpawnLocations =
    {
        new(46, 75), new(72, 88), new(123, 80), new(165, 105),
        new(198, 84), new(254, 78), new(87, 135), new(224, 142),
        new(128, 201), new(230, 211)
    };

    public bool HasSpawnSlot(CoopInput command) => command switch
    {
        CoopInput.SpawnArcher => Actors[GroundEnemy].Respawn == int.MaxValue,
        CoopInput.SpawnFlyer => Actors[FirstFlyer].Respawn == int.MaxValue || Actors[FirstFlyer + 1].Respawn == int.MaxValue,
        CoopInput.SpawnFlying5 => Actors[Flying5].Respawn == int.MaxValue,
        _ => false
    };

    private void ApplySpawnInput(int player, CoopInput input)
    {
        var commands = input & SpawnCommands;
        var pressed = commands & ~(CoopInput)previousSpawnInputs[player];
        previousSpawnInputs[player] = (int)commands;
        if ((pressed & CoopInput.SpawnArcher) != 0)
            SpawnEnemy(GroundEnemy, player);
        if ((pressed & CoopInput.SpawnFlyer) != 0)
            SpawnEnemy(Actors[FirstFlyer].Respawn == int.MaxValue ? FirstFlyer : FirstFlyer + 1, player);
        if ((pressed & CoopInput.SpawnFlying5) != 0)
            SpawnEnemy(Flying5, player);
    }

    private void SpawnEnemy(int id, int player)
    {
        if (Actors[id].Respawn != int.MaxValue)
            return;

        int start = Noise(1, (uint)(id + player * ActorCount), 0xB13C65D1) % SpawnLocations.Length;
        int height = BodyHeight(id, default);
        int width = BodyWidth(id);
        for (int offset = 0; offset < SpawnLocations.Length; offset++)
        {
            var location = SpawnLocations[(start + offset) % SpawnLocations.Length];
            int x = location.X * Scale, y = location.Y * Scale;
            if (BlocksActor(y, x, y, false, height, width) || SpawnOccupied(x, y, width, height))
                continue;
            PlaceEnemy(id, location);
            return;
        }
    }

    private void SpawnLevelEnemies()
    {
        int flyer = FirstFlyer;
        foreach (var spawn in Arena.Enemies)
        {
            int id = spawn.Kind switch
            {
                ArenaPieceKind.Archer => GroundEnemy,
                ArenaPieceKind.Flyer => flyer++,
                _ => Flying5
            };
            PlaceEnemy(id, new ArenaPoint(spawn.Bounds.X, spawn.Bounds.Y));
        }
    }

    private void PlaceEnemy(int id, ArenaPoint location)
    {
        int x = location.X * Scale, y = location.Y * Scale;
        Actors[id] = new Actor { X = x, Y = y, Facing = 1, PatrolX = x, PatrolY = y,
            Ammo = id == GroundEnemy ? Tuning.StartingArrows : 0, Health = id == Flying5 ? Tuning.Flying5Health : 1 };
        ClearArrowHitHistory(id);
        Stats.Spawned++;
    }

    private bool SpawnOccupied(int x, int y, int width, int height)
    {
        for (int i = 0; i < Actors.Length; i++)
        {
            var other = Actors[i];
            int dy = Difference(y, other.Y, Height);
            if (other.Respawn == 0 && Math.Abs(Difference(x, other.X, Width)) < (width + BodyWidth(i)) * Scale / 2 &&
                dy > -height * Scale && dy < BodyHeight(i, other) * Scale)
                return true;
        }
        return false;
    }
}
