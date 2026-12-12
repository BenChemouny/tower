using System;
using System.Linq;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Diagnostics;

internal static partial class MovementChecks
{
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
}
