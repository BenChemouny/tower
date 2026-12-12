using System;
using System.Linq;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Diagnostics;

internal static partial class MovementChecks
{
    private static void CheckMovementCurves()
    {
        var floor = new ArenaPiece(ArenaPieceKind.SolidBlock, 0, 180, CoopWorld.Width, 10);
        CoopWorld Lane(bool lowCeiling = false)
        {
            var pieces = new[]
            {
                new ArenaPiece(ArenaPieceKind.Player1Spawn, 50, 180, 1, 1),
                new ArenaPiece(ArenaPieceKind.Player2Spawn, 250, 180, 1, 1),
                floor
            };
            var arena = new ArenaDefinition(lowCeiling
                ? pieces.Append(new ArenaPiece(ArenaPieceKind.SolidBlock, 57, 164, 50, 4))
                : pieces);
            return At(50, 180, arena);
        }

        var run = Lane();
        int topSpeed = SpeedPerTick(T.Player.RunSpeedPixelsPerSecond);
        int accelerationTicks = (topSpeed + T.Player.GroundRunAcceleration - 1) / T.Player.GroundRunAcceleration;
        for (int tick = 1; tick <= accelerationTicks; tick++)
        {
            run.Step(Right, 0);
            Require(run.Actors[0].Vx == Math.Min(topSpeed, tick * T.Player.GroundRunAcceleration), "ground acceleration");
        }
        int beforeBrake = run.Actors[0].X;
        int brakingTicks = (topSpeed + T.Player.GroundRunBraking - 1) / T.Player.GroundRunBraking;
        for (int tick = 1; tick <= brakingTicks; tick++)
        {
            run.Step(0, 0);
            Require(run.Actors[0].Vx == Math.Max(0, topSpeed - tick * T.Player.GroundRunBraking), "ground braking");
        }
        Console.WriteLine($"Movement run: cap in {accelerationTicks} ticks, stops in {brakingTicks} ticks over {(run.Actors[0].X - beforeBrake) / (double)S:0.00} px.");

        (int Apex, int AirTicks) JumpTrace(bool hold)
        {
            var world = Lane();
            int start = world.Actors[0].Y;
            int lowest = start;
            for (int tick = 1; tick <= 100; tick++)
            {
                world.Step(tick == 1 || hold ? Jump : 0, 0);
                Require(((world.Sounds & WorldSound.Jump) != 0) == (tick == 1), "jump cue fires at takeoff only");
                lowest = Math.Min(lowest, world.Actors[0].Y);
                if (tick > 1 && world.Actors[0].Vy == 0 && world.Actors[0].Y >= start - S)
                    return (start - lowest, tick);
            }
            throw new InvalidOperationException("Jump trace did not land.");
        }

        var tap = JumpTrace(false);
        var held = JumpTrace(true);
        Require(held.Apex >= tap.Apex && held.AirTicks >= tap.AirTicks, "held jump extends tap jump");
        Console.WriteLine($"Movement jump: tap {tap.Apex / (double)S:0.00} px / {tap.AirTicks} ticks, hold {held.Apex / (double)S:0.00} px / {held.AirTicks} ticks.");

        foreach (bool sliding in new[] { false, true })
        {
            var world = Lane();
            int start = world.Actors[0].X;
            int velocity = sliding ? T.Player.SlideSpeed : T.Player.DodgeSpeed;
            int distance = 0;
            for (int tick = 0; tick < T.Player.DodgeTicks; tick++)
            {
                var input = tick == 0 ? Right | Dodge | (sliding ? Down : 0) : 0;
                world.Step(input, 0);
                Require(((world.Sounds & WorldSound.Dash) != 0) == (tick == 0), "dash and slide cue fires at start only");
                distance += velocity;
                velocity = velocity * T.Player.DodgeSpeedRetentionPercent / 100;
                Require(world.Actors[0].Vx == velocity && world.Actors[0].X ==
                    (start + distance) % (CoopWorld.Width * S), "dash or slide decay and distance");
            }
            world.Step(0, 0);
            Require(world.Actors[0].Dash == 0, "dash or slide ends at configured tick");
            Console.WriteLine($"Movement {(sliding ? "slide" : "dash")}: {distance / (double)S:0.00} px in {T.Player.DodgeTicks} moving ticks.");
        }

        var priority = Lane();
        priority.Step(Right | Shoot, 0);
        priority.Step(Right | Dodge | Jump, 0);
        Require(priority.Stats.Shots == 0 && priority.Actors[0].Dash > 0 && priority.Actors[0].Vy == 0,
            "dash wins over jump and shot release on the same tick");

        if (T.Player.SlideSpeed >= 4 * S && T.Player.ActorCrouchHeightPixels <= 12 && T.Player.ActorHeightPixels > 12 &&
            T.Player.ActorWidthPixels >= 8)
        {
            var tunnel = Lane(lowCeiling: true);
            tunnel.Step(Right | Down | Dodge, 0);
            tunnel.Step(Right | Jump, 0);
            Require(tunnel.Actors[0].Slide != 0 && tunnel.Actors[0].Duck != 0 && tunnel.Actors[0].Vy == 0,
                "slide jump waits for headroom");
        }
    }

    private static void CheckLiftMomentum()
    {
        var arena = new ArenaDefinition(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1Spawn, 45, 100, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2Spawn, 250, 100, 1, 1),
            new ArenaPiece(ArenaPieceKind.HorizontalPlatform, 40, 100, 30, 10, travel: 20)
        });
        int runSpeed = SpeedPerTick(T.Player.RunSpeedPixelsPerSecond);
        void WalkOff(CoopWorld playerWorld)
        {
            playerWorld.FixtureActors[0].X = 40 * S - playerWorld.ActorWidth * S / 2 + S / 2;
            playerWorld.FixtureActors[0].Y = 100 * S;
            playerWorld.Step(0, 0);
            playerWorld.FixtureActors[0].Vx = -runSpeed;
            playerWorld.Step(Left, 0);
        }

        var world = At(arena: arena);
        WalkOff(world);
        var actor = world.Actors[0];
        Require(actor.Coyote > 0 && ((IMovementWorld)world).GroundVelocity(actor.X, actor.Y, world.ActorWidth) is null,
            "coyote jump setup has left the moving platform");

        byte[] checkpoint = world.InitialSnapshot();
        world.Step(Left | Jump, 0);
        Require(world.Impacts.Any(impact => impact.Kind == ImpactKind.Jump && impact.Target == 0 &&
            impact.Vx == -runSpeed - T.Player.RunJumpBoost + S), "coyote jump inherits horizontal platform motion");

        var replay = At(arena: arena);
        replay.Load(checkpoint);
        replay.Step(Left | Jump, 0);
        Require(replay.InitialSnapshot().AsSpan().SequenceEqual(world.InitialSnapshot()), "lift momentum rollback replay");

        // Extend coyote time so lift expiration can be checked independently.
        var longCoyote = T with { Player = T.Player with { CoyoteTicks = 20 } };
        var expired = new CoopWorld(longCoyote, solo: true, arena: arena);
        WalkOff(expired);
        for (int tick = 0; tick < 9; tick++)
            expired.Step(Left, 0);
        expired.Step(Left | Jump, 0);
        Require(expired.Impacts.Any(impact => impact.Kind == ImpactKind.Jump && impact.Target == 0 &&
            impact.Vx == -runSpeed - T.Player.RunJumpBoost), "coyote jump after lift window expires gets no platform motion");

        // Regular platforms move by at most one pixel per tick. Seed the cache
        // directly to exercise boosts stronger than either cap.
        foreach (var (liftX, liftY, boostX, boostY) in new[]
        {
            (5 * S, -5 * S, SpeedPerTick(T.Player.MaxLiftBoostXPixelsPerSecond), -SpeedPerTick(T.Player.MaxLiftBoostUpPixelsPerSecond)),
            (-5 * S, S, -SpeedPerTick(T.Player.MaxLiftBoostXPixelsPerSecond), 0)
        })
        {
            var airborne = At(140, 100, arena);
            ref var jumper = ref airborne.FixtureActors[0];
            jumper.Coyote = 2;
            jumper.LiftTicks = 2;
            jumper.LiftVx = liftX;
            jumper.LiftVy = liftY;
            ReplayStep(airborne, Jump, "clamped coyote lift");
            Require(airborne.Impacts.Any(impact => impact.Kind == ImpactKind.Jump && impact.Target == 0 &&
                impact.Vx == boostX && impact.Vy == -T.Player.JumpSpeed + boostY),
                "coyote jump caps inherited X and discards downward lift");
        }
    }

    private static void CheckDodgeMomentum()
    {
        var arena = new ArenaDefinition(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1Spawn, 70, 180, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2Spawn, 250, 180, 1, 1),
            new ArenaPiece(ArenaPieceKind.SolidBlock, 0, 180, CoopWorld.Width, 10),
            new ArenaPiece(ArenaPieceKind.BreakableBlock, 160, 70, 10, 55)
        });
        int diagonal = T.Player.DodgeSpeed * 181 / 256;
        int fast = T.Player.DodgeSpeed + S;
        foreach (var (input, incoming, launchX, launchY) in new[]
        {
            (Right | Dodge, fast, fast, 0),
            (Left | Up | Dodge, -fast, -fast, -diagonal),
            (Right | Up | Dodge, -fast, diagonal, -diagonal),
            (Right | Up | Dodge, diagonal / 2, diagonal, -diagonal),
            (Up | Dodge, fast, 0, -T.Player.DodgeSpeed)
        })
        {
            var entry = At(70, 140, arena);
            entry.FixtureActors[0].Vx = incoming;
            entry.FixtureActors[0].Vy = -fast;
            ReplayStep(entry, input, "dodge entry momentum");
            var actor = entry.Actors[0];
            Require(actor.X == 70 * S + launchX && actor.Y == 140 * S + launchY,
                "dodge entry keeps only faster same-direction X");
        }

        var super = At(70, 180, arena);
        super.Step(Right | Dodge, 0);
        ReplayStep(super, Left | Jump, "super jump");
        CheckLaunch(super, SpeedPerTick(T.Player.SuperJumpHorizontalSpeedPixelsPerSecond), -SpeedPerTick(T.Player.SuperJumpVerticalSpeedPixelsPerSecond), "super follows dodge direction");

        var hyper = At(70, 175, arena);
        hyper.Step(Right | Down | Dodge, 0);
        Require(hyper.Actors[0].Vy > 0 && hyper.Actors[0].Slide == 0, "diagonal dodge is airborne before landing");
        int beforeLanding = hyper.Actors[0].Vx;
        ReplayStep(hyper, Right | Down | Jump, "down-diagonal dodge landing");
        Require(hyper.Actors[0].Slide != 0 && hyper.Actors[0].Duck != 0 &&
            hyper.Actors[0].Vy == 0 && hyper.Actors[0].Vx ==
                (beforeLanding * T.Player.DodgeLandingSlideBoostPercent / 100) * T.Player.DodgeSpeedRetentionPercent / 100,
            "down-diagonal dodge lands in a crouched slide");
        ReplayStep(hyper, Right | Down | Jump, "buffered hyper jump");
        CheckLaunch(hyper, SpeedPerTick(T.Player.SuperJumpHorizontalSpeedPixelsPerSecond) * T.Player.HyperHorizontalSpeedPercent / 100, -SpeedPerTick(T.Player.SuperJumpVerticalSpeedPixelsPerSecond) * T.Player.HyperVerticalSpeedPercent / 100,
            "hyper uses buffered jump and leaves the slide");

        int baseline = SpeedPerTick(T.Player.SuperJumpHorizontalSpeedPixelsPerSecond) * T.Player.HyperHorizontalSpeedPercent / 100;
        int cap = SpeedPerTick(T.Player.HyperCarryCapPixelsPerSecond);
        foreach (int incoming in new[] { -cap - S, cap - S / 4, cap + S })
        {
            var slide = At(70, 180, arena);
            slide.Step(Right | Down | Dodge, 0);
            slide.FixtureActors[0].Vx = incoming;
            ReplayStep(slide, Right | Jump, "hyper momentum carry");
            CheckLaunch(slide, Math.Max(baseline, Math.Min(incoming, cap)),
                -SpeedPerTick(T.Player.SuperJumpVerticalSpeedPixelsPerSecond) * T.Player.HyperVerticalSpeedPercent / 100,
                "hyper carries faster forward velocity up to the cap");
        }

        int buffer = T.Player.DodgeBufferTicks;
        if (buffer > 0)
        {
            foreach (int late in new[] { 0, 1 })
            {
                var buffered = At(70, 140, arena);
                buffered.FixtureActors[0].Cooldown = buffer + 1 + late;
                ReplayStep(buffered, Right | Dodge, "dodge during cooldown");
                Require(buffered.Actors[0].Dash == 0, "buffer cannot bypass cooldown");
                for (int i = 1; i < buffer + late; i++)
                    buffered.Step(0, 0);
                ReplayStep(buffered, Left, "buffered dodge at cooldown expiry");
                Require(late == 0 ? buffered.Actors[0].Dash > 0 && buffered.Actors[0].Vx < 0 : buffered.Actors[0].Dash == 0,
                    "dodge uses launch direction on the last buffer tick or expires");
            }
        }

        int impactSpeed = SpeedPerTick(T.Player.RunSpeedPixelsPerSecond);
        CoopWorld HitWall()
        {
            var world = At(155, 100, arena);
            world.FixtureActors[0].X = 160 * S - world.ActorWidth * S / 2;
            world.FixtureActors[0].Vx = impactSpeed;
            world.Step(Right, 0);
            Require(world.Actors[0].Vx == 0 && world.Actors[0].WallRetainedVx == impactSpeed &&
                world.Actors[0].WallRetentionTicks == T.Player.WallRetentionTicks, "wall collision saves incoming X");
            return world;
        }

        var cleared = HitWall();
        cleared.Step(0, 0);
        cleared.FixtureTiles[0].Mode = 4;
        ReplayStep(cleared, 0, "wall-speed restoration");
        Require(cleared.Actors[0].Vx == impactSpeed, "wall clears within the retention window");

        var reversed = HitWall();
        reversed.FixtureTiles[0].Mode = 4;
        ReplayStep(reversed, Left, "wall-speed reversal");
        Require(reversed.Actors[0].Vx < 0 && reversed.Actors[0].WallRetentionTicks == 0,
            "reversing cancels retained wall speed");

        var expired = HitWall();
        for (int tick = 0; tick < T.Player.WallRetentionTicks; tick++)
            expired.Step(0, 0);
        expired.FixtureTiles[0].Mode = 4;
        ReplayStep(expired, 0, "wall-speed expiration");
        Require(expired.Actors[0].Vx == 0, "wall clears after the retention window");

        static void CheckLaunch(CoopWorld world, int vx, int vy, string label) =>
            Require(world.Actors[0].Dash == 0 && world.Actors[0].Duck == 0 &&
                world.Impacts.Any(impact => impact.Kind == ImpactKind.Jump && impact.Target == 0 &&
                    impact.Vx == vx && impact.Vy == vy), label);

    }
}
