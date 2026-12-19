using System;
using System.Linq;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Diagnostics;

internal static partial class CoopDiagnostics
{
    private static ArenaDefinition WaveFixture() => new(new[]
    {
        new ArenaPiece(ArenaPieceKind.Player1Spawn, 40, 100, 1, 1, flipped: true),
        new ArenaPiece(ArenaPieceKind.Player2Spawn, 240, 100, 1, 1, flipped: true),
        new ArenaPiece(ArenaPieceKind.SolidBlock, 0, 100, CoopWorld.Width, 10),
        new ArenaPiece(ArenaPieceKind.FlyingEye, 68, 99, 1, 1, flipped: true),
        new ArenaPiece(ArenaPieceKind.FlyingEye, 75, 98, 1, 1, wave: 1, flipped: true),
        new ArenaPiece(ArenaPieceKind.Feather, 120, 86, 15, 14),
        new ArenaPiece(ArenaPieceKind.Feather, 130, 86, 15, 14, wave: 1),
        new ArenaPiece(ArenaPieceKind.JumpPad, 190, 97, 20, 3),
        new ArenaPiece(ArenaPieceKind.JumpPad, 210, 97, 20, 3, wave: 1),
        new ArenaPiece(ArenaPieceKind.HorizontalPlatform, 270, 200, 10, 10, 20, flipped: true),
        new ArenaPiece(ArenaPieceKind.VerticalPlatform, 290, 160, 10, 10, 20, flipped: true)
    });

    private static void CheckSpawnFacing()
    {
        var pieces = WaveFixture().Pieces.ToArray().Concat(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player3Spawn, 200, 180, 1, 1, flipped: true),
            new ArenaPiece(ArenaPieceKind.Player4Spawn, 100, 180, 1, 1, flipped: true),
            new ArenaPiece(ArenaPieceKind.Archer, 110, 85, 1, 1, flipped: true),
            new ArenaPiece(ArenaPieceKind.BellEye, 150, 80, 1, 1, flipped: true)
        });
        var arena = LevelFiles.Decode(LevelFiles.Encode(new ArenaDefinition(pieces)));
        foreach (bool solo in new[] { true, false })
        {
            var world = new CoopWorld(GameplayConfiguration.Current, solo, arena, playerCount: 4);
            for (int slot = 0; slot < world.PlayerCount; slot++)
                if (world.Actors[slot].Facing != ((slot & 1) == 0 ? -1 : 1))
                    throw new InvalidOperationException("A player ignored the authored spawn facing.");
            if (world.Actors[CoopWorld.GroundEnemy].Facing != -1 ||
                world.Actors[CoopWorld.FirstFlyer].Facing != -1 ||
                world.Actors[CoopWorld.BellEye].Facing != -1)
                throw new InvalidOperationException("An enemy ignored the authored spawn facing.");

            world.FixtureActors[0].Facing = 1;
            world.FixtureActors[0].Respawn = 1;
            var snapshot = world.InitialSnapshot();
            var inputs = new CoopInput[world.PlayerCount];
            for (int i = 0; i < 4; i++)
                world.Step(inputs);
            if (world.Actors[0].Facing != -1 || world.Actors[0].Respawn != 0)
                throw new InvalidOperationException("A respawning player lost the authored spawn facing.");
            var respawned = world.InitialSnapshot();
            world.Load(snapshot);
            for (int i = 0; i < 4; i++)
                world.Step(inputs);
            if (!world.InitialSnapshot().AsSpan().SequenceEqual(respawned))
                throw new InvalidOperationException("Player spawn facing diverged after rollback.");
        }
        if (ArenaDefinition.Default.SpawnFacing(0) != 1 || ArenaDefinition.Default.SpawnFacing(1) != -1 ||
            ArenaDefinition.Default.SpawnFacing(2) != 1 || ArenaDefinition.Default.SpawnFacing(3) != -1)
            throw new InvalidOperationException("A level without authored facing lost its default directions.");
        Console.WriteLine("Player and enemy spawn facing survived level serialization, respawn, and rollback in solo and co-op.");
    }

    private static void CheckEnemyWaves()
    {
        var tuning = GameplayConfiguration.Current;
        var pieces = WaveFixture().Pieces.ToArray().Where(p => !ArenaDefinition.IsEnemySpawn(p.Kind)).ToList();
        for (int i = 0; i < CoopWorld.EnemyCapacity; i++)
            pieces.Add(new ArenaPiece(ArenaPieceKind.Archer, 18 + i * 24, 60, 1, 1));
        pieces.Add(new ArenaPiece(ArenaPieceKind.BellEye, 160, 80, 1, 1, wave: 1));
        var arena = LevelFiles.Decode(LevelFiles.Encode(new ArenaDefinition(pieces)));
        var world = new CoopWorld(tuning, arena: arena, playerCount: 4);
        if (world.WaveEnemiesRemaining != CoopWorld.EnemyCapacity || world.HasSpawnSlot(CoopInput.SpawnFlyingEye) ||
            world.FixtureActors.Take(4).Any(a => a.Respawn != 0 || a.Ammo != tuning.Player.StartingArrows) ||
            world.FixtureActors.Skip(4).Any(a => a.Kind != ArenaPieceKind.Archer))
            throw new InvalidOperationException("Wave did not fill the shared enemy pool with four active players.");

        if (world.WaveIntroRemaining != CoopWorld.WaveIntroTicks || world.IsTangible(CoopWorld.GroundEnemy))
            throw new InvalidOperationException("Wave one did not start with an intangible introduction.");
        if (!world.HasFeather(0) || world.HasFeather(1) || !world.HasJumpPad(0) || world.HasJumpPad(1) ||
            world.TileRect(0).X != 290 || world.TileRect(1).Y != 180)
            throw new InvalidOperationException("Level round-trip lost wave items or platform direction.");
        world.FixtureArrows[1] = new CoopWorld.Arrow
        {
            Mode = 3,
            Owner = 0,
            PendingTarget = CoopWorld.GroundEnemy,
            PendingUntil = 1
        };
        for (int tick = 0; tick < CoopWorld.WaveIntroTicks; tick++)
            world.Step(new CoopInput[4]);
        if (world.ActionTick != 60 || world.Stats.Hits != 0 || !world.IsTangible(CoopWorld.GroundEnemy))
            throw new InvalidOperationException("The two-second intro did not advance at half speed or let arrows through fading enemies.");
        if (world.TileRect(0).X != 280 || world.TileRect(1).Y != 170)
            throw new InvalidOperationException("Flipped moving platforms did not traverse their paths in reverse.");

        var blockedSpawn = new CoopWorld(tuning, arena: arena, playerCount: 2);
        blockedSpawn.FixtureStats.Tick = CoopWorld.WaveIntroTicks - 1;
        blockedSpawn.FixtureStats.SlowTicks = CoopWorld.WaveIntroTicks / 2;
        blockedSpawn.FixtureActors[0].X = blockedSpawn.Actors[CoopWorld.GroundEnemy].X;
        blockedSpawn.FixtureActors[0].Y = blockedSpawn.Actors[CoopWorld.GroundEnemy].Y;
        blockedSpawn.Step(0, 0);
        if (blockedSpawn.IsTangible(CoopWorld.GroundEnemy))
            throw new InvalidOperationException("An enemy materialized inside a player.");
        blockedSpawn.FixtureActors[0].Y += 30 * CoopWorld.Scale;
        blockedSpawn.Step(0, 0);
        if (!blockedSpawn.IsTangible(CoopWorld.GroundEnemy))
            throw new InvalidOperationException("An enemy did not materialize after the player cleared its spawn.");

        for (int slot = CoopWorld.PlayerCapacity; slot < world.Actors.Length; slot++)
            world.FixtureActors[slot].Respawn = int.MaxValue;
        const int reused = CoopWorld.BellEye;
        world.FixtureArrows[0] = new CoopWorld.Arrow
        {
            Mode = 3,
            Owner = 0,
            PendingTarget = reused,
            PendingUntil = 20,
            SeekTarget = reused + 1,
            HitMask = 1 << reused,
            X = 200 * CoopWorld.Scale
        };
        world.FixtureTiles[0].HitMask = 1 << reused;
        var restored = new CoopWorld(tuning, arena: arena, playerCount: 4);
        restored.Load(world.InitialSnapshot());
        var inputs = new CoopInput[] { 0, 0, CoopInput.Right, CoopInput.Left };
        world.Step(inputs);
        restored.Step(inputs);
        var boss = world.Actors[reused];
        if (world.Stats.Wave != 2 || world.WaveEnemiesRemaining != 1 ||
            boss.Kind != ArenaPieceKind.BellEye || boss.Health != tuning.Enemies.BellEye.Health || boss.Generation != 2 ||
            world.Arrows[0].Mode == 3 || world.Arrows[0].SeekTarget > 0 ||
            (world.Arrows[0].HitMask & (1 << reused)) != 0 || (world.Tiles[0].HitMask & (1 << reused)) != 0 ||
            !world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
            throw new InvalidOperationException("Reused enemy slot retained stale state or diverged after restore.");
        if (world.WaveIntroRemaining != CoopWorld.WaveIntroTicks || world.IsTangible(reused))
            throw new InvalidOperationException("Later waves must use the same introduction.");
        if (!world.HasFeather(0) || !world.HasFeather(1) || !world.HasJumpPad(0) || !world.HasJumpPad(1))
            throw new InvalidOperationException("The second wave did not keep first-wave items and add its own.");
        for (int tick = 0; tick < CoopWorld.WaveIntroTicks; tick++)
        {
            world.Step(inputs);
            restored.Step(inputs);
        }
        if (!world.IsTangible(reused) || !world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
            throw new InvalidOperationException("Wave fade or slow motion diverged after restore.");
        // A temporarily absent body can now hold an encounter open. Defeat
        // the final boss through its real damage and completion path.
        ref var eye = ref world.FixtureActors[reused];
        eye.Health = 1;
        world.FixtureArrows[0] = new CoopWorld.Arrow
        {
            Mode = 1, Owner = 0, Cleared = 1, X = eye.X, Y = eye.Y + CoopWorld.Scale, Vy = -4 * CoopWorld.Scale
        };
        world.Step(inputs, seeking: false);
        if (world.Boss(reused).Stage != EncounterStage.Completed)
            throw new InvalidOperationException("Defeated boss did not complete its encounter.");
        world.Step(inputs);
        if (!world.WavesCleared || !world.HasJumpPad(0) || !world.HasJumpPad(1))
            throw new InvalidOperationException("Clearing the final wave did not complete the encounter.");
        Console.WriteLine("Four player starts, 12 shared enemy slots, wave completion, and slot reuse after restore passed.");
    }
}
