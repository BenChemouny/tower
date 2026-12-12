using System;
using System.Linq;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Diagnostics;

internal static partial class MovementChecks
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

    private static void ReplayStep(CoopWorld world, CoopInput input, string label)
    {
        var replay = At(arena: world.Arena);
        replay.Load(world.InitialSnapshot());
        world.Step(input, 0);
        replay.Step(input, 0);
        Require(replay.InitialSnapshot().AsSpan().SequenceEqual(world.InitialSnapshot()), label + " rollback");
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
