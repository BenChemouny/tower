using System;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Session.Practice;

internal sealed class MovementLab
{
    internal enum Drill { Dash, Slide, StoredJump, WaveDash, WallJump, AirHypers, Catch }
    internal readonly record struct Station(string Name, ArenaPoint Start, string Instructions);
    internal readonly record struct Trace(int Tick, CoopInput Held, CoopInput Edges, string Action);

    private static readonly Station[] stations =
    {
        new("DASH", new(26, 215), "Tap {1} just after {0} for a hyper. Jump after {0} to launch."),
        new("SLIDE", new(254, 215), "Dodge down-right. Jump low or tap {1} before jumping for height."),
        new("STORED JUMP", new(147, 154), "Dodge off the shelf. Jump within 12 ticks of the edge."),
        new("WAVE DASH", new(32, 191), "Dodge in midair. Tap {1}, then hold jump before landing."),
        new("WALL JUMP", new(228, 200), $"Jump off the wall. Tap {{1}} within {CoopWorld.WallJumpCancelWindow} ticks."),
        new("AIR HYPERS", new(87, 215), "Hold up. Tap {0} then {1}. Repeat after cooldown."),
        new("CATCH", new(309, 116), "Feed an arrow. Dodge into it, then tap {1} to cancel and shoot.")
    };

    public static ReadOnlySpan<Station> Stations => stations;
    public Drill Selected { get; private set; }
    public Station Current => stations[(int)Selected];
    public MovementLabDemo Demo { get; private set; }
    public bool GhostFullSpeed { get; private set; }
    private readonly ArenaDefinition layout = LevelFiles.LoadMovementLab();
    private readonly Trace[] history = new Trace[5];
    private int historyCount, nextTrace, feedTicks;
    private CoopInput priorInput;
    private MovementAction priorMove;
    private bool airborneTap;
    public int FeedTicks => feedTicks;
    public bool Waiting { get; private set; }
    public int HistoryCount => historyCount;
    public string LastAction { get; private set; }
    public Trace Recent(int index) => history[(nextTrace - 1 - index + history.Length) % history.Length];

    public const int InputWindow = 16;
    private readonly (CoopInput Player, CoopInput Ghost)[] samples = new (CoopInput, CoopInput)[InputWindow];
    private int nextSample;

    public void TrackInputs(CoopInput player)
    {
        samples[nextSample] = (player, (CoopInput)Demo.World.Actors[0].Previous);
        nextSample = (nextSample + 1) % samples.Length;
    }

    public (CoopInput Player, CoopInput Ghost) Sample(int column) => samples[(nextSample + column) % samples.Length];

    public void ToggleGhostSpeed() => GhostFullSpeed = !GhostFullSpeed;

    public void AdvanceGhost(bool singleStep) => Demo.Advance(singleStep, GhostFullSpeed);

    public CoopWorld Restart(Drill drill)
    {
        Selected = drill;
        nextSample = 0;
        Array.Clear(samples);
        var pieces = layout.Pieces.ToArray();
        int start = Array.FindIndex(pieces, piece => piece.Kind == ArenaPieceKind.Player1Spawn);
        pieces[start] = new ArenaPiece(ArenaPieceKind.Player1Spawn, Current.Start.X, Current.Start.Y, 1, 1);
        historyCount = nextTrace = feedTicks = 0;
        priorInput = 0;
        priorMove = MovementAction.None;
        airborneTap = false;
        LastAction = null;
        Waiting = true;
        var practice = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: new ArenaDefinition(pieces, wavesEnabled: false));
        Demo = new MovementLabDemo(drill, practice);
        return practice;
    }

    public void FeedArrow()
    {
        if (Selected == Drill.Catch && feedTicks == 0)
            feedTicks = 30;
    }

    public void BeforeStep(CoopWorld world)
    {
        Waiting = false;
        if (feedTicks > 0 && --feedTicks == 0)
            LaunchArrow(world);
    }

    internal static void LaunchArrow(CoopWorld world) => world.LaunchPracticeArrow(372, 107, -1);

    public void AfterStep(CoopWorld world, CoopInput input, in CoopWorld.Actor before, int shotsBefore)
    {
        var move = world.SoloMovement;
        string action = move switch
        {
            MovementAction.None => "",
            MovementAction.Dodge => "Dodge",
            MovementAction.Slide => "Slide dodge",
            MovementAction.TapCancel when world.ActionTick - before.DashStarted <= 2 => "Hyper dash",
            MovementAction.TapCancel => "Tap cancel",
            MovementAction.SlideTapCancel => "Skate",
            MovementAction.SlideLanding => "Landed slide",
            MovementAction.SlideHop => "Low slide hop",
            MovementAction.Jump or MovementAction.LandingJump when before.SlideTapJump ||
                priorMove == MovementAction.SlideTapCancel && before.Boost > 0 => "Tall slide jump",
            MovementAction.DashJump => "Dodge jump",
            MovementAction.StoredJump => "Stored jump",
            MovementAction.WallJump => "Wall jump",
            MovementAction.DashWallJump => "Dodge wall jump",
            MovementAction.WallJumpCancel when before.WallJumpCancelTicks == 0 => "Wall cancel +0t",
            MovementAction.WallJumpCancel => $"Wall cancel +{CoopWorld.WallJumpCancelWindow - before.WallJumpCancelTicks + 1}t",
            MovementAction.Jump or MovementAction.LandingJump when airborneTap && before.Boost > 0 => "Wave dash",
            MovementAction.LandingJump => "Buffered jump",
            _ => "Jump"
        };
        if (Selected == Drill.WallJump && move == MovementAction.None && before.WallJumpCancelTicks > 0 &&
            world.Actors[0].WallJumpCancelTicks == 0)
            action = "Window closed";
        if ((world.Sounds & WorldSound.Catch) != 0)
            action = "Arrow caught";
        else if ((world.Sounds & WorldSound.Miracle) != 0)
            action = before.CatchStop == world.Tuning.Player.CatchStopTicks && world.ActionTick - before.DashStarted <= 2
                ? "Miracle grab" : "Catch cancel";
        if (world.Stats.Shots != shotsBefore)
        {
            string shot = before.CatchStop > 0 || (LastAction is "Arrow caught" or "Catch cancel" or "Miracle grab") && before.FollowupShotTicks > 0
                ? "Counter-shot" : before.Dash > 0 || before.FollowupShotTicks > 0 ? "Dash shot" : "Shot";
            action = action.Length == 0 ? shot : $"{action} + {shot}";
        }
        if (move != MovementAction.None)
        {
            priorMove = move;
            airborneTap = move == MovementAction.TapCancel && world.Actors[0].Vy != 0;
        }
        if (action != "")
            LastAction = action;
        if (input == priorInput && action == "")
            return;
        history[nextTrace] = new Trace(world.Tick, input, (CoopInput)world.Actors[0].Pressed, action);
        nextTrace = (nextTrace + 1) % history.Length;
        historyCount = Math.Min(historyCount + 1, history.Length);
        priorInput = input;
    }
}
