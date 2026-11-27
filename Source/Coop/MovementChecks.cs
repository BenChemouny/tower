using System;
using System.Linq;
using static Tower.CoopInput;

namespace Tower;

internal static class MovementChecks
{
    private static GameplayTuning T => GameplayConfiguration.Current;
    private const int S = CoopWorld.Scale;

    private static CoopWorld At(int x = 214, int y = 100, ArenaDefinition arena = null)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena);
        world.Actors[0].X = x * S;
        world.Actors[0].Y = y * S;
        for (int i = CoopWorld.GroundEnemy; i < world.Actors.Length; i++)
            world.Actors[i].Respawn = int.MaxValue;
        return world;
    }

    private static void Require(bool value, string label)
    {
        if (!value)
            throw new InvalidOperationException($"Movement check failed: {label}.");
    }

    private static void CheckMovementCurves()
    {
        var floor = new ArenaPiece(ArenaPieceKind.Solid, 0, 180, 320, 10);
        CoopWorld Lane(bool lowCeiling = false)
        {
            var pieces = new[]
            {
                new ArenaPiece(ArenaPieceKind.Player1, 50, 180, 1, 1),
                new ArenaPiece(ArenaPieceKind.Player2, 250, 180, 1, 1),
                floor
            };
            var arena = new ArenaDefinition(lowCeiling
                ? pieces.Append(new ArenaPiece(ArenaPieceKind.Solid, 57, 164, 50, 4))
                : pieces);
            return At(50, 180, arena);
        }

        var run = Lane();
        const int topSpeed = 384;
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

        if (T.Player.ActorWidthPixels == 9 && T.Player.ActorHeightPixels == 18)
        {
            var ledge = At(275, 64);
            ledge.Actors[0].Vy = S;
            ledge.Step(Right, 0);
            Require(ledge.Actors[0].Ledge == 1 && ledge.Actors[0].Y == 64 * S, "held ledge stops a fall");
            ledge.Step(Right | Jump, 0);
            Require(ledge.Actors[0].Vy < 0 && ledge.Actors[0].Y < 64 * S, "jump leaves the ledge");
        }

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
            new ArenaPiece(ArenaPieceKind.Player1, 45, 100, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2, 250, 100, 1, 1),
            new ArenaPiece(ArenaPieceKind.MovingX, 40, 100, 30, 10, travel: 20)
        });
        const int runSpeed = 384;
        void WalkOff(CoopWorld playerWorld)
        {
            playerWorld.Actors[0].X = 40 * S - playerWorld.ActorWidth * S / 2 + S / 2;
            playerWorld.Actors[0].Y = 100 * S;
            playerWorld.Step(0, 0);
            playerWorld.Actors[0].Vx = -runSpeed;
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
            impact.Vx == -runSpeed - 100 + S), "coyote jump inherits horizontal platform motion");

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
            impact.Vx == -runSpeed - 100), "coyote jump after lift window expires gets no platform motion");
    }

    public static void Run()
    {
        CheckMovementCurves();
        CheckLiftMomentum();
        if (T.Player.JumpBufferTicks == 6 && T.Player.FallSpeed >= 8 * T.Player.JumpGravity)
        {
            var valid = At();
            valid.Actors[0].Y -= 28 * T.Player.JumpGravity - 1;
            valid.Step(Jump, 0);
            for (int i = 0; i < 6; i++) valid.Step(0, 0);
            Require(valid.Actors[0].Vy < 0, "jump buffers six ticks before contact");
            var early = At();
            early.Actors[0].Y -= 36 * T.Player.JumpGravity - 1;
            early.Step(Jump, 0);
            for (int i = 0; i < 7; i++) early.Step(0, 0);
            Require(early.Actors[0].Vy >= 0, "jump one tick too early expires");
        }

        var world = At();
        world.Step(Right | Dodge | DodgeAlt, 0);
        Require(world.Actors[0].Dash > 0, "same-tick Dodge edges start one dodge");
        world.Step(Right, 0);
        world.Step(Right | DodgeAlt, 0);
        Require(world.Actors[0].Dash == 0 && world.Actors[0].Vx > 384 &&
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
        var hyper = At();
        hyper.Step(Right | Down | Dodge, 0);
        hyper.Step(Right | DodgeAlt | Jump, 0);
        Require(hyper.Actors[0].Vy < 0 && hyper.Actors[0].Vx > super.Actors[0].Vx, "hyper jump beats super jump speed");

        world = At(275, 136);
        world.Step(Up | Dodge, 0);
        world.Step(Left | Jump, 0);
        Require(world.Actors[0].Dash > 0 && world.Actors[0].Vx < 0 && world.Actors[0].Vy < 0,
            "wall jump during dodge retains catch window");
        world.Step(Left | Jump | DodgeAlt, 0);
        Require(world.Actors[0].Dash == 0 && world.Actors[0].Vx < 0, "wall jump then tap cancel");

        world = At(250, 100);
        world.Step(Up | Dodge, 0);
        world.Step(Up | DodgeAlt, 0);
        world.Step(Up | Jump, 0);
        Require(world.Actors[0].JumpSpeed == T.Tiles.PadJumpSpeed, "delayed dodge jump retains jump-pad boost");

        var twoPads = new ArenaDefinition(ArenaDefinition.Default.Pieces.ToArray()
            .Append(new ArenaPiece(ArenaPieceKind.JumpPad, 40, 177, 20, 3)));
        world = At(46, 180, twoPads);
        world.Step(Jump, 0);
        Require(world.Actors[0].JumpSpeed == T.Tiles.PadJumpSpeed &&
            world.Impacts.Any(impact => impact.Kind == ImpactKind.Jump && impact.JumpPad == 2),
            "pad boost reports the specific pad that launched the actor");

        var wingsArena = new ArenaDefinition(ArenaDefinition.Default.Pieces.ToArray()
            .Append(new ArenaPiece(ArenaPieceKind.Wings, 150, 115, 15, 14)));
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
        world.Step(Up | DodgeAlt, 0);
        world.Step(Up | Jump, 0);
        Require(world.Actors[0].Vy < 0 && world.Actors[0].Coyote == 0,
            "upward cancel into delayed jump");
        for (int i = 1; i < T.Player.DodgeCooldownTicks - 1; i++)
            world.Step(Up | Jump, 0);
        world.Step(Up | Dodge, 0);
        Require(world.Actors[0].Dash > 0 && world.Actors[0].Vy < 0, "elevator second upward dodge");

        world = At();
        world.Step(Right | Shoot, 0);
        world.Step(Right | Shoot | ShootAlt, 0);
        world.Step(Right | ShootAlt, 0);
        world.Step(Right, 0);
        Require(world.Stats.Shots == 2 && world.Actors[0].Ammo == T.Player.StartingArrows - 2, "adjacent-tick stagger shot");

        world = At();
        var player = world.Actors[0];
        world.Arrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 2, X = player.X, Y = player.Y - 5 * S, Vx = T.Arrows.ArrowLaunchSpeed * S / 60 };
        world.Step(0, 0);
        Require(world.Arrows[0].Mode == 3 && world.Actors[0].Shield == 1, "a hit starts a twitch window");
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
        world.Arrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 2, X = player.X, Y = player.Y - 5 * S, Vx = T.Arrows.ArrowLaunchSpeed * S / 60 };
        world.Step(0, 0);
        for (int i = 0; i < T.Player.HitGraceTicks; i++) world.Step(0, 0);
        world.Step(Right | Dodge, 0);
        Require(world.Stats.Catches == 0 && world.Actors[0].Shield == 0,
            "twitch catch one tick late cannot undo damage");
        Console.WriteLine("Advanced movement checks passed.");
    }
}
