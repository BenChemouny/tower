using System;
using System.Linq;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Diagnostics;

internal static class MovementChecks
{
    // Geometry for the movement and terrain interaction fixtures.
    internal static ArenaDefinition FixtureArena { get; } = new ArenaDefinition(new ArenaPiece[]
    {
        new(ArenaPieceKind.Player1Spawn, 46, 100, 1, 1), new(ArenaPieceKind.Player2Spawn, 93, 100, 1, 1),
        new(ArenaPieceKind.SolidBlock, 0, 60, 30, 10), new(ArenaPieceKind.SolidBlock, 80, 50, 30, 10),
        new(ArenaPieceKind.SolidBlock, 140, 60, 40, 10), new(ArenaPieceKind.SolidBlock, 210, 50, 40, 10),
        new(ArenaPieceKind.SolidBlock, 280, 60, 40, 10), new(ArenaPieceKind.SolidBlock, 0, 120, 30, 10),
        new(ArenaPieceKind.SolidBlock, 70, 100, 40, 10), new(ArenaPieceKind.SolidBlock, 190, 100, 80, 10),
        new(ArenaPieceKind.SolidBlock, 280, 120, 40, 10), new(ArenaPieceKind.SolidBlock, 140, 130, 40, 10),
        new(ArenaPieceKind.SolidBlock, 20, 180, 60, 10), new(ArenaPieceKind.SolidBlock, 90, 160, 30, 10),
        new(ArenaPieceKind.SolidBlock, 190, 160, 40, 10), new(ArenaPieceKind.SolidBlock, 240, 180, 60, 10),
        new(ArenaPieceKind.OneWayPlatform, 140, 210, 40, 10), new(ArenaPieceKind.JumpPad, 240, 97, 20, 3),
        new(ArenaPieceKind.FallingPlatform, 30, 100, 30, 10), new(ArenaPieceKind.BreakableBlock, 110, 80, 10, 30),
        new(ArenaPieceKind.HorizontalPlatform, 34, 146, 20, 10, 32), new(ArenaPieceKind.VerticalPlatform, 150, 150, 20, 10, 40)
    });

    private static GameplayTuning T => GameplayConfiguration.Current;
    private const int S = CoopWorld.Scale;
    private static int SpeedPerTick(int pixelsPerSecond) => (pixelsPerSecond * S + 30) / 60;

    private static CoopWorld At(int x = 214, int y = 100, ArenaDefinition arena = null)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena ?? FixtureArena);
        world.FixtureActors[0].X = x * S;
        world.FixtureActors[0].Y = y * S;
        for (int i = CoopWorld.GroundEnemy; i < world.Actors.Length; i++)
            world.FixtureActors[i].Respawn = int.MaxValue;
        return world;
    }

    private static void Require(bool value, string label)
    {
        if (!value)
            throw new InvalidOperationException($"Movement check failed: {label}.");
    }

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

    private static void ReplayStep(CoopWorld world, CoopInput input, string label)
    {
        var replay = At(arena: world.Arena);
        replay.Load(world.InitialSnapshot());
        world.Step(input, 0);
        replay.Step(input, 0);
        Require(replay.InitialSnapshot().AsSpan().SequenceEqual(world.InitialSnapshot()), label + " rollback");
    }

    private static void CheckCornerCorrection()
    {
        ArenaDefinition ArenaWith(ArenaPiece obstacle) => new(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1Spawn, 70, 100, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2Spawn, 250, 100, 1, 1),
            obstacle
        });

        int halfWidth = T.Player.ActorWidthPixels * S / 2;
        int height = T.Player.ActorHeightPixels;
        int dodgeLimit = T.Player.DodgeCornerCorrectionPixels;
        foreach (int offset in new[] { -dodgeLimit, dodgeLimit, dodgeLimit + 1 })
        {
            int top = offset < 0 ? 100 + offset : 70 - height;
            int bottom = offset < 0 ? 140 : 100 - height + offset;
            var world = At(70, 100, ArenaWith(new ArenaPiece(ArenaPieceKind.SolidBlock, 100, top, 10, bottom - top)));
            int startX = 100 * S - halfWidth;
            world.FixtureActors[0].X = startX;
            ReplayStep(world, Right | Dodge, "horizontal dodge corner");
            var actor = world.Actors[0];
            if (offset > dodgeLimit)
                Require(actor.X == startX && actor.Y == 100 * S && actor.Vx == 0, "dodge cannot exceed its corner correction limit");
            else
                Require(actor.X == startX + T.Player.DodgeSpeed && actor.Y == (100 + offset) * S &&
                    actor.Vx > 0, "dodge clears a corner and completes horizontal motion");
        }

        int ceilingLimit = T.Player.CeilingCornerCorrectionPixels;
        int dodgeCeilingLimit = T.Player.UpwardDodgeCeilingCornerCorrectionPixels;
        foreach (var (limit, diagonal) in new[] { (dodgeLimit, true), (T.Player.JumpStepUpPixels, false) })
        {
            if (limit == 0)
                continue;
            foreach (int offset in new[] { limit, limit + 1 })
            {
                var world = At(70, 100, ArenaWith(new ArenaPiece(ArenaPieceKind.SolidBlock, 100, 100 - offset, 10, 40)));
                int startX = 100 * S - halfWidth;
                world.FixtureActors[0].X = startX;
                if (!diagonal)
                    world.FixtureActors[0].Vy = -T.Player.JumpSpeed;
                ReplayStep(world, diagonal ? Right | Up | Dodge : Right, "upward lip correction");
                var actor = world.Actors[0];
                Require(actor.Vy < 0 && (offset == limit ? actor.X > startX && actor.Vx > 0 : actor.X == startX && actor.Vx == 0),
                    "short lip preserves both axes and tall lip falls back to blocking horizontal motion");
            }
        }
        var blockedArena = new ArenaDefinition(ArenaWith(new ArenaPiece(ArenaPieceKind.SolidBlock, 100, 99, 10, 40))
            .Pieces.ToArray().Append(new ArenaPiece(ArenaPieceKind.SolidBlock, 60, 80 - height, 40, 20)));
        var blocked = At(70, 100, blockedArena);
        blocked.FixtureActors[0].X = 100 * S - halfWidth;
        blocked.FixtureActors[0].Vy = -T.Player.JumpSpeed;
        ReplayStep(blocked, Right, "step-up blocked by headroom");
        Require(blocked.Actors[0].X == 100 * S - halfWidth && blocked.Actors[0].Vx == 0,
            "step-up falls back to a wall collision when the standing collider cannot shift");
        foreach (var (offset, dodge) in new[]
        {
            (ceilingLimit, false), (ceilingLimit + 1, false),
            (dodgeCeilingLimit, true), (dodgeCeilingLimit + 1, true)
        })
        {
            var arena = ArenaWith(new ArenaPiece(ArenaPieceKind.SolidBlock, 60, 70, 40, 10));
            int startY = (80 + height) * S;
            int startX = (100 - offset) * S + halfWidth;
            var world = At(100, 80 + height, arena);
            world.FixtureActors[0].X = startX;
            world.FixtureActors[0].Vy = -T.Player.JumpSpeed;
            ReplayStep(world, dodge ? Up | Dodge : 0, "ceiling corner");
            var actor = world.Actors[0];
            if (offset <= (dodge ? dodgeCeilingLimit : ceilingLimit))
                Require(actor.X == startX + offset * S && actor.Y < startY && actor.Vy < 0,
                    "rising player clears the ceiling and keeps upward motion");
            else
                Require(actor.X == startX && actor.Y == startY && actor.Vy == 0, "ceiling correction respects its limit");
        }
    }

    private static void CheckSuperWallJump()
    {
        var arena = new ArenaDefinition(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1Spawn, 150, 120, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2Spawn, 250, 120, 1, 1),
            new ArenaPiece(ArenaPieceKind.SolidBlock, 90, 40, 10, 140),
            new ArenaPiece(ArenaPieceKind.SolidBlock, 200, 40, 10, 140)
        });
        int halfWidth = T.Player.ActorWidthPixels * S / 2;
        foreach (int away in new[] { -1, 1 })
            foreach (var dodgeDirection in new[] { (CoopInput)0, Up, Up | (away > 0 ? Left : Right) })
            {
                var world = At(150, 120, arena);
                world.FixtureActors[0].X = away > 0 ? 100 * S + halfWidth : 200 * S - halfWidth;
                if (dodgeDirection != 0)
                {
                    world.Step(dodgeDirection | Dodge, 0);
                    // Jump on the last moving dash tick, one tick before the old cutoff.
                    world.FixtureActors[0].DashStarted = world.ActionTick - T.Player.DodgeTicks + 2;
                }

                bool upwardDodge = dodgeDirection == Up;
                ReplayStep(world, Jump, upwardDodge ? "super wall jump" : "normal wall jump");
                int vx = away * (upwardDodge ? SpeedPerTick(T.Player.SuperWallJumpHorizontalSpeedPixelsPerSecond) : T.Player.WallJumpSpeed);
                int vy = -(upwardDodge ? SpeedPerTick(T.Player.SuperWallJumpVerticalSpeedPixelsPerSecond) : T.Player.JumpSpeed);
                Require(world.Impacts.Any(impact => impact.Kind == ImpactKind.WallJump && impact.Target == 0 &&
                    impact.Vx == vx && impact.Vy == vy), "wall jump uses the expected launch velocity");
                if (dodgeDirection != 0)
                {
                    Require(!CoopWorld.IsCatchProtected(world.Actors[0]), "wall jump ends the dash on launch");
                    ReplayStep(world, Jump, "wall jump past dash expiry");
                    Require(Math.Sign(world.Actors[0].Vx) == away && world.Actors[0].Vy < 0,
                        "wall jump keeps both velocity components after the old cutoff");
                    var launch = world.Actors[0];
                    ReplayStep(world, Jump | DodgeAlt, "wall jump tap cancel");
                    Require(world.SoloMovement == MovementAction.WallJumpCancel && world.Actors[0].Dash == 0 &&
                        world.Actors[0].Vx * away > launch.Vx * away && world.Actors[0].Vy < launch.Vy &&
                        world.Actors[0].DodgeBuffer == 0, "wall jump tap boosts the launch and consumes the dodge input");
                }
            }
    }

    private static void CheckWallSlideAndHang()
    {
        var arena = new ArenaDefinition(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1Spawn, 90, 64, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2Spawn, 250, 180, 1, 1),
            new ArenaPiece(ArenaPieceKind.SolidBlock, 100, 60, 100, 165)
        });
        int wallX = 100 * S - T.Player.ActorWidthPixels * S / 2;
        int startSpeed = (T.Player.WallSlideStartSpeedPixelsPerSecond * S + 30) / 60;
        int maxSpeed = (T.Player.WallSlideMaxSpeedPixelsPerSecond * S + 30) / 60;
        int rampTicks = T.Player.WallSlideRampTicks;
        var slide = At(90, 85, arena);
        slide.FixtureActors[0].X = wallX;
        slide.FixtureActors[0].Vy = startSpeed;
        ReplayStep(slide, Right, "wall slide entry");
        Require(slide.Actors[0].Vy == startSpeed && slide.Actors[0].Ledge == 0, "wall slide uses configured start speed");
        ReplayStep(slide, Right, "wall slide ramp");
        Require(slide.Actors[0].Vy == startSpeed + Math.Min((maxSpeed - startSpeed) / rampTicks, T.Player.JumpGravity),
            "wall slide uses configured ramp");
        slide.FixtureActors[0].WallSlideTicks = rampTicks;
        slide.FixtureActors[0].Vy = maxSpeed;
        ReplayStep(slide, Right, "wall slide maximum");
        Require(slide.Actors[0].Vy == maxSpeed, "wall slide uses configured maximum speed");

        var ledge = At(90, 64, arena);
        int hangY = (60 + T.Player.LedgeHangDepthPixels) * S;
        ledge.FixtureActors[0].X = wallX - S;
        ledge.FixtureActors[0].Vy = S;
        ReplayStep(ledge, Right, "ledge snap");
        Require(ledge.Actors[0].Ledge == 1 && ledge.Actors[0].X == wallX &&
            ledge.Actors[0].Y == hangY, "ledge snaps to the configured depth");
        ReplayStep(ledge, Right | Up, "ledge hold");
        Require(ledge.Actors[0].Y == hangY && ledge.Actors[0].Vy == 0, "pressing up holds the hang");

        foreach (var release in new[] { Right | Down, (CoopInput)0 })
        {
            var drop = At(arena: arena);
            drop.Load(ledge.InitialSnapshot());
            ReplayStep(drop, release, "ledge release");
            int graceTicks = T.Player.LedgeJumpGraceTicks;
            Require(drop.Actors[0].Ledge == 0 && drop.Actors[0].Y > hangY &&
                drop.Actors[0].LedgeGraceTicks == graceTicks, "release starts configured ledge grace");
            drop.FixtureActors[0].X -= 2 * S;
            // Sample the boundary away from any wall, independent of grace duration.
            drop.FixtureActors[0].LedgeGraceTicks = Math.Min(graceTicks, 1);

            var expired = At(arena: arena);
            expired.Load(drop.InitialSnapshot());
            expired.Step(Left, 0);
            ReplayStep(expired, Jump, "expired ledge grace");
            Require((expired.Sounds & WorldSound.Jump) == 0, "ledge grace expires at the configured boundary");

            ReplayStep(drop, Jump, "last ledge grace tick");
            Require(drop.Impacts.Any(impact => impact.Kind == ImpactKind.WallJump &&
                impact.Target == 0 && impact.Vx < 0 && impact.Vy < 0) == (graceTicks > 0),
                "ledge grace jumps away with neutral input when enabled");
        }

        ReplayStep(ledge, Right | Jump, "ledge jump");
        Require(ledge.Actors[0].Ledge == 0 && ledge.Actors[0].X == wallX && ledge.Actors[0].Y < hangY,
            "ledge jump rises before moving inward");
        for (int tick = 0; tick < 60 && !(ledge.Actors[0].Vy == 0 && ledge.Actors[0].Y >= 59 * S); tick++)
            ReplayStep(ledge, Right, "ledge jump onto platform");
        Require(ledge.Actors[0].X > 100 * S && ledge.Actors[0].Y >= 59 * S &&
            ledge.Actors[0].Y <= 60 * S && ledge.Actors[0].Vy == 0,
            "ledge jump lands on top of the platform");
    }

    private static void CheckMovingWallContacts()
    {
        foreach (var platform in new[] { ArenaPieceKind.HorizontalPlatform, ArenaPieceKind.VerticalPlatform })
        {
            var arena = new ArenaDefinition(new[]
            {
                new ArenaPiece(ArenaPieceKind.Player1Spawn, 70, 60, 1, 1),
                new ArenaPiece(ArenaPieceKind.Player2Spawn, 250, 120, 1, 1),
                new ArenaPiece(platform, 100, 60, 100, 100, travel: 20)
            });
            foreach (bool hanging in new[] { false, true })
            {
                var world = At(90, hanging ? 64 : 85, arena);
                world.FixtureActors[0].X = 100 * S - T.Player.ActorWidthPixels * S / 2;
                world.FixtureActors[0].Vy = S / 2;
                world.Step(Right, 0);
                var before = world.Actors[0];
                Require(hanging ? before.Ledge == 1 : before.WallSlideDir == 1 && before.Ledge == 0,
                    "player attaches to moving platform side");
                ReplayStep(world, Right, "moving side carry");
                var after = world.Actors[0];
                Require(after.X - before.X == (platform == ArenaPieceKind.HorizontalPlatform ? S : 0) &&
                    after.Y - before.Y == (platform == ArenaPieceKind.VerticalPlatform ? S : 0) + after.Vy,
                    "moving platform carries slide or hang along its axis");
                if (hanging)
                {
                    ReplayStep(world, Right | Jump, "jump onto moving ledge");
                    Require(world.Actors[0].Ledge == 0 && world.Actors[0].LedgeJumpDir == 1 &&
                        world.Actors[0].Vy < 0, "moving ledge allows an inward jump");
                }
            }
        }
    }

    private static void CheckGroundJumpBesideWall()
    {
        var arena = new ArenaDefinition(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1Spawn, 105, 125, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2Spawn, 250, 125, 1, 1),
            new ArenaPiece(ArenaPieceKind.BreakableBlock, 100, 125, 10, 30),
            new ArenaPiece(ArenaPieceKind.SolidBlock, 110, 105, 100, 10)
        });
        var world = At(105, 125, arena);
        world.FixtureActors[0].X = 110 * S - T.Player.ActorWidthPixels * S / 2;
        world.FixtureActors[0].Y = 125 * S - 48;
        ReplayStep(world, Jump, "ground jump beside wall");
        Require(world.Impacts.Any(impact => impact.Kind == ImpactKind.Jump && impact.Target == 0 &&
            impact.Vx == 0 && impact.Vy == -T.Player.JumpSpeed), "ground takes priority over adjacent wall");
    }

    private static void CheckCrusherRiding()
    {
        var arena = new ArenaDefinition(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1Spawn, 40, 150, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2Spawn, 250, 150, 1, 1),
            new ArenaPiece(ArenaPieceKind.Crusher, 100, 60, 60, 20, travel: 100)
        });
        foreach (var phase in new[] { CoopWorld.CrusherPhase.Returning, CoopWorld.CrusherPhase.Slamming })
        {
            var world = At(arena: arena);
            world.FixtureTiles[0].Crusher = phase;
            world.FixtureTiles[0].Y = 100 * S + S / 2;
            world.FixtureActors[0].X = 100 * S - world.ActorWidth * S / 2;
            world.FixtureActors[0].Y = world.Tiles[0].Y + 4 * S;
            for (int tick = 0; tick < 3; tick++)
            {
                int beforeY = world.Tiles[0].Y;
                ReplayStep(world, Right, "crusher ledge carry");
                Require(world.Tiles[0].Y != beforeY && world.Actors[0].Ledge == 1 &&
                    world.Actors[0].Y == world.Tiles[0].Y + T.Player.LedgeHangDepthPixels * S &&
                    world.Stats.Hits == 0 && world.Actors[0].Respawn == 0,
                    "crusher carries a hanging player without damage");
            }

            int lift = phase == CoopWorld.CrusherPhase.Returning
                ? SpeedPerTick(Math.Min(T.Tiles.Crusher.ReturnSpeedPixelsPerSecond, T.Player.MaxLiftBoostUpPixelsPerSecond))
                : 0;
            var onTop = At(arena: arena);
            onTop.Load(world.InitialSnapshot());
            onTop.FixtureActors[0].Ledge = 0;
            onTop.FixtureActors[0].X = 130 * S;
            onTop.FixtureActors[0].Y = onTop.Tiles[0].Y;
            ReplayStep(onTop, Jump, "crusher top jump");
            ReplayStep(world, Right | Jump, "crusher ledge jump");
            Require(onTop.Impacts.Any(impact => impact.Kind == ImpactKind.Jump && impact.Target == 0 &&
                impact.Vy == -T.Player.JumpSpeed - lift), "only a rising crusher boosts a jump from its top");
            Require(world.Actors[0].LedgeJumpSupport == 1 &&
                world.Actors[0].Y - world.Tiles[0].Y ==
                    T.Player.LedgeHangDepthPixels * S - T.Player.JumpSpeed + T.Player.HeldJumpGravity,
                "ledge hop rises at the same speed relative to a rising or falling crusher");
        }
    }

    private static void CheckMovingLedgeHop()
    {
        foreach (var kind in new[] { ArenaPieceKind.HorizontalPlatform, ArenaPieceKind.VerticalPlatform })
            foreach (bool flipped in new[] { false, true })
            {
                CoopWorld AtLedge(ArenaPiece platform)
                {
                    var bounds = platform.StartBounds;
                    var arena = new ArenaDefinition(new[]
                    {
                    new ArenaPiece(ArenaPieceKind.Player1Spawn, 40, 150, 1, 1),
                    new ArenaPiece(ArenaPieceKind.Player2Spawn, 300, 150, 1, 1),
                    platform
                });
                    var world = At(arena: arena);
                    world.FixtureActors[0].X = bounds.X * S - world.ActorWidth * S / 2;
                    world.FixtureActors[0].Y = (bounds.Y + 4) * S;
                    world.Step(Right, 0);
                    Require(world.Actors[0].Ledge == 1, "ledge-hop fixture reaches a hang");
                    return world;
                }

                var platform = new ArenaPiece(kind, 100, 80, 70, 20, travel: 8, flipped: flipped);
                var origin = platform.StartBounds;
                var fixedWorld = AtLedge(new ArenaPiece(ArenaPieceKind.SolidBlock, origin.X, origin.Y, 70, 20));
                var moving = AtLedge(platform);
                bool landed = false, movedPositive = false, movedNegative = false;
                for (int tick = 0; tick < 60; tick++)
                {
                    CoopInput input = tick == 0 ? Right | Jump : Right;
                    var before = moving.Tiles[0];
                    fixedWorld.Step(input, 0);
                    ReplayStep(moving, input, "moving ledge hop");
                    var fixedActor = fixedWorld.Actors[0];
                    var movingActor = moving.Actors[0];
                    var tile = moving.Tiles[0];
                    int displacement = kind == ArenaPieceKind.HorizontalPlatform ? tile.X - before.X : tile.Y - before.Y;
                    movedPositive |= displacement > 0;
                    movedNegative |= displacement < 0;
                    Require(movingActor.X - tile.X == fixedActor.X - origin.X * S &&
                        movingActor.Y - tile.Y == fixedActor.Y - origin.Y * S &&
                        movingActor.Vx == fixedActor.Vx && movingActor.Vy == fixedActor.Vy,
                        "moving ledge hop follows the static trajectory in platform coordinates");
                    if (fixedActor.Vy == 0 && fixedActor.Y >= (origin.Y - 1) * S && fixedActor.Y <= origin.Y * S)
                    {
                        landed = true;
                        break;
                    }
                }
                Require(landed && movedPositive && movedNegative, "tap hop lands on the platform after a direction reversal");
            }
    }

    public static void Run()
    {
        CheckMovementCurves();
        CheckLiftMomentum();
        CheckDodgeMomentum();
        CheckCornerCorrection();
        CheckSuperWallJump();
        CheckWallSlideAndHang();
        CheckMovingWallContacts();
        CheckCrusherRiding();
        CheckMovingLedgeHop();
        CheckGroundJumpBesideWall();
        if (T.Player.JumpBufferTicks == 6 && T.Player.FallSpeed >= 8 * T.Player.JumpGravity)
        {
            var valid = At();
            valid.FixtureActors[0].Y -= 28 * T.Player.JumpGravity - 1;
            valid.Step(Jump, 0);
            for (int i = 0; i < 6; i++) valid.Step(0, 0);
            Require(valid.Actors[0].Vy < 0, "jump buffers six ticks before contact");
            var early = At();
            early.FixtureActors[0].Y -= 36 * T.Player.JumpGravity - 1;
            early.Step(Jump, 0);
            for (int i = 0; i < 7; i++) early.Step(0, 0);
            Require(early.Actors[0].Vy >= 0, "jump one tick too early expires");
        }

        var world = At();
        world.Step(Right | Dodge | DodgeAlt, 0);
        Require(world.Actors[0].Dash > 0, "same-tick Dodge edges start one dodge");
        world.Step(Right, 0);
        world.Step(Right | DodgeAlt, 0);
        Require(world.Actors[0].Dash == 0 && world.Actors[0].Vx > SpeedPerTick(T.Player.RunSpeedPixelsPerSecond) &&
            world.Actors[0].Cooldown == T.Player.DodgeCooldownTicks, "tap cancel preserves boost and starts cooldown");

        world = At(130, 213);
        world.Step(Up | Dodge, 0);
        for (int i = 0; i < T.Player.DodgeTicks; i++)
            world.Step(Up | Dodge, 0);
        if (T.Player.DodgeHoldTicks > 0)
            Require(world.Actors[0].Dash > 0 && world.Actors[0].Vx == 0 &&
                world.Actors[0].Vy == 0 && world.Actors[0].Cooldown == 0, "held dodge stall");
        for (int i = 0; i < T.Player.DodgeHoldTicks; i++)
            world.Step(Up | Dodge, 0);
        Require(world.Actors[0].Dash == 0 && world.Actors[0].Cooldown == T.Player.DodgeCooldownTicks,
            "held dodge expires into cooldown");

        var super = At();
        super.Step(Right | Down | Dodge, 0);
        Require(super.Actors[0].Slide != 0 && super.Actors[0].Duck != 0, "slide has a reduced hitbox");
        super.Step(Right | Jump, 0);
        Require(super.Actors[0].Dash == 0 && super.Actors[0].Vy < 0, "slide jump-cancel");
        var chord = At();
        chord.Step(Right | Down | Dodge, 0);
        ReplayStep(chord, Right | DodgeAlt | Jump, "slide jump and second dodge on the same tick");
        Require(chord.Actors[0].Vx == super.Actors[0].Vx && chord.Actors[0].Vy == super.Actors[0].Vy,
            "the slide jump wins the simultaneous input");
        var skateJump = At();
        skateJump.Step(Right | Down | Dodge, 0);
        skateJump.Step(Right | Down | DodgeAlt, 0);
        ReplayStep(skateJump, Right | Down | Jump, "slide tap cancel then jump");
        Require(skateJump.Actors[0].Vy < chord.Actors[0].Vy && skateJump.Actors[0].Vx > chord.Actors[0].Vx,
            "a separate tap cancel gives a faster, taller launch");

        world = At(275, 136);
        world.Step(Up | Dodge, 0);
        world.Step(Left | Jump, 0);
        Require(!CoopWorld.IsCatchProtected(world.Actors[0]) && world.Actors[0].Vx < 0 && world.Actors[0].Vy < 0 &&
            world.Actors[0].Cooldown == T.Player.DodgeCooldownTicks, "wall jump cancels dodge and starts cooldown");
        world.Step(Left | Jump | DodgeAlt, 0);
        Require(world.Actors[0].Dash == 0 && world.Actors[0].Vx < 0, "wall jump cannot immediately start another dodge");

        world = At(250, 100);
        world.Step(Up | Dodge, 0);
        world.Step(Up | DodgeAlt, 0);
        world.Step(Up | Jump, 0);
        Require(world.Actors[0].JumpSpeed == T.Tiles.PadJumpSpeed, "delayed dodge jump retains jump-pad boost");

        var twoPads = new ArenaDefinition(FixtureArena.Pieces.ToArray()
            .Append(new ArenaPiece(ArenaPieceKind.JumpPad, 40, 177, 20, 3)));
        world = At(46, 180, twoPads);
        world.Step(Jump, 0);
        Require(world.Actors[0].JumpSpeed == T.Tiles.PadJumpSpeed &&
            world.Impacts.Any(impact => impact.Kind == ImpactKind.Jump && impact.JumpPad == 2),
            "pad boost reports the specific pad that launched the actor");

        var wingsArena = new ArenaDefinition(FixtureArena.Pieces.ToArray()
            .Append(new ArenaPiece(ArenaPieceKind.Feather, 150, 115, 15, 14)));
        world = At(157, 124, wingsArena);
        world.Step(0, 0);
        world.Step(Jump, 0);
        Require(world.Actors[0].Wings != 0 && world.Actors[0].WingUsed != 0 &&
            world.Actors[0].JumpSpeed == T.Player.WingJumpSpeed, "wings grant a separate airborne jump");
        world.Step(Up | Dodge, 0);
        world.Step(Up | DodgeAlt, 0);
        Require(world.Actors[0].Dash == 0 && world.Actors[0].Vy < -T.Player.WingJumpSpeed,
            "wing jump chains into an upward cancel");

        world = At(132, 210);
        int beforeHover = world.Actors[0].Y;
        for (int cycle = 0; cycle < 3; cycle++)
        {
            world.Step(Up | Dodge, 0);
            world.Step(Up | DodgeAlt, 0);
            for (int i = 1; i < T.Player.DodgeCooldownTicks; i++)
                world.Step(Up, 0);
        }
        Require(world.Actors[0].Y < beforeHover, "repeated upward cancels gain height");

        world = At(132, 210);
        world.Step(Down | Dodge, 0);
        world.Step(Down | DodgeAlt, 0);
        Require(world.Actors[0].Vy > T.Player.FastFallSpeed, "downward tap cancel briefly beats fast fall");

        world = At(264, 100);
        world.Step(Up | Dodge, 0);
        Require(world.Actors[0].Coyote == T.Player.CoyoteTicks, "upward dodge starts with ordinary ground grace");
        world.Step(Up | DodgeAlt, 0);
        ReplayStep(world, Up | Jump, "normal coyote jump after upward dodge");
        Require(world.Actors[0].Vy < 0 && world.Actors[0].Coyote == 0 &&
            world.Impacts.Any(impact => impact.Kind == ImpactKind.Jump && impact.Target == 0),
            "upward cancel into delayed jump");
        for (int i = 1; i < T.Player.DodgeCooldownTicks - 1; i++)
            world.Step(Up | Jump, 0);
        world.Step(Up | Dodge, 0);
        Require(world.Actors[0].Dash > 0 && world.Actors[0].Vy < 0, "elevator second upward dodge");

        var floorOnly = new ArenaDefinition(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1Spawn, 150, 180, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2Spawn, 250, 180, 1, 1),
            new ArenaPiece(ArenaPieceKind.SolidBlock, 0, 180, CoopWorld.Width, 10)
        });
        foreach (var direction in new[] { Up, Up | Right })
        {
            var airborne = At(150, 180, floorOnly);
            airborne.Step(direction | Dodge, 0);
            Require(airborne.Actors[0].Coyote == T.Player.CoyoteTicks, "upward dodge adds no extra grace");
            for (int tick = 0; tick < T.Player.CoyoteTicks; tick++)
                airborne.Step(direction | Dodge, 0);
            ReplayStep(airborne, direction | Jump, "upward dodge after ordinary grace expires");
            Require((airborne.Sounds & WorldSound.Jump) == 0, "expired coyote cannot jump out of an upward dodge");
        }

        var openAir = At(60, 35);
        openAir.Step(Up | Dodge, 0);
        ReplayStep(openAir, Up | Jump, "open-air upward dodge");
        Require(openAir.Actors[0].Dash > 0 && (openAir.Sounds & WorldSound.Jump) == 0,
            "upward dodge started in open air does not grant a jump");

        world = At();
        world.Step(Right | Shoot, 0);
        world.Step(Right | Shoot | ShootAlt, 0);
        world.Step(Right | ShootAlt, 0);
        world.Step(Right, 0);
        Require(world.Stats.Shots == 2 && world.Actors[0].Ammo == T.Player.StartingArrows - 2, "adjacent-tick stagger shot");

        world = At();
        var player = world.Actors[0];
        world.FixtureArrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 2, X = player.X, Y = player.Y - 5 * S, Vx = T.Arrows.ArrowLaunchSpeed * S / 60 };
        world.Step(0, 0);
        Require(world.Arrows[0].Mode == 3 && world.Actors[0].Respawn == 0, "a hit starts a twitch window");
        for (int i = 1; i < T.Player.HitGraceTicks; i++)
            world.Step(0, 0);
        world.Step(Right | Dodge, 0);
        Require(world.Stats.Catches == 1 && world.Actors[0].CatchStop > 0 && world.Actors[0].Vx == 0,
            "twitch catch at last eligible tick stops the player");
        byte[] snapshot = world.InitialSnapshot();
        world.Step(Right | DodgeAlt, 0);
        Require(world.Actors[0].CatchStop == 0 && world.Actors[0].MiracleTick == world.Tick,
            "miracle tap-cancel exits catch stop");
        var replay = At();
        replay.Load(snapshot);
        replay.Step(Right | DodgeAlt, 0);
        Require(replay.InitialSnapshot().AsSpan().SequenceEqual(world.InitialSnapshot()), "miracle rollback replay");
        replay.Load(snapshot);
        replay.Step(Right | Jump, 0);
        Require(replay.Actors[0].CatchStop == 0 && replay.Actors[0].MiracleTick == replay.Tick &&
            replay.Actors[0].Vy < 0, "miracle jump-cancel bounces out of the catch stop");
        world = At();
        player = world.Actors[0];
        world.FixtureArrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 2, X = player.X, Y = player.Y - 5 * S, Vx = T.Arrows.ArrowLaunchSpeed * S / 60 };
        world.Step(0, 0);
        for (int i = 0; i < T.Player.HitGraceTicks; i++) world.Step(0, 0);
        world.Step(Right | Dodge, 0);
        Require(world.Stats.Catches == 0 && world.Actors[0].Respawn != 0,
            "twitch catch one tick late cannot undo damage");
        Console.WriteLine("Advanced movement checks passed.");
    }
}
