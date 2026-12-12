using System;
using System.Linq;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Diagnostics;

internal static partial class CoopDiagnostics
{
    private static void CheckWideArenaWrap()
    {
        const int s = CoopWorld.Scale;
        var arena = new ArenaDefinition(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1Spawn, 100, 60, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2Spawn, 200, 60, 1, 1)
        });
        foreach (int direction in new[] { -1, 1 })
        {
            var world = new CoopWorld(GameplayConfiguration.Current, arena: arena);
            int edge = direction > 0 ? CoopWorld.Width * s - s : s;
            world.FixtureActors[0].X = edge;
            world.FixtureArrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 1, X = edge, Y = 130 * s, Vx = direction * 3 * s };
            var restored = new CoopWorld(GameplayConfiguration.Current, arena: arena);
            restored.Load(world.InitialSnapshot());
            CoopInput dodge = CoopInput.Dodge | (direction > 0 ? CoopInput.Right : CoopInput.Left);
            for (int tick = 0; tick < 24; tick++)
            {
                world.Step(tick == 0 ? dodge : 0, 0, seeking: false);
                restored.Step(tick == 0 ? dodge : 0, 0, seeking: false);
                if (tick == 0)
                {
                    bool Across(int x) => direction > 0 ? x < 8 * s : x >= (CoopWorld.Width - 8) * s;
                    if (world.Stats.Wraps == 0 || world.Arrows[0].Wrapped == 0 ||
                        !Across(world.Actors[0].X) || !Across(world.Arrows[0].X))
                        throw new InvalidOperationException("Player and arrow did not cross the new horizontal wrap seam.");
                }
                if (!world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
                    throw new InvalidOperationException($"Wide-arena rollback diverged on wrap step {tick + 1}.");
            }
        }
        Console.WriteLine("Players and arrows crossed the 420-pixel seam in both directions with byte-identical rollback.");
    }

    private static void CheckFallingPlatformCrush()
    {
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true);
        for (int i = 1; i < world.Actors.Length; i++)
            world.FixtureActors[i].Respawn = int.MaxValue;
        world.FixtureActors[0].Shield = 0;
        world.FixtureTiles[0].Mode = 1;
        world.FixtureTiles[0].Timer = 1;
        for (int i = 0; i < 30; i++)
            world.Step(0, 0);
        if (world.Stats.Hits != 0 || world.Actors[0].Respawn != 0)
            throw new InvalidOperationException("Falling with the platform hurt its rider.");
        Console.WriteLine("A falling platform does not hurt an actor falling with it.");
    }

    private static void CheckMovingTerrainAndSpawning()
    {
        const int scale = CoopWorld.Scale;
        var tuning = GameplayConfiguration.Current;
        var world = new CoopWorld(tuning, solo: true, arena: MovementChecks.FixtureArena);
        for (int i = CoopWorld.GroundEnemy; i < world.Actors.Length; i++)
            if (world.Actors[i].Respawn == 0)
                throw new InvalidOperationException("An enemy spawned by default.");
        world.Step(CoopInput.SpawnFlyingEye, 0);
        var copy = new CoopWorld(tuning, solo: true, arena: MovementChecks.FixtureArena);
        copy.Load(world.InitialSnapshot());
        world.Step(CoopInput.SpawnFlyingEye, 0);
        copy.Step(CoopInput.SpawnFlyingEye, 0);
        if (world.Stats.Spawned != 1 || !world.InitialSnapshot().AsSpan().SequenceEqual(copy.InitialSnapshot()))
            throw new InvalidOperationException("A held spawn request repeated or diverged after restore.");

        world = new CoopWorld(tuning, solo: true, arena: MovementChecks.FixtureArena);
        world.FixtureActors[0].X = 45 * scale;
        world.FixtureActors[0].Y = 146 * scale;
        world.FixtureArrows[0] = new CoopWorld.Arrow
        {
            Mode = 2,
            Owner = 0,
            X = 35 * scale,
            Y = 150 * scale,
            SupportTile = 3,
            SupportOffsetX = scale,
            SupportOffsetY = 4 * scale
        };
        for (int i = 0; i < 4; i++)
            world.Step(0, 0);
        if (world.Actors[0].X != 47 * scale || world.Arrows[0].X != 37 * scale)
            throw new InvalidOperationException("A moving platform did not carry its rider and arrow.");

        world = new CoopWorld(tuning, solo: true, arena: MovementChecks.FixtureArena);
        world.FixtureActors[0].Shield = 1;
        world.FixtureStats.Tick = 140;
        world.FixtureTiles[3].Y = 160 * scale;
        world.FixtureActors[0].X = 160 * scale;
        world.FixtureActors[0].Y = 160 * scale;
        for (int i = 0; i < 10; i++)
            world.Step(0, 0);
        if (world.Stats.Crushed != 1 || world.Actors[0].Respawn == 0)
            throw new InvalidOperationException("A moving platform did not crush its shielded rider against the ceiling.");

        world = new CoopWorld(tuning, solo: true, arena: MovementChecks.FixtureArena);
        world.Step(CoopInput.SpawnArcher, 0);
        ref var enemy = ref world.FixtureActors[CoopWorld.GroundEnemy];
        enemy.SpawnUntil = 0;
        enemy.X = 46 * scale;
        enemy.Y = 180 * scale;
        // Start after the horizontal platform has moved clear of the drop lane.
        world.FixtureStats.Tick = 64;
        world.FixtureTiles[2].X = 66 * scale;
        enemy.CatchStop = 8;
        world.FixtureTiles[0].Mode = 2;
        world.FixtureTiles[0].Y = (170 - world.ActorHeight) * scale;
        world.FixtureTiles[0].Vy = 2 * scale;
        for (int i = 0; i < 12; i++)
            world.Step(0, 0);
        if (world.Stats.Crushed != 1 || enemy.Respawn != int.MaxValue ||
            world.Tiles[0].Mode != 3 || world.Stats.BrokenTiles == 0)
            throw new InvalidOperationException("A falling platform did not crush its target and break against the floor.");
        for (int i = 0; i < 150; i++)
            world.Step(0, 0);
        if (enemy.Respawn != int.MaxValue)
            throw new InvalidOperationException("A single-life enemy respawned.");
        Console.WriteLine("Moving platforms, crushes, falling-block impacts, and single-life spawn rollback checks passed.");
    }

    private static void CheckPermanentTerrainRemoval()
    {
        const int scale = CoopWorld.Scale;
        foreach (bool solo in new[] { true, false })
        {
            var world = new CoopWorld(GameplayConfiguration.Current, solo, MovementChecks.FixtureArena);
            for (int i = 1; i < world.Actors.Length; i++)
                world.FixtureActors[i].Respawn = int.MaxValue;

            ref var player = ref world.FixtureActors[0];
            player.X = 46 * scale;
            player.Y = 96 * scale + 1;
            for (int tick = 0; tick < 30 && world.Tiles[0].Mode == 0; tick++)
                world.Step(0, 0);
            if (world.Tiles[0].Mode != 1 || player.Y >= world.Tiles[0].Y)
                throw new InvalidOperationException("A fractional landing did not arm the falling platform.");

            player.X = 160 * scale;
            player.Y = 130 * scale;
            for (int hit = 0; hit < 3; hit++)
            {
                world.FixtureArrows[hit] = new CoopWorld.Arrow
                { Mode = 1, Owner = 0, X = 107 * scale, Y = (82 + hit * 6) * scale, Vx = 4 * scale };
                world.Step(0, 0);
            }
            for (int tick = 0; tick < 120 && world.Tiles[0].Mode != 3; tick++)
                world.Step(0, 0);
            if (world.Tiles[0].Mode != 3 || world.Tiles[1].Mode != 3 || world.Stats.FallenTiles != 1)
                throw new InvalidOperationException("Falling and breakable platforms were not removed.");

            player.Respawn = world.Tick + 1;
            var restored = new CoopWorld(GameplayConfiguration.Current, solo, MovementChecks.FixtureArena);
            restored.Load(world.InitialSnapshot());
            for (int tick = 0; tick < 360; tick++)
            {
                world.Step(0, 0);
                restored.Step(0, 0);
                if (world.Tiles[0].Mode != 3 || world.Tiles[1].Mode != 3 ||
                    !world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
                    throw new InvalidOperationException("Removed terrain respawned or diverged after rollback.");
            }
            if (world.Stats.Respawns == 0)
                throw new InvalidOperationException("Terrain check did not exercise a player respawn.");
        }
        Console.WriteLine("Falling and breakable platforms stay gone after player respawn and rollback in solo and co-op.");
    }
}
