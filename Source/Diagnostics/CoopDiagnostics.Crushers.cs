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
