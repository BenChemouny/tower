using System;
using System.Linq;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Simulation;

namespace Tower.Diagnostics;

internal static partial class CoopDiagnostics
{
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
}
