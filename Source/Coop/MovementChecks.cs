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

    public static void Run()
    {
        if (T.JumpBufferTicks == 6)
        {
            var valid = At(214, 94);
            valid.Step(Jump, 0);
            for (int i = 0; i < 6; i++) valid.Step(0, 0);
            Require(valid.Actors[0].Vy < 0, "jump buffers six ticks before contact");
            var early = At(214, 93);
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
            world.Actors[0].Cooldown == T.DodgeCooldownTicks, "tap cancel preserves boost and starts cooldown");

        world = At(130, 213);
        world.Step(Up | Dodge, 0);
        for (int i = 0; i < T.DodgeTicks; i++)
            world.Step(Up | Dodge, 0);
        if (T.DodgeHoldTicks > 0)
            Require(world.Actors[0].Dash > 0 && world.Actors[0].Vx == 0 &&
                world.Actors[0].Vy == 0 && world.Actors[0].Cooldown == 0, "held dodge stall");
        for (int i = 0; i < T.DodgeHoldTicks; i++)
            world.Step(Up | Dodge, 0);
        Require(world.Actors[0].Dash == 0 && world.Actors[0].Cooldown == T.DodgeCooldownTicks,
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
        Require(world.Actors[0].JumpSpeed == T.PadJumpSpeed, "delayed dodge jump retains jump-pad boost");

        var twoPads = new ArenaDefinition(ArenaDefinition.Default.Pieces.ToArray()
            .Append(new ArenaPiece(ArenaPieceKind.JumpPad, 40, 177, 20, 3)));
        world = At(46, 180, twoPads);
        world.Step(Jump, 0);
        Require(world.Actors[0].JumpSpeed == T.PadJumpSpeed &&
            world.Impacts.Any(impact => impact.Kind == ImpactKind.Jump && impact.JumpPad == 2),
            "pad boost reports the specific pad that launched the actor");

        var wingsArena = new ArenaDefinition(ArenaDefinition.Default.Pieces.ToArray()
            .Append(new ArenaPiece(ArenaPieceKind.Wings, 150, 115, 15, 14)));
        world = At(157, 124, wingsArena);
        world.Step(0, 0);
        world.Step(Jump, 0);
        Require(world.Actors[0].Wings != 0 && world.Actors[0].WingUsed != 0 &&
            world.Actors[0].JumpSpeed == T.WingJumpSpeed, "wings grant a separate airborne jump");
        world.Step(Up | Dodge, 0);
        world.Step(Up | DodgeAlt, 0);
        Require(world.Actors[0].Dash == 0 && world.Actors[0].Vy < -T.WingJumpSpeed,
            "wing jump chains into an upward cancel");

        world = At(132, 210);
        int beforeHover = world.Actors[0].Y;
        for (int cycle = 0; cycle < 3; cycle++)
        {
            world.Step(Up | Dodge, 0);
            world.Step(Up | DodgeAlt, 0);
            for (int i = 1; i < T.DodgeCooldownTicks; i++)
                world.Step(Up, 0);
        }
        Require(world.Actors[0].Y < beforeHover, "repeated upward cancels gain height");

        world = At(132, 210);
        world.Step(Down | Dodge, 0);
        world.Step(Down | DodgeAlt, 0);
        Require(world.Actors[0].Vy > 1024, "downward tap cancel briefly beats fast fall");

        world = At(264, 100);
        world.Step(Up | Dodge, 0);
        world.Step(Up | DodgeAlt, 0);
        world.Step(Up | Jump, 0);
        Require(world.Actors[0].Vy < 0 && world.Actors[0].Coyote == 0,
            "upward cancel into delayed jump");
        for (int i = 1; i < T.DodgeCooldownTicks - 1; i++)
            world.Step(Up | Jump, 0);
        world.Step(Up | Dodge, 0);
        Require(world.Actors[0].Dash > 0 && world.Actors[0].Vy < 0, "elevator second upward dodge");

        world = At();
        world.Step(Right | Shoot, 0);
        world.Step(Right | Shoot | ShootAlt, 0);
        world.Step(Right | ShootAlt, 0);
        world.Step(Right, 0);
        Require(world.Stats.Shots == 2 && world.Actors[0].Ammo == T.StartingArrows - 2, "adjacent-tick stagger shot");

        world = At();
        var player = world.Actors[0];
        world.Arrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 2, X = player.X, Y = player.Y - 5 * S, Vx = T.ArrowLaunchSpeed * S / 60 };
        world.Step(0, 0);
        Require(world.Arrows[0].Mode == 3 && world.Actors[0].Shield == 1, "a hit starts a twitch window");
        for (int i = 1; i < T.HitGraceTicks; i++)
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
        world.Arrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 2, X = player.X, Y = player.Y - 5 * S, Vx = T.ArrowLaunchSpeed * S / 60 };
        world.Step(0, 0);
        for (int i = 0; i < T.HitGraceTicks; i++) world.Step(0, 0);
        world.Step(Right | Dodge, 0);
        Require(world.Stats.Catches == 0 && world.Actors[0].Shield == 0,
            "twitch catch one tick late cannot undo damage");
        Console.WriteLine("Advanced movement checks passed.");
    }
}
