using System;
using System.Linq;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Diagnostics;

internal static partial class CoopDiagnostics
{
    private static void CheckTeamDamageAndEnemyInteractions()
    {
        const int scale = CoopWorld.Scale;
        foreach (bool teammateDamage in new[] { true, false })
        {
            var preset = GameplayConfiguration.Current;
            var tuning = preset with { Arrows = preset.Arrows with { TeammateDamage = teammateDamage } };

            CoopWorld WithArrow(int owner)
            {
                var arena = new CoopWorld(tuning);
                for (int i = CoopWorld.GroundEnemy; i < arena.Actors.Length; i++)
                    arena.FixtureActors[i].Respawn = int.MaxValue;
                arena.FixtureActors[1].Shield = 1;
                arena.FixtureActors[1].X = 215 * scale;
                arena.FixtureActors[1].Y = 100 * scale;
                arena.FixtureArrows[0] = new CoopWorld.Arrow
                {
                    Mode = 1,
                    Owner = owner,
                    X = 215 * scale,
                    Y = 92 * scale,
                    Vx = tuning.Arrows.ArrowLaunchSpeed * scale / 60,
                    Cleared = 1,
                    Wrapped = 1
                };
                return arena;
            }

            var hit = WithArrow(0);
            var self = WithArrow(1);
            for (int t = 0; t <= tuning.Player.HitGraceTicks; t++)
            {
                hit.Step(0, 0);
                self.Step(0, 0);
            }
            if ((hit.Actors[1].Shield == 0) != teammateDamage || self.Actors[1].Shield != 0)
                throw new InvalidOperationException("Teammate or self-damage did not follow the rules.");

            var catchWorld = WithArrow(0);
            catchWorld.Step(0, CoopInput.Dodge);
            if (catchWorld.Stats.Catches != 1 || catchWorld.Actors[1].Shield == 0)
                throw new InvalidOperationException("Teammate arrow could not be caught.");
        }

        var world = new CoopWorld(GameplayConfiguration.Current, solo: true);
        world.Step(CoopInput.SpawnArcher, 0);
        for (int i = 0; i < world.Actors.Length; i++)
            if (i != CoopWorld.GroundEnemy)
                world.FixtureActors[i].Respawn = int.MaxValue;
        ref var enemy = ref world.FixtureActors[CoopWorld.GroundEnemy];
        enemy.SpawnUntil = 0;
        enemy.X = 46 * scale;
        enemy.Y = 99 * scale + 1;
        enemy.Vy = scale;
        world.FixtureArrows[0] = new CoopWorld.Arrow { Mode = 2, Owner = 0, X = enemy.X, Y = enemy.Y - 8 * scale, Rest = 12 };
        world.Step(0, 0);
        if (world.Tiles[0].Mode != 1 || world.Stats.Pickups != 1 || enemy.Ammo != world.Tuning.Player.StartingArrows + 1)
            throw new InvalidOperationException("Ground enemy did not trigger terrain or pick up an arrow.");
        world.FixtureTiles[0].Mode = 2;
        world.FixtureTiles[0].Y = enemy.Y - (world.BodyHeight(CoopWorld.GroundEnemy, enemy) + CoopWorld.TileSize) * scale;
        world.FixtureTiles[0].Vy = 2 * scale;
        world.Step(0, 0);
        if (enemy.Respawn == 0)
            throw new InvalidOperationException("Falling terrain did not hurt the enemy.");
        Console.WriteLine("Teammate damage on/off, self-hits, teammate catches, and enemy interactions passed.");
    }

    private static void CheckArrowSupports()
    {
        const int scale = CoopWorld.Scale;
        foreach (bool solo in new[] { true, false })
        {
            CoopWorld Arena()
            {
                var arena = new CoopWorld(GameplayConfiguration.Current, solo, MovementChecks.FixtureArena);
                for (int i = 0; i < arena.Actors.Length; i++)
                    arena.FixtureActors[i].Respawn = int.MaxValue;
                return arena;
            }

            var world = Arena();
            world.FixtureArrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 0, X = 45 * scale, Y = 97 * scale, Vy = 4 * scale };
            world.Step(0, 0, seeking: false);
            var attached = world.Arrows[0];
            if (attached.Mode != 2 || attached.SupportTile != 1)
                throw new InvalidOperationException("Arrow failed to attach to the falling platform.");

            world.FixtureTiles[0].Mode = 1;
            world.FixtureTiles[0].Timer = 1;
            var replay = Arena();
            replay.Load(world.InitialSnapshot());
            for (int i = 0; i < 120; i++)
            {
                world.Step(0, 0, seeking: false);
                replay.Step(0, 0, seeking: false);
                if (!world.InitialSnapshot().AsSpan().SequenceEqual(replay.InitialSnapshot()))
                    throw new InvalidOperationException("Restored arrow attachment diverged.");
                var tile = world.Tiles[0];
                var arrow = world.Arrows[0];
                if (tile.Mode == 3)
                {
                    if (arrow.Mode != 1 || arrow.SupportTile != 0 || arrow.Vx != 0 || arrow.Vy != 0)
                        throw new InvalidOperationException("Arrow failed to drop when its platform disappeared.");
                    world.Step(0, 0, seeking: false);
                    if (world.Arrows[0].Vy <= 0)
                        throw new InvalidOperationException("Released arrow did not resume falling.");
                    break;
                }
                if (i == 119 || arrow.Mode != 2 || arrow.Y != tile.Y + attached.SupportOffsetY)
                    throw new InvalidOperationException("Arrow failed to follow the falling platform.");
            }

            world = Arena();
            for (int hit = 0; hit < 3; hit++)
            {
                world.FixtureArrows[hit] = new CoopWorld.Arrow
                { Mode = 1, Owner = 0, X = 107 * scale, Y = (82 + hit * 6) * scale, Vx = 4 * scale };
                var restored = Arena();
                restored.Load(world.InitialSnapshot());
                world.Step(0, 0, seeking: false);
                restored.Step(0, 0, seeking: false);
                bool shatters = hit == 2;
                if (world.Tiles[1].BreakHits != hit + 1 || world.Tiles[1].Mode != (shatters ? 3 : 0) ||
                    world.Arrows[hit].Mode != (shatters ? 1 : 2) ||
                    world.Stats.BrokenTiles != (shatters ? 1 : 0) ||
                    world.Impacts.Count(e => e.Kind == ImpactKind.BreakableShatter) != (shatters ? 1 : 0) ||
                    !world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
                    throw new InvalidOperationException($"Breakable block hit {hit + 1} failed: hits={world.Tiles[1].BreakHits}, block={world.Tiles[1].Mode}, arrow={world.Arrows[hit].Mode}, broken={world.Stats.BrokenTiles}.");
            }
            if (world.Arrows[2].Vx != 0)
                throw new InvalidOperationException("Arrow failed to drop when it broke terrain.");
            world.Step(0, 0, seeking: false);
            if (world.Arrows[0].SupportTile != 0 || world.Arrows[0].Mode != 1 || world.Arrows[2].Vy <= 0)
                throw new InvalidOperationException("Arrows did not fall after breaking terrain.");
        }
        Console.WriteLine("Solo and co-op platform attachment, three-hit breakable blocks, arrow drops, and rollback restore checks passed.");
    }
}
