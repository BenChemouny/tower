using System;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Session.Practice;

internal sealed class MovementLabDemo
{
    private const int LeadInTicks = 36;
    private readonly record struct Cue(int Ticks, CoopInput Input = 0, bool FeedArrow = false, bool UntilSlide = false);
    private readonly Cue[][] routes;
    private readonly byte[] start;
    private int route, cue, elapsed;
    private int leadIn = LeadInTicks;
    private bool skipNextTick;

    public CoopWorld World { get; }

    public MovementLabDemo(MovementLab.Drill drill, CoopWorld practice)
    {
        World = new CoopWorld(practice.Tuning, solo: true, arena: practice.Arena);
        start = World.InitialSnapshot();
        routes = Routes(drill, practice.Tuning);
    }

    public void Advance(bool singleStep, bool fullSpeed = false)
    {
        if (!singleStep && leadIn > 0)
        {
            leadIn--;
            return;
        }
        if (!singleStep && !fullSpeed && skipNextTick)
        {
            skipNextTick = false;
            return;
        }
        leadIn = 0;

        var cues = routes[route];
        if (cue == cues.Length)
        {
            World.Load(start);
            route = (route + 1) % routes.Length;
            cue = elapsed = 0;
            leadIn = LeadInTicks;
            skipNextTick = false;
            return;
        }

        var frame = cues[cue];
        if (frame.FeedArrow && elapsed == 0)
            MovementLab.LaunchArrow(World);
        World.Step(frame.Input, 0, seeking: false);
        if (++elapsed == frame.Ticks || frame.UntilSlide && World.Actors[0].Slide != 0)
        {
            elapsed = 0;
            cue++;
        }
        skipNextTick = true;
    }

    private static Cue[][] Routes(MovementLab.Drill drill, GameplayTuning tuning)
    {
        int recovery = Math.Max(1, tuning.Player.DodgeCooldownTicks - 1);
        return drill switch
        {
            MovementLab.Drill.Dash =>
            [
                [new(1, Right | Dodge), new(9, Right | DodgeAlt), new(23, Right), new(20)],
                [new(1, Right | Dodge), new(22, Right | Jump), new(20)],
                [new(1, Right | Dodge), new(tuning.Player.DodgeTicks + 18)]
            ],
            MovementLab.Drill.Slide =>
            [
                [new(1, Right | Down | Dodge), new(6, Right | Down | DodgeAlt | Jump), new(15, Right | Jump), new(20)],
                [new(1, Right | Down | Dodge), new(1, Right | Down | DodgeAlt), new(18, Right | Down | Jump), new(20)],
                [new(1, Right | Down | Dodge), new(9, Right | DodgeAlt), new(22, Right), new(20)]
            ],
            MovementLab.Drill.StoredJump =>
                [[new(8, Right | Dodge), new(20, Right | Jump), new(20)]],
            MovementLab.Drill.WaveDash =>
            [
                [new(1, Right | Dodge), new(9, Right | DodgeAlt), new(22, Right | Jump), new(20)],
                [new(tuning.Player.DodgeTicks, Right | Down | Dodge, UntilSlide: true), new(18, Right | Down | Jump), new(20)]
            ],
            MovementLab.Drill.WallJump =>
                [[new(1, Up | Dodge), new(1, Left | Jump), new(6, Up | Left | Jump | DodgeAlt), new(16, Left | Jump), new(20)]],
            MovementLab.Drill.AirHypers =>
            [
                [new(1, Up | Dodge), new(1, Up | DodgeAlt), new(recovery, Up),
                 new(1, Up | Dodge), new(1, Up | DodgeAlt), new(recovery, Up),
                 new(1, Up | Dodge), new(6, Up | DodgeAlt), new(20)]
            ],
            MovementLab.Drill.Catch =>
            [
                [new(18, FeedArrow: true), new(1, Right | Dodge), new(8, Right | DodgeAlt), new(20)],
                [new(18, FeedArrow: true), new(1, Right | Dodge), new(7, Right | Shoot), new(20)]
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(drill))
        };
    }
}
