using System;
using System.Linq;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Diagnostics;

internal static partial class CoopDiagnostics
{
    private static void CheckFeatherPickup()
    {
        var pieces = new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1Spawn, 40, 100, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2Spawn, 60, 100, 1, 1),
            new ArenaPiece(ArenaPieceKind.SolidBlock, 0, 100, CoopWorld.Width, 10),
            new ArenaPiece(ArenaPieceKind.Feather, 38, 86, 24, 14),
            new ArenaPiece(ArenaPieceKind.Feather, 100, 86, 15, 14, wave: 1),
            new ArenaPiece(ArenaPieceKind.FlyingEye, 130, 44, 1, 1),
            new ArenaPiece(ArenaPieceKind.FlyingEye, 140, 44, 1, 1, wave: 1)
        };
        var disabled = new ArenaDefinition(pieces, pvp: true);
        var enabled = new ArenaDefinition(pieces, pvp: true, wavesEnabled: true);
        if (LevelFiles.Decode(LevelFiles.Encode(disabled)).WavesEnabled ||
            !LevelFiles.Decode(LevelFiles.Encode(enabled)).WavesEnabled ||
            LevelFiles.Fingerprint(disabled).AsSpan().SequenceEqual(LevelFiles.Fingerprint(enabled)) ||
            new CoopWorld(GameplayConfiguration.Current, arena: disabled).Stats.Spawned != 0 ||
            new CoopWorld(GameplayConfiguration.Current, arena: enabled).Stats.Spawned != 1)
            throw new InvalidOperationException("PvP wave toggle did not round trip or control spawning.");
        foreach (bool solo in new[] { false, true })
        {
            var world = new CoopWorld(GameplayConfiguration.Current, solo, enabled);
            var saved = world.InitialSnapshot();
            world.Step(0, 0);
            world.Step(0, 0);
            if (world.HasFeather(0) || world.Actors[0].Wings != 1 || world.Actors[1].Wings != 0)
                throw new InvalidOperationException("The feather did not go to exactly one actor.");
            if ((world.Sounds & WorldSound.PowerUp) == 0 || (world.Sounds & WorldSound.Pickup) != 0)
                throw new InvalidOperationException("Collecting a feather did not play the power-up cue.");
            var consumed = world.InitialSnapshot();
            world.Load(saved);
            if (!world.HasFeather(0))
                throw new InvalidOperationException("Rollback did not restore the feather.");
            world.Step(0, 0);
            world.Step(0, 0);
            if (!world.InitialSnapshot().AsSpan().SequenceEqual(consumed))
                throw new InvalidOperationException("Replaying a feather pickup diverged.");

            while (world.WaveIntroRemaining > 0)
                world.Step(0, 0);
            if (world.HasFeather(1))
                throw new InvalidOperationException("A later-wave feather appeared too early.");
            world.FixtureActors[CoopWorld.FirstFlyer].Respawn = int.MaxValue;
            world.Step(0, 0);
            if (world.Stats.Wave != 2 || world.HasFeather(0) || !world.HasFeather(1))
                throw new InvalidOperationException("Starting a new wave restored a collected feather or hid a newly available one.");

            world.FixtureActors[0].Respawn = world.ActionTick + 1;
            world.Step(0, 0);
            world.Step(0, 0);
            if (world.Actors[0].Respawn != 0 || world.Actors[0].Wings != 0 || world.HasFeather(0) ||
                (world.Sounds & WorldSound.PowerUp) != 0)
                throw new InvalidOperationException("Respawning at a collected feather gave the player wings again.");
        }
        Console.WriteLine("Single-use feathers survived wave transitions, respawn, and rollback in solo and co-op.");
    }

    private static void CheckLevelLayouts()
    {
        const int scale = CoopWorld.Scale;
        var tuning = GameplayConfiguration.Current;
        var source = new ArenaDefinition(new ArenaPiece[]
        {
            new(ArenaPieceKind.Player1Spawn, 40, 70, 1, 1),
            new(ArenaPieceKind.Player2Spawn, 280, 70, 1, 1),
            new(ArenaPieceKind.VerticalPlatform, 96, 85, 30, 10, 50),
            new(ArenaPieceKind.FallingPlatform, 20, 70, 40, 10),
            new(ArenaPieceKind.VerticalPlatform, 240, 75, 30, 10, 20)
        });
        var loaded = LevelFiles.Decode(LevelFiles.Encode(source));
        var world = new CoopWorld(tuning, arena: loaded);
        var restored = new CoopWorld(tuning, arena: source);
        if (!LevelFiles.Fingerprint(source).AsSpan().SequenceEqual(LevelFiles.Fingerprint(loaded)) ||
            world.Actors[0].X != 40 * scale || world.Actors[1].X != 280 * scale)
            throw new InvalidOperationException("Level JSON round trip or player spawns did not match.");
        for (int i = 0; i < 8; i++)
            world.Step(0, 0);
        if (world.Tiles[0].Y != 89 * scale || world.Tiles[2].Y != 79 * scale)
            throw new InvalidOperationException("Both custom moving-platform slots should follow their file paths.");
        restored.Load(world.InitialSnapshot());
        for (int i = 0; i < 90; i++)
        {
            world.Step(0, 0);
            restored.Step(0, 0);
        }
        if (world.Stats.FallenTiles != 1 || !world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
            throw new InvalidOperationException("A falling piece in a custom slot did not survive rollback restoration.");
        var enemyLevel = new ArenaDefinition(source.Pieces.ToArray().Concat(new[]
        {
            new ArenaPiece(ArenaPieceKind.Archer, 55, 155, 1, 1),
            new ArenaPiece(ArenaPieceKind.FlyingEye, 65, 42, 1, 1),
            new ArenaPiece(ArenaPieceKind.BellEye, 164, 50, 1, 1),
            new ArenaPiece(ArenaPieceKind.FlyingEye, 240, 42, 1, 1)
        }));
        var savedEnemies = LevelFiles.Decode(LevelFiles.Encode(enemyLevel));
        foreach (bool solo in new[] { true, false })
        {
            var arena = new CoopWorld(tuning, solo, savedEnemies);
            var enemyRestore = new CoopWorld(tuning, solo, enemyLevel);
            int[] x = { 55, 65, 240, 164 };
            int[] y = { 155, 42, 42, 50 };
            for (int i = 0; i < x.Length; i++)
            {
                var enemy = arena.Actors[CoopWorld.PlayerCapacity + i];
                if (enemy.Respawn != 0 || enemy.X != x[i] * scale || enemy.Y != y[i] * scale)
                    throw new InvalidOperationException("An enemy did not load at its authored position.");
            }
            enemyRestore.Load(arena.InitialSnapshot());
            for (int i = 0; i < 90; i++)
            {
                arena.Step(0, 0);
                enemyRestore.Step(0, 0);
                if (!arena.InitialSnapshot().AsSpan().SequenceEqual(enemyRestore.InitialSnapshot()))
                    throw new InvalidOperationException("Authored enemies diverged after restore.");
            }
        }
        Console.WriteLine("PvE enemy positions survived level serialization and snapshot restore in solo and co-op.");
        Console.WriteLine("Custom level JSON, player spawns, multiple moving platforms and rollback restore passed.");
    }
}
