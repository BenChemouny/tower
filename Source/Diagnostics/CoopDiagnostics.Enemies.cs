using System;
using System.Collections.Generic;
using System.Linq;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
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

    private static void CheckFlyerBullets()
    {
        const int s = CoopWorld.Scale, flyer = CoopWorld.FirstFlyer;
        var arena = new ArenaDefinition(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1Spawn, 100, 100, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2Spawn, 220, 100, 1, 1),
            new ArenaPiece(ArenaPieceKind.SolidBlock, 0, 100, CoopWorld.Width, 10),
            new ArenaPiece(ArenaPieceKind.SolidBlock, 110, 80, 10, 20)
        });
        foreach (bool solo in new[] { true, false })
        {
            CoopWorld Create() => new(GameplayConfiguration.Current, solo, arena);
            var world = Create();
            world.FixtureActors[0].Shield = 1;
            world.FixtureActors[flyer] = new CoopWorld.Actor
            {
                Kind = ArenaPieceKind.FlyingEye,
                X = 70 * s,
                Y = 95 * s,
                Health = 1,
                Facing = -1,
                FlyerAttackTick = 1
            };
            for (int tick = 1; tick <= 15; tick++)
            {
                world.Step(0, 0);
                if (world.FixtureBullets.Any(b => b.Expires != 0))
                    throw new InvalidOperationException("A Flying Eye fired before the fourth shooting frame.");
            }
            var saved = world.InitialSnapshot();
            world.Step(0, 0);
            var shot = world.FixtureBullets.Single(b => b.Expires != 0);
            if (EnemyAnimation.FlyerShotFrame(world, world.Actors[flyer]) != 3 || shot.X / s != 73 || shot.Y / s != 90 ||
                shot.Vx <= 0 || world.FixtureArrows.Any(a => a.Mode != 0))
                throw new InvalidOperationException("The fourth shooting frame did not release a bullet from the Flying Eye's eye.");
            var replayed = Create();
            replayed.Load(saved);
            replayed.Step(0, 0);
            if (!world.InitialSnapshot().AsSpan().SequenceEqual(replayed.InitialSnapshot()))
                throw new InvalidOperationException("Rolling back a Flying Eye shot changed the bullet state.");
            for (int i = 0; i < 12; i++)
                world.Step(0, 0);
            if (world.FixtureBullets.Any(b => b.Expires != 0) || world.Actors[0].Shield != 0 || world.Actors[0].Respawn != 0)
                throw new InvalidOperationException("A shield did not absorb the bullet.");

            CoopWorld Incoming()
            {
                var test = Create();
                test.FixtureBullets[0] = new CoopWorld.Bullet { X = 106 * s, Y = 90 * s, Vx = -3 * s, Expires = 100 };
                return test;
            }

            var dash = Incoming();
            int ammo = dash.Actors[0].Ammo;
            var incoming = dash.InitialSnapshot();
            dash.Step(CoopInput.Dodge | CoopInput.Right, 0);
            if (dash.Bullets[0].Expires != 0 || dash.Actors[0].Shield != 0 || dash.Actors[0].Ammo != ammo ||
                dash.Stats.Hits != 0 || dash.Stats.Catches != 0 || dash.Stats.Pickups != 0)
                throw new InvalidOperationException("Dashing did not destroy the bullet cleanly.");
            var destroyed = dash.InitialSnapshot();
            dash.Load(incoming);
            dash.Step(CoopInput.Dodge | CoopInput.Right, 0);
            if (!dash.InitialSnapshot().AsSpan().SequenceEqual(destroyed))
                throw new InvalidOperationException("Dash destruction changed after rollback.");

            var crossing = Incoming();
            crossing.FixtureActors[0].Shield = 0;
            crossing.Step(CoopInput.Dodge | CoopInput.Up, 0);
            if (crossing.Bullets[0].Expires != 0 || crossing.Actors[0].Respawn != 0 || crossing.Stats.Hits != 0)
                throw new InvalidOperationException("A moving bullet hurt an unshielded player during a dash.");

            var preset = GameplayConfiguration.Current;
            var swept = new CoopWorld(preset with { Player = preset.Player with { ActorWidthPixels = 3, DodgeSpeed = 8 * s } }, solo, arena);
            swept.FixtureBullets[0] = new CoopWorld.Bullet { X = 104 * s, Y = 90 * s, Vx = -s, Expires = 100 };
            swept.Step(CoopInput.Dodge | CoopInput.Right, 0);
            if (swept.Actors[0].X != 108 * s || swept.Bullets[0].Expires != 0 || swept.Stats.Hits != 0)
                throw new InvalidOperationException("A fast dash skipped a bullet between its start and end positions.");

            var damage = Incoming();
            damage.FixtureActors[0].Shield = 0;
            damage.Step(0, 0);
            if (damage.Actors[0].Respawn == 0 || damage.Bullets[0].Expires != 0)
                throw new InvalidOperationException("A bullet did not damage an unshielded player and disappear.");
            if (damage.Impacts.Count(impact => impact.Kind == ImpactKind.BulletImpact) != 1)
                throw new InvalidOperationException("A player hit did not report one bullet impact.");

            var wall = Create();
            wall.FixtureBullets[0] = new CoopWorld.Bullet { X = 109 * s, Y = 90 * s, Vx = 3 * s, Expires = 100 };
            wall.Step(0, 0);
            if (wall.Bullets[0].Expires != 0)
                throw new InvalidOperationException("A wall did not absorb the bullet.");
            var wallImpact = wall.Impacts.Single(impact => impact.Kind == ImpactKind.BulletImpact);
            if (wallImpact.X != 110 * s || wallImpact.Y != 90 * s)
                throw new InvalidOperationException("A wall burst was reported away from the contact point.");

            CheckBulletFeedback(FeedbackFrame.Capture(wall), Incoming());
        }
        CheckFlyerSightAndTuning(arena);
        CheckFlyerShotVariation();
        Console.WriteLine("Flying Eye fourth-frame release, variable intervals, shield and terrain impacts, dash destruction, and rollback passed.");
    }

    private static void CheckBulletFeedback(FeedbackFrame wall, CoopWorld world)
    {
        var view = new ArenaFeedback(new GameFeelTuning(), world.Tuning);
        var timeline = new CoopFeedback();
        void Present(FeedbackFrame frame) => view.Apply(frame, world);
        int PinkPixels() => view.Particles.Count(p => p.Color == ArenaView.BulletColor && p.Size == 1 && !p.Dust);

        // A dash prediction destroys the bullet, but the corrected input never touches it.
        world.FixtureBullets[0].Vx = Math.Abs(world.Bullets[0].Vx);
        var saved = world.InitialSnapshot();
        world.Step(CoopInput.Dodge | CoopInput.Right, 0);
        var dash = FeedbackFrame.Capture(world);
        if (dash.Impacts.Count(impact => impact.Kind == ImpactKind.BulletImpact) != 1)
            throw new InvalidOperationException("A dash did not report exactly one bullet impact.");
        view.ApplyMotion(dash.Impacts);
        timeline.Record(dash);
        timeline.Present(world.Tick, 0, 0, Present);
        if (PinkPixels() != 0)
            throw new InvalidOperationException("A predicted bullet burst played before confirmation.");
        world.Load(saved);
        world.Step(0, 0);
        timeline.Record(FeedbackFrame.Capture(world));
        timeline.Present(world.Tick, dash.Tick, 0, Present);
        if (PinkPixels() != 0)
            throw new InvalidOperationException("A rolled-back bullet burst was still presented.");

        timeline.Reset();
        timeline.Record(dash);
        world.Load(saved);
        world.Step(CoopInput.Dodge | CoopInput.Right, 0);
        timeline.Record(FeedbackFrame.Capture(world));
        timeline.Present(world.Tick, dash.Tick, 0, Present);
        timeline.Record(dash);
        timeline.Present(world.Tick, dash.Tick, 0, Present);
        if (PinkPixels() != 5)
            throw new InvalidOperationException("A regenerated dash impact did not present exactly one pink burst.");

        timeline.Record(wall with { Tick = dash.Tick + 1 });
        timeline.Present(dash.Tick + 1, dash.Tick + 1, 0, Present);
        if (PinkPixels() != 10)
            throw new InvalidOperationException("A later bullet impact did not add its own burst.");
    }

    private static void CheckFlyerShotVariation()
    {
        const int s = CoopWorld.Scale, variation = 12, interval = 120, frameTicks = 5;
        var tuning = GameplayConfiguration.Current with
        {
            Enemies = new EnemyTuning
            {
                FlyingEye = new FlyingEyeTuning
                {
                    MovementSpeedPixelsPerSecond = 0,
                    ShotIntervalTicks = interval,
                    ShotIntervalVariationTicks = variation,
                    ShootingFrameTicks = frameTicks
                }
            }
        };
        var arena = new ArenaDefinition(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1Spawn, 160, 180, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2Spawn, 250, 180, 1, 1),
            new ArenaPiece(ArenaPieceKind.SolidBlock, 0, 180, CoopWorld.Width, 10)
        });
        var world = new CoopWorld(tuning, arena: arena);
        const int first = CoopWorld.FirstFlyer;
        for (int i = 0; i < 2; i++)
            world.FixtureActors[first + i] = new CoopWorld.Actor
            {
                Kind = ArenaPieceKind.FlyingEye,
                Facing = 1,
                Health = 1,
                X = (110 + 14 * i) * s,
                Y = 175 * s,
                FlyerAttackTick = 1,
                Generation = 1
            };
        world.FixtureActors[0].ProtectedUntil = 1000;
        while (world.Tick < 30)
            world.Step(0, 0);
        var restored = new CoopWorld(tuning, arena: arena);
        restored.Load(world.InitialSnapshot());
        world.Step(0, 0);
        restored.Step(0, 0);
        int left = world.Actors[first].FlyerAttackTick, right = world.Actors[first + 1].FlyerAttackTick;
        if (left == right || new[] { left, right }.Any(tick => Math.Abs(tick - 1 - interval) > variation) ||
            !world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
            throw new InvalidOperationException("Flying Eye intervals did not vary by spawn identity or survive restore.");
        int before = world.Stats.EnemyShots;
        int release = Math.Min(left, right) + 3 * frameTicks;
        while (world.Tick < release - 1)
            world.Step(0, 0);
        if (world.Stats.EnemyShots != before)
            throw new InvalidOperationException("A varied Flying Eye interval fired before its fourth frame.");
        world.Step(0, 0);
        int shooter = left < right ? first : first + 1;
        if (world.Stats.EnemyShots != before + 1 || EnemyAnimation.FlyerShotFrame(world, world.Actors[shooter]) != 3)
            throw new InvalidOperationException("A varied Flying Eye interval did not fire on its fourth frame.");
    }

    private static void CheckFlyerSightAndTuning(ArenaDefinition arena)
    {
        const int s = CoopWorld.Scale, flyer = CoopWorld.FirstFlyer;
        CoopWorld Create(int targetX, int range)
        {
            var tuning = GameplayConfiguration.Current with
            {
                Enemies = new EnemyTuning
                {
                    FlyingEye = new FlyingEyeTuning
                    {
                        BulletSpeedPixelsPerSecond = 90,
                        MovementSpeedPixelsPerSecond = 0,
                        ShootingFrameTicks = 2,
                        ShootingRangePixels = range,
                        ShotIntervalTicks = 24,
                        ShotIntervalVariationTicks = 0,
                        ReactionTicks = 4
                    }
                }
            };
            var world = new CoopWorld(tuning, solo: true, arena: arena);
            world.FixtureActors[0].X = targetX * s;
            world.FixtureActors[flyer] = new CoopWorld.Actor
            {
                Kind = ArenaPieceKind.FlyingEye,
                Facing = 1,
                Health = 1,
                X = 70 * s,
                Y = 96 * s,
                FlyerAttackTick = 1
            };
            return world;
        }

        foreach (var scenario in new[] { Create(130, 80), Create(100, 20) })
        {
            for (int tick = 0; tick < 15; tick++)
            {
                scenario.Step(0, 0);
                if (EnemyAnimation.FlyerShotFrame(scenario, scenario.Actors[flyer]) != -1 || scenario.Stats.EnemyShots != 0)
                    throw new InvalidOperationException("A Flying Eye wound up for a blocked or out-of-range target.");
            }
        }

        var blockedAtRelease = Create(100, 80);
        blockedAtRelease.Step(0, 0);
        blockedAtRelease.FixtureActors[0].X = 130 * s;
        while (blockedAtRelease.Tick < 7)
            blockedAtRelease.Step(0, 0);
        if (blockedAtRelease.Stats.EnemyShots != 0)
            throw new InvalidOperationException("A Flying Eye fired after its target moved behind a wall.");

        var clear = Create(100, 80);
        clear.FixtureActors[0].ProtectedUntil = 32;
        while (clear.Tick < 6) clear.Step(0, 0);
        if (clear.Stats.EnemyShots != 0)
            throw new InvalidOperationException("Custom shooting frames did not control the windup.");
        clear.Step(0, 0);
        if (EnemyAnimation.FlyerShotFrame(clear, clear.Actors[flyer]) != 3 || clear.FixtureBullets.Single(b => b.Expires != 0).Vx != 384)
            throw new InvalidOperationException("Custom frame or bullet speed was ignored.");
        while (clear.Tick < 30) clear.Step(0, 0);
        if (clear.Stats.EnemyShots != 1)
            throw new InvalidOperationException("The Flying Eye fired again before its configured interval.");
        clear.Step(0, 0);
        if (clear.Stats.EnemyShots != 2)
            throw new InvalidOperationException("The Flying Eye did not fire again at its configured interval.");
    }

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
        world.FixtureActors[reused].Respawn = int.MaxValue;
        world.Step(inputs);
        if (!world.WavesCleared || !world.HasJumpPad(0) || !world.HasJumpPad(1))
            throw new InvalidOperationException("Clearing the final wave did not complete the encounter.");
        Console.WriteLine("Four player starts, 12 shared enemy slots, wave completion, and slot reuse after restore passed.");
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

    private static void CheckBellEye()
    {
        var tuning = GameplayConfiguration.Current;
        var bell = tuning.Enemies.BellEye;
        const int s = CoopWorld.Scale, id = CoopWorld.BellEye;
        const int bellX = 160, bellY = 80, floorY = 160;
        CoopWorld Create(bool solo, int playerX, bool blocked = false, int secondX = 370, bool walled = false)
        {
            var pieces = new List<ArenaPiece>
            {
                new(ArenaPieceKind.Player1Spawn, playerX, floorY, 1, 1),
                new(ArenaPieceKind.Player2Spawn, secondX, floorY, 1, 1),
                new(ArenaPieceKind.SolidBlock, 0, floorY, CoopWorld.Width, 10),
            };
            if (blocked)
                pieces.Add(new ArenaPiece(ArenaPieceKind.Glass, 100, 108, 120, 10));
            if (walled)
                pieces.Add(new ArenaPiece(ArenaPieceKind.SolidBlock, bellX + 18, bellY - 50, 10, 60));
            var world = new CoopWorld(tuning, solo, new ArenaDefinition(pieces));
            world.FixtureActors[0].ProtectedUntil = world.FixtureActors[1].ProtectedUntil = int.MaxValue;
            world.FixtureActors[id] = new CoopWorld.Actor
            {
                Kind = ArenaPieceKind.BellEye,
                Health = bell.Health,
                Generation = 1,
                X = bellX * s,
                Y = bellY * s,
                PatrolX = bellX * s,
                PatrolY = bellY * s
            };
            return world;
        }

        var clear = Create(true, bellX);
        var encoded = LevelFiles.Encode(new ArenaDefinition(clear.Arena.Pieces.ToArray().Append(
            new ArenaPiece(ArenaPieceKind.BellEye, bellX, bellY, 1, 1))));
        if (!LevelFiles.Encode(LevelFiles.Decode(encoded.Replace("BellEye", "Flying5"))).Equals(encoded, StringComparison.Ordinal))
            throw new InvalidOperationException("A legacy Flying5 level did not migrate to BellEye.");

        foreach (bool solo in new[] { true, false })
        {
            var world = Create(solo, 320);
            ref var enemy = ref world.FixtureActors[id];
            enemy.FlyerAttackTick = enemy.StaggerUntil = 100;
            var armoredHits = new (int X, int Y, int Vx, int Vy)[]
            {
                (bellX - 19, bellY - 15, 4, 0), // Left wall
                (bellX + 19, bellY - 15, -4, 0), // Right wall
                (bellX, bellY - 31, 0, 4), // Crown
                (bellX + 11, bellY + 1, 0, -4), // Underside outside the eye
            };
            foreach (var (x, y, vx, vy) in armoredHits)
            {
                enemy.X = bellX * s;
                enemy.Y = bellY * s;
                world.FixtureArrows[0] = new CoopWorld.Arrow
                { Mode = 1, Owner = 0, Cleared = 1, X = x * s, Y = y * s, Vx = vx * s, Vy = vy * s };
                world.Step(0, 0, seeking: false);
                if (enemy.Health != bell.Health || world.Stats.Hits != 0 || world.Arrows[0].Ricochet != 4 ||
                    world.Arrows[0].Vx != -Math.Sign(vx) * Math.Max(Math.Abs(vx) * s * 40 / 100, 72 * s / 60) ||
                    Math.Sign(world.Arrows[0].Vy) != (y > bellY ? 1 : -1) ||
                    (world.Sounds & WorldSound.Shield) == 0)
                    throw new InvalidOperationException("BellEye armor took damage or failed to deflect a shot.");

                var restored = Create(solo, 320);
                restored.Load(world.InitialSnapshot());
                var heldArmorArrow = world.Arrows[0];
                for (int tick = 0; tick < 10; tick++)
                {
                    world.Step(0, 0, seeking: false);
                    restored.Step(0, 0, seeking: false);
                    if ((tick == 0 && world.Arrows[0].Y != heldArmorArrow.Y) ||
                        (tick == 1 && world.Arrows[0].Y == heldArmorArrow.Y))
                        throw new InvalidOperationException("BellEye armor ricochet did not pause and rebound.");
                    if (!world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
                        throw new InvalidOperationException("BellEye armor shove diverged after rollback.");
                }
                int dx = enemy.X - bellX * s, dy = enemy.Y - bellY * s;
                if (vx != 0 && Math.Abs(world.Arrows[0].X - heldArmorArrow.X) < 9 * s)
                    throw new InvalidOperationException("BellEye armor rebound lost its horizontal travel too quickly.");
                int distance = Math.Max(Math.Abs(dx), Math.Abs(dy));
                if (Math.Sign(dx) != Math.Sign(vx) || Math.Sign(dy) != Math.Sign(vy) ||
                    distance < 3 * s || distance > 4 * s || enemy.Vx != 0 || enemy.Vy != 0)
                    throw new InvalidOperationException("BellEye armor shove did not move and settle in the hit direction.");
            }
            enemy.StaggerUntil = 0;

            for (int hit = 1; hit <= bell.Health; hit++)
            {
                while (world.BellEyeRecovery(enemy).Phase != CoopWorld.BellEyeRecoveryPhase.Exposed)
                    world.Step(0, 0, seeking: false);
                // Keep the eye fixed for a contact test, including an entry across the vertical seam.
                enemy.Y = enemy.PatrolY = hit == 1 ? 0 : bellY * s;
                enemy.X = enemy.PatrolX = bellX * s;
                enemy.StaggerUntil = world.ActionTick + 2;
                world.FixtureArrows[0] = new CoopWorld.Arrow
                { Mode = 1, Owner = 0, Cleared = 1, X = enemy.X, Y = enemy.Y + s, Vy = -4 * s };
                var restored = Create(solo, 320);
                restored.Load(world.InitialSnapshot());
                world.Step(0, 0, seeking: false);
                restored.Step(0, 0, seeking: false);
                bool defeated = hit == bell.Health;
                var arrow = world.Arrows[0];
                if (enemy.Health != bell.Health - hit || (enemy.Respawn != 0) != defeated ||
                    arrow.Ricochet != (defeated ? 0 : 3) ||
                    (defeated ? arrow.Vy != -4 * s : arrow.Vy <= 0) ||
                    (world.Sounds & WorldSound.BellEyeWeakHit) == 0 || arrow.ImpactHoldUntil != world.ActionTick + 3 ||
                    (world.Sounds & WorldSound.Shield) != 0 ||
                    (defeated ? EnemyAnimation.BellEyeDeathFrame(world, enemy) != 0 :
                        world.BellEyeRecovery(enemy) != (CoopWorld.BellEyeRecoveryPhase.Closing, 0) ||
                        !EnemyAnimation.BellEyePose(world, id, enemy).Flash) ||
                    !world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
                    throw new InvalidOperationException($"BellEye underside hit {hit} diverged or resolved incorrectly.");
            }
            int deathTicks = CoopWorld.BellEyeDefeatTicks;
            var heldArrow = world.Arrows[0];
            var holdReplay = Create(solo, 320);
            holdReplay.Load(world.InitialSnapshot());
            for (int age = 1; age <= deathTicks; age++)
            {
                world.Step(0, 0, seeking: false);
                holdReplay.Step(0, 0, seeking: false);
                if (!world.InitialSnapshot().AsSpan().SequenceEqual(holdReplay.InitialSnapshot()) ||
                    (age <= 2 && world.Arrows[0].Y != heldArrow.Y) || (age == 3 && world.Arrows[0].Y == heldArrow.Y))
                    throw new InvalidOperationException("Lethal BellEye shot did not hold and resume deterministically.");
                if (EnemyAnimation.BellEyeDeathFrame(world, enemy) != (age == deathTicks ? -1 : age / EnemyAnimation.BellEyeFrameTicks))
                    throw new InvalidOperationException("BellEye death clip did not advance and expire.");
            }
        }

        if (bell.Health >= 2)
        {
            var world = Create(true, 320);
            world.Step(0, 0, seeking: false);
            ref var enemy = ref world.FixtureActors[id];
            enemy.FlyerAttackTick = world.ActionTick;
            enemy.FlyerTarget = 1;
            StrikeUnderside(world);
            world.Step(0, 0, seeking: false);
            int hitTick = world.ActionTick;
            if (enemy.FlyerTarget != 0 || enemy.Health != bell.Health - 1)
                throw new InvalidOperationException("BellEye did not interrupt its volley and start closing on hit.");

            int openingStart = bell.EyeClosingTicks + bell.EyeClosedTicks;
            int exposedAt = openingStart + bell.EyeOpeningTicks;
            var restored = Create(true, 320);
            restored.Load(world.InitialSnapshot());
            for (int age = 1; age <= exposedAt; age++)
            {
                var expected = age < bell.EyeClosingTicks ? CoopWorld.BellEyeRecoveryPhase.Closing :
                    age < openingStart ? CoopWorld.BellEyeRecoveryPhase.Armored :
                    age < exposedAt ? CoopWorld.BellEyeRecoveryPhase.Opening : CoopWorld.BellEyeRecoveryPhase.Exposed;

                if (age == 1 || age == bell.EyeClosingTicks || age == exposedAt - 1 || age == exposedAt)
                {
                    var shot = Create(true, 320);
                    shot.Load(world.InitialSnapshot());
                    StrikeUnderside(shot);
                    shot.Step(0, 0, seeking: false);
                    var target = shot.Actors[id];
                    bool weak = expected is CoopWorld.BellEyeRecoveryPhase.Closing or CoopWorld.BellEyeRecoveryPhase.Exposed;
                    if (target.Health != enemy.Health - (weak ? 1 : 0) ||
                        (!weak && shot.Arrows[0].Ricochet != 4) ||
                        (expected == CoopWorld.BellEyeRecoveryPhase.Closing &&
                            target.BellEyeRecoveryStart != enemy.BellEyeRecoveryStart))
                        throw new InvalidOperationException($"BellEye underside resolved incorrectly at recovery tick {age}.");
                }

                world.Step(0, 0, seeking: false);
                restored.Step(0, 0, seeking: false);
                if (world.ActionTick != hitTick + age || world.BellEyeRecovery(enemy).Phase != expected ||
                    !world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
                    throw new InvalidOperationException($"BellEye eye phase diverged at recovery tick {age}.");
            }

            static void StrikeUnderside(CoopWorld world)
            {
                ref var enemy = ref world.FixtureActors[id];
                enemy.Vx = enemy.Vy = 0;
                enemy.StaggerUntil = world.ActionTick + 2;
                world.FixtureArrows[0] = new CoopWorld.Arrow
                    { Mode = 1, Owner = 0, Cleared = 1, X = enemy.X, Y = enemy.Y + s, Vy = -4 * s };
            }
            Console.WriteLine("BellEye shutter boundaries, underside ricochets, volley interruption, and rollback passed.");
        }

        foreach (var (entry, vx, side, weak) in new[]
        {
            (0, 0, false, true), (0, 4, false, true), (0, -4, false, true),
            (9, 4, false, true), (-9, -4, false, true),
            (11, 4, false, false), (-11, -4, false, false),
            (-19, 4, true, false), (19, -4, true, false)
        })
        {
            var moving = Create(true, 320);
            moving.FixtureActors[id].Vx = s;
            moving.FixtureActors[id].StaggerUntil = 100;
            int x = bellX + 1 + entry - (side ? 0 : Math.Sign(vx));
            moving.FixtureArrows[0] = new CoopWorld.Arrow
            {
                Mode = 1,
                Cleared = 1,
                X = x * s,
                Y = (bellY + (side ? -8 : 2)) * s,
                Vx = vx * s,
                Vy = -4 * s
            };
            var restored = Create(true, 320);
            restored.Load(moving.InitialSnapshot());
            for (int tick = 0; tick < 6; tick++)
            {
                moving.Step(0, 0, seeking: false);
                restored.Step(0, 0, seeking: false);
                if (tick == 0 && (moving.Actors[id].X != (bellX + 1) * s ||
                    moving.Actors[id].Health != bell.Health - (weak ? 1 : 0) ||
                    moving.Arrows[0].Ricochet != (weak ? 3 : 4) ||
                    (moving.Sounds & WorldSound.BellEyeWeakHit) != (weak ? WorldSound.BellEyeWeakHit : WorldSound.None)))
                    throw new InvalidOperationException($"BellEye moving angle hit misclassified at entry {entry}, vx {vx}.");
                if (!moving.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
                    throw new InvalidOperationException("BellEye moving angle hit diverged after rollback.");
            }
        }

        var walled = Create(true, 320, walled: true);
        walled.FixtureActors[id].StaggerUntil = 100;
        walled.FixtureArrows[0] = new CoopWorld.Arrow
        { Mode = 1, Cleared = 1, X = (bellX - 19) * s, Y = (bellY - 15) * s, Vx = 4 * s };
        walled.Step(0, 0, seeking: false);
        walled.Step(0, 0, seeking: false);
        if (walled.Actors[id].X != bellX * s || walled.Arrows[0].Ricochet != 4)
            throw new InvalidOperationException("BellEye's armor shove clipped into a wall.");

        foreach (var hidden in new[] { Create(true, 320), Create(true, bellX, blocked: true) })
        {
            byte[] start = hidden.InitialSnapshot();
            var positions = new HashSet<(int, int)>();
            for (int i = 0; i < 200; i++)
            {
                hidden.Step(0, 0, seeking: false);
                var enemy = hidden.Actors[id];
                positions.Add((enemy.X, enemy.Y));
                if (enemy.FlyerTarget != 0 || hidden.Stats.EnemyShots != 0 ||
                    Math.Abs(enemy.X - bellX * s) > 12 * s || Math.Abs(enemy.Y - bellY * s) > 5 * s)
                    throw new InvalidOperationException("BellEye fired through cover, out of range, or drifted outside its patrol.");
            }
            byte[] end = hidden.InitialSnapshot();
            hidden.Load(start);
            for (int i = 0; i < 200; i++)
                hidden.Step(0, 0, seeking: false);
            if (!hidden.InitialSnapshot().AsSpan().SequenceEqual(end) ||
                bell.MovementSpeedPixelsPerSecond != 0 && (positions.Count < 10 || !positions.Any(p => p.Item1 % s != 0)))
                throw new InvalidOperationException("BellEye's fixed-point noise patrol did not reproduce after rollback.");
        }

        clear.Step(0, 0, seeking: false);
        int windup = clear.ActionTick;
        int nextAttack = windup + CoopWorld.BellEyeLastPulse + bell.CooldownTicks;
        for (int i = 0; i < 26; i++)
            clear.Step(0, 0, seeking: false);
        byte[] checkpoint = clear.InitialSnapshot();
        var replayed = Create(true, bellX);
        replayed.Load(checkpoint);
        for (int i = 0; i < 12; i++)
            replayed.Step(CoopInput.Right | CoopInput.Dodge, 0, seeking: false);
        if (replayed.Stats.EnemyShots != 5 || replayed.FixtureBullets[0].Vx <= 0)
            throw new InvalidOperationException("BellEye did not reaim after predicted player movement.");
        replayed.Load(checkpoint);
        while (clear.ActionTick < nextAttack)
        {
            int before = clear.Stats.EnemyShots;
            clear.Step(0, 0, seeking: false);
            replayed.Step(0, 0, seeking: false);
            int age = clear.ActionTick - windup;
            bool pulse = age is 36 or 51 or 66;
            if ((clear.Stats.EnemyShots - before) != (pulse ? 5 : 0) ||
                !clear.InitialSnapshot().AsSpan().SequenceEqual(replayed.InitialSnapshot()))
                throw new InvalidOperationException("BellEye pulse, projectile state, or cooldown diverged on corrected replay.");
            if (pulse)
            {
                var rays = clear.FixtureBullets.Where(b => b.Born == clear.ActionTick).Select(b => b.Vx).Order().ToArray();
                if (rays.Length != 5 || rays[2] != 0 || rays[0] >= rays[1] || rays[0] != -rays[4] || rays[1] != -rays[3])
                    throw new InvalidOperationException("BellEye did not emit a symmetric five-shot cone.");
            }
        }
        if (clear.Actors[id].FlyerAttackTick != nextAttack || EnemyAnimation.BellEyeShootFrame(clear, clear.Actors[id]) != 0)
            throw new InvalidOperationException("BellEye did not reacquire after cooldown.");

        var lostTarget = Create(false, bellX, secondX: 195);
        lostTarget.Step(0, 0, seeking: false);
        for (int age = 1; age <= CoopWorld.BellEyeLastPulse; age++)
        {
            if (age == 20)
                lostTarget.FixtureActors[0].X = 210 * s;
            if (age == 21)
                lostTarget.FixtureActors[0].X = 310 * s;
            if (age == 49)
                lostTarget.FixtureActors[0].X = 110 * s;
            if (age == 50)
                lostTarget.FixtureActors[0].X = 0;
            if (age == 66)
                lostTarget.FixtureActors[0].SpawnUntil = int.MaxValue;
            lostTarget.Step(0, 0, seeking: false);
            int pulses = age < 36 ? 0 : age < 51 ? 1 : age < 66 ? 2 : 3;
            if (lostTarget.Stats.EnemyShots != pulses * 5 || lostTarget.Actors[id].FlyerTarget != 1)
                throw new InvalidOperationException("BellEye dropped a committed volley or switched targets.");
            if (age is 36 or 51 or 66)
            {
                var center = lostTarget.FixtureBullets.First(b => b.Born == lostTarget.ActionTick);
                if (Math.Sign(center.Vx) != (age == 36 ? 1 : -1))
                    throw new InvalidOperationException("BellEye did not fire toward its target's last in-range position.");
            }
        }

        // Falling past half the arena height makes the shortest route flip upward.
        var fallingTarget = Create(true, bellX);
        fallingTarget.Step(0, 0, seeking: false);
        int fallingWindup = fallingTarget.ActionTick;
        for (int age = 1; age <= CoopWorld.BellEyeLastPulse; age++)
        {
            if (age >= 20)
            {
                ref var player = ref fallingTarget.FixtureActors[0];
                player.Y = (200 + (age - 20) * 2) % CoopWorld.Height * s;
                player.Vy = 0;
            }
            fallingTarget.Step(0, 0, seeking: false);
            if (age is 36 or 51 or 66)
            {
                var rays = fallingTarget.FixtureBullets.Where(b => b.Born == fallingWindup + age).ToArray();
                if (rays.Length != 5 || rays.Any(b => b.Vy <= 0))
                    throw new InvalidOperationException("BellEye flipped its volley when the target fell past the wrap midpoint.");
            }
        }
        Console.WriteLine("BellEye armor and shove, wrapped weak point, death, noise patrol, visibility, cone pulses, cooldown, and corrected rollback passed.");
    }
}
