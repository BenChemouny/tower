using System;
using System.Linq;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Diagnostics;

internal static partial class MovementChecks
{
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
}
