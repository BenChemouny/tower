using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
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

    private static void CheckGlassAndCrusher()
    {
        const int s = CoopWorld.Scale;
        const int warningTicks = 7;
        var tuning = GameplayConfiguration.Current with
        {
            Tiles = GameplayConfiguration.Current.Tiles with { Crusher = new CrusherTuning { WarningTicks = warningTicks } }
        };
        ArenaDefinition Layout(CrusherTrigger trigger, int travel = 80) => LevelFiles.Decode(LevelFiles.Encode(new ArenaDefinition(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1Spawn, 38, 120, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2Spawn, 250, 120, 1, 1),
            new ArenaPiece(ArenaPieceKind.SolidBlock, 0, 120, CoopWorld.Width, 10),
            new ArenaPiece(ArenaPieceKind.Glass, 60, 80, 10, 40),
            new ArenaPiece(ArenaPieceKind.Crusher, 110, 45, 20, 10, travel, trigger: trigger)
        })));
        foreach (bool solo in new[] { true, false })
        {
            var glass = new CoopWorld(GameplayConfiguration.Current, solo, Layout(CrusherTrigger.Both));
            glass.Step(CoopInput.Shoot | CoopInput.Right, 0, seeking: false);
            glass.Step(CoopInput.Right, 0, seeking: false);
            for (int tick = 0; tick < 25; tick++)
                glass.Step(CoopInput.Right, 0, seeking: false);
            if (glass.Actors[0].X > 56 * s || !glass.FixtureArrows.Any(a => a.Mode == 1 && a.X > 70 * s))
                throw new InvalidOperationException("Glass did not stop the player and pass the arrow.");
            glass.FixtureBullets[0] = new CoopWorld.Bullet { X = 59 * s, Y = 105 * s, Vx = 3 * s, Expires = 1000 };
            glass.Step(0, 0, seeking: false);
            if (glass.Bullets[0].Expires != 0)
                throw new InvalidOperationException("Glass did not stop a Flying Eye bullet.");

            var arena = Layout(CrusherTrigger.Bodies);
            var crusher = new CoopWorld(tuning, solo, arena);
            if (arena.Dynamic[0].Trigger != CrusherTrigger.Bodies || crusher.CrusherLane(0).Bottom != 120)
                throw new InvalidOperationException("Crusher trigger mode or floor-limited lane did not survive level serialization.");
            crusher.FixtureActors[0].X = 120 * s;
            crusher.Step(0, 0);
            if (crusher.Tiles[0].Crusher != CoopWorld.CrusherPhase.Warning || crusher.TileRect(0).Y != 45 ||
                crusher.Tiles[0].Timer != warningTicks)
                throw new InvalidOperationException("Crusher did not warn before dropping.");
            var copy = new CoopWorld(tuning, solo, arena);
            copy.Load(crusher.InitialSnapshot());
            bool crushed = false, reachedFloor = false;
            for (int tick = 0; tick < 100; tick++)
            {
                crusher.Step(0, 0);
                copy.Step(0, 0);
                if (!crusher.InitialSnapshot().AsSpan().SequenceEqual(copy.InitialSnapshot()))
                    throw new InvalidOperationException("Crusher changed during rollback resimulation.");
                if ((tick < warningTicks - 1 && crusher.TileRect(0).Y != 45) ||
                    (tick == warningTicks - 1 && crusher.TileRect(0).Y != 51))
                    throw new InvalidOperationException("Crusher did not start dropping at the configured warning tick.");
                crushed |= crusher.Stats.Crushed == 1 && crusher.Actors[0].Respawn != 0;
                reachedFloor |= crusher.TileRect(0).Bottom == 120 && crusher.Tiles[0].Crusher == CoopWorld.CrusherPhase.Holding;
            }
            if (!crushed || !reachedFloor || crusher.TileRect(0).Y != 45 || crusher.Tiles[0].Crusher != CoopWorld.CrusherPhase.Idle)
                throw new InvalidOperationException("Crusher did not crush, stop at the floor, and reset.");
        }

        foreach (var trigger in new[] { CrusherTrigger.Both, CrusherTrigger.Arrows, CrusherTrigger.Bodies })
        {
            var world = new CoopWorld(tuning, solo: true, arena: Layout(trigger));
            if (trigger == CrusherTrigger.Arrows)
            {
                world.FixtureActors[0].X = 120 * s;
                world.Step(0, 0, seeking: false);
                if (world.Tiles[0].Crusher != CoopWorld.CrusherPhase.Idle)
                    throw new InvalidOperationException("A body tripped an arrows-only crusher.");
                world.FixtureActors[0].X = 38 * s;
            }
            world.FixtureArrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 0, X = 109 * s, Y = 70 * s, Vx = 3 * s };
            world.Step(0, 0, seeking: false);
            bool warned = world.Tiles[0].Crusher == CoopWorld.CrusherPhase.Warning;
            if (warned != (trigger != CrusherTrigger.Bodies))
                throw new InvalidOperationException("The crusher ignored its configured arrow trigger.");
        }

        var immediate = new CoopWorld(tuning with
        {
            Tiles = tuning.Tiles with
            { Crusher = tuning.Tiles.Crusher with { WarningTicks = 0 } }
        }, solo: true, arena: Layout(CrusherTrigger.Bodies));
        immediate.FixtureActors[0].X = 120 * s;
        immediate.Step(0, 0);
        if (immediate.Tiles[0].Crusher != CoopWorld.CrusherPhase.Slamming || immediate.Tiles[0].Timer != 0 ||
            (immediate.Sounds & WorldSound.CrusherWarning) != 0)
            throw new InvalidOperationException("A zero-tick warning still entered the warning phase.");
        immediate.Step(0, 0);
        if (immediate.TileRect(0).Y != 51)
            throw new InvalidOperationException("A zero-tick warning stalled the Crusher.");
        CheckCrusherFeedback(tuning, Layout(CrusherTrigger.Bodies), reachesTerrain: true);
        CheckCrusherFeedback(tuning, Layout(CrusherTrigger.Bodies, travel: 30), reachesTerrain: false);
        Console.WriteLine("Glass collision, configurable Crusher timing, triggers, and rollback passed.");
        Console.WriteLine("Crusher warning and both stopping effects survived resimulation and played once on confirmation.");
    }

    private static void CheckCrusherFeedback(GameplayTuning tuning, ArenaDefinition arena, bool reachesTerrain)
    {
        const int s = CoopWorld.Scale;
        var world = new CoopWorld(tuning, arena: arena);
        var viewSettings = new GameFeelTuning();
        var view = new ArenaFeedback(viewSettings, tuning);
        var timeline = new CoopFeedback();
        int warnings = 0, impacts = 0;
        var stopCue = reachesTerrain ? WorldSound.CrusherImpact : WorldSound.CrusherTravelStop;
        var stopKind = reachesTerrain ? ImpactKind.CrusherImpact : ImpactKind.CrusherTravelStop;
        void Present(FeedbackFrame frame)
        {
            if ((frame.Sounds & WorldSound.CrusherWarning) != 0)
                warnings++;
            if ((frame.Sounds & stopCue) != 0)
                impacts++;
            view.Apply(frame, world);
        }

        world.FixtureActors[0].X = 120 * s;
        world.FixtureActors[0].Y = 80 * s;
        var beforeWarning = world.InitialSnapshot();
        world.Step(0, 0);
        var warning = FeedbackFrame.Capture(world);
        if ((warning.Sounds & WorldSound.CrusherWarning) == 0)
            throw new InvalidOperationException("Arming the Crusher did not report its warning cue.");
        timeline.Record(warning);
        world.Load(beforeWarning);
        world.FixtureActors[0].X = 38 * s;
        world.Step(0, 0);
        timeline.Record(FeedbackFrame.Capture(world));
        timeline.Present(world.Tick, world.Tick, 0, Present);
        if (warnings != 0)
            throw new InvalidOperationException("A canceled Crusher warning was presented.");

        timeline.Reset();
        world.Load(beforeWarning);
        world.Step(0, 0);
        timeline.Record(FeedbackFrame.Capture(world));
        timeline.Record(warning);
        timeline.Present(world.Tick, world.Tick, 0, Present);
        timeline.Record(warning);
        timeline.Present(world.Tick, world.Tick, 0, Present);
        if (warnings != 1)
            throw new InvalidOperationException("A regenerated Crusher warning played more than once.");

        world.FixtureActors[0].X = 38 * s;
        for (int i = 0; i < 30; i++)
        {
            var beforeStep = world.InitialSnapshot();
            world.Step(0, 0);
            var stop = FeedbackFrame.Capture(world);
            if ((stop.Sounds & stopCue) == 0)
                continue;
            var contact = stop.Impacts.Single(impact => impact.Kind == stopKind);
            if (contact.Y != (reachesTerrain ? 120 : 85) * s || contact.WidthPixels != 20)
                throw new InvalidOperationException("Crusher feedback reported the wrong contact geometry.");
            var afterStep = world.InitialSnapshot();
            timeline.Record(stop);
            view.ApplyMotion(stop.Impacts);
            if (view.Particles.Count != 0 || view.Shake != Point.Zero)
                throw new InvalidOperationException("A predicted Crusher stop played its effect.");
            world.Load(beforeStep);
            world.Step(0, 0);
            timeline.Record(FeedbackFrame.Capture(world));
            timeline.Present(world.Tick, world.Tick, 0, Present);
            timeline.Record(stop);
            timeline.Present(world.Tick, world.Tick, 0, Present);
            int dust = reachesTerrain ? 2 * viewSettings.CrusherDustPerSide : 0;
            if (impacts != 1 || warnings != 1 || view.Particles.Count != dust ||
                view.Particles.Any(p => p.Size != 1 || p.Dust) || view.Shake.X != 0 || view.Shake.Y <= 0 ||
                !world.InitialSnapshot().AsSpan().SequenceEqual(afterStep))
                throw new InvalidOperationException("A replayed Crusher stop produced duplicate or incorrect effects.");
            return;
        }
        throw new InvalidOperationException("The Crusher never reported its stop.");
    }
}
