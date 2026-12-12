using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Practice;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Headless.Tests;

public sealed class MovementLabTests
{
    [Test]
    public void GhostSpeedChangesInPlaceAndSurvivesChangingDrills()
    {
        var lab = new MovementLab();
        var live = lab.Restart(MovementLab.Drill.Dash);
        var ghost = lab.Demo.World;
        var liveStart = live.InitialSnapshot();
        for (int i = 0; i < 120 && ghost.Tick == 0; i++) lab.AdvanceGhost(singleStep: false);
        Assert.That(ghost.Tick, Is.EqualTo(1));
        lab.AdvanceGhost(singleStep: false);
        Assert.That(ghost.Tick, Is.EqualTo(1));
        lab.AdvanceGhost(singleStep: false);
        Assert.That(ghost.Tick, Is.EqualTo(2));

        lab.ToggleGhostSpeed();
        Assert.That(ghost.Tick, Is.EqualTo(2));
        for (int i = 0; i < 3; i++) lab.AdvanceGhost(singleStep: false);
        Assert.That(ghost.Tick, Is.EqualTo(5));
        lab.ToggleGhostSpeed();
        lab.AdvanceGhost(singleStep: true);
        lab.AdvanceGhost(singleStep: true);
        Assert.That(ghost.Tick, Is.EqualTo(7));
        Assert.That(live.InitialSnapshot(), Is.EqualTo(liveStart));

        lab.ToggleGhostSpeed();
        lab.Restart(MovementLab.Drill.Slide);
        Assert.That(lab.GhostFullSpeed, Is.True);
        Assert.That(lab.Demo.World.Tick, Is.Zero);
    }

    [Test]
    public void InputStripKeepsPairedSamplesInTimeOrderAndClearsOnRetry()
    {
        var lab = new MovementLab();
        lab.Restart(MovementLab.Drill.WallJump);
        for (int i = 0; i < MovementLab.InputWindow; i++)
            lab.TrackInputs(Left);
        lab.AdvanceGhost(singleStep: true);
        lab.TrackInputs(Jump);
        Assert.That(lab.Sample(0), Is.EqualTo((Left, (CoopInput)0)));
        Assert.That(lab.Sample(MovementLab.InputWindow - 1), Is.EqualTo((Jump, Up | Dodge)));
        lab.Restart(lab.Selected);
        for (int i = 0; i < MovementLab.InputWindow; i++)
            Assert.That(lab.Sample(i), Is.EqualTo(((CoopInput)0, (CoopInput)0)));
    }

    [TestCase((int)MovementLab.Drill.Dash, 0, MovementAction.TapCancel)]
    [TestCase((int)MovementLab.Drill.Dash, 1, MovementAction.DashJump)]
    [TestCase((int)MovementLab.Drill.Slide, 0, MovementAction.SlideHop)]
    [TestCase((int)MovementLab.Drill.Slide, 1, MovementAction.Jump)]
    [TestCase((int)MovementLab.Drill.Slide, 2, MovementAction.SlideTapCancel)]
    [TestCase((int)MovementLab.Drill.StoredJump, 0, MovementAction.StoredJump)]
    [TestCase((int)MovementLab.Drill.WaveDash, 0, MovementAction.Jump)]
    [TestCase((int)MovementLab.Drill.WaveDash, 1, MovementAction.SlideHop)]
    [TestCase((int)MovementLab.Drill.WallJump, 0, MovementAction.WallJumpCancel)]
    [TestCase((int)MovementLab.Drill.AirHypers, 0, MovementAction.TapCancel)]
    public void GhostExecutesTheDrillAndReturnsToTheStart(int drill, int pass, MovementAction action)
    {
        var lab = new MovementLab();
        var live = lab.Restart((MovementLab.Drill)drill);
        var demo = lab.Demo;
        var start = live.InitialSnapshot();
        for (int i = 0; i < pass; i++) PlayGhostPass(demo);
        WorldImpact launch = default;
        var actions = PlayGhostPass(demo, world =>
        {
            foreach (var impact in world.Impacts)
                if (impact.Kind == ImpactKind.Jump) launch = impact;
        });
        Assert.That(actions, Does.Contain(action), $"Recorded actions: {string.Join(", ", actions.Where(move => move != MovementAction.None))}");
        if ((MovementLab.Drill)drill == MovementLab.Drill.WaveDash && pass == 0)
        {
            Assert.That(launch.Y, Is.InRange(214 * CoopWorld.Scale, 215 * CoopWorld.Scale));
            Assert.That(launch.Vx, Is.GreaterThan(3 * CoopWorld.Scale));
        }
        Assert.That(demo.World.InitialSnapshot(), Is.EqualTo(start));
        Assert.That(live.InitialSnapshot(), Is.EqualTo(start));
    }

    [Test]
    public void CatchGhostLoopsThroughTheCancelAndCounterShot()
    {
        var lab = new MovementLab();
        var live = lab.Restart(MovementLab.Drill.Catch);
        var demo = lab.Demo;
        WorldSound sounds = 0;
        int catches = 0, shots = 0;
        PlayGhostPass(demo, world => { sounds |= world.Sounds; catches = world.Stats.Catches; });
        Assert.That(catches, Is.EqualTo(1));
        Assert.That(sounds.HasFlag(WorldSound.Miracle), Is.True);
        PlayGhostPass(demo, world => shots = world.Stats.Shots);
        Assert.That(shots, Is.EqualTo(1));
        Assert.That(live.Stats.Catches, Is.Zero);
        Assert.That(live.Stats.Shots, Is.Zero);
    }

    [Test]
    public void StationsBelongToTheirOwnArenaAndResetTheTrace()
    {
        var lab = new MovementLab();
        foreach (var drill in Enum.GetValues<MovementLab.Drill>())
        {
            var world = lab.Restart(drill);
            Assert.That(world.Arena.WavesEnabled, Is.False);
            Assert.That(world.Arena.PvP, Is.False);
            Assert.That(world.Arena.Enemies.Length, Is.Zero);
            Assert.That(world.Arena.Spawn(0), Is.EqualTo(lab.Current.Start));
            Assert.That(lab.Waiting, Is.True);
            Assert.That(lab.HistoryCount, Is.Zero);
            Step(lab, world, Right);
            Assert.That(lab.HistoryCount, Is.EqualTo(1));
            Assert.That(lab.Recent(0).Edges, Is.EqualTo(Right));
        }
        Assert.That(LevelFiles.List().Any(level => level.Name == "movement-lab"), Is.False);
    }

    [Test]
    public void StationGeometrySupportsThePracticedRoutes()
    {
        var lab = new MovementLab();
        var world = lab.Restart(MovementLab.Drill.Dash);
        Step(lab, world, Right | Dodge);
        Step(lab, world, Right | DodgeAlt);
        Assert.That(lab.LastAction, Is.EqualTo("Hyper dash"));

        world = lab.Restart(MovementLab.Drill.Slide);
        Step(lab, world, Right | Down | Dodge);
        Step(lab, world, Right | Down | DodgeAlt | Jump);
        Assert.That(lab.LastAction, Is.EqualTo("Low slide hop"));
        Assert.That(lab.Recent(0).Edges & (DodgeAlt | Jump), Is.EqualTo(DodgeAlt | Jump));
        for (int i = 0; i < 18; i++) Step(lab, world, Right | Jump);
        Assert.That(world.Actors[0].X, Is.GreaterThan(337 * CoopWorld.Scale), "The low hop clears the roof lane with Jump held.");

        world = lab.Restart(MovementLab.Drill.Slide);
        Step(lab, world, Right | Down | Dodge);
        Step(lab, world, Right | Down | DodgeAlt);
        Step(lab, world, Right | Down | Jump);
        Assert.That(lab.LastAction, Is.EqualTo("Tall slide jump"));

        world = lab.Restart(MovementLab.Drill.StoredJump);
        Step(lab, world, Right | Dodge);
        for (int i = 0; i < 7; i++) Step(lab, world, Right);
        Assert.That(world.Actors[0].X, Is.GreaterThan(173 * CoopWorld.Scale));
        Step(lab, world, Right | Jump);
        Assert.That(lab.LastAction, Is.EqualTo("Stored jump"));

        world = lab.Restart(MovementLab.Drill.WaveDash);
        Step(lab, world, Right | Dodge);
        Step(lab, world, Right | DodgeAlt);
        for (int i = 0; i < 12 && world.Actors[0].Y < 205 * CoopWorld.Scale; i++) Step(lab, world, Right);
        for (int i = 0; i < 6; i++) Step(lab, world, Right | Jump);
        Assert.That(lab.LastAction, Is.EqualTo("Wave dash"));

        world = lab.Restart(MovementLab.Drill.WallJump);
        Step(lab, world, Up | Dodge);
        Step(lab, world, Left | Jump);
        Assert.That(lab.LastAction, Is.EqualTo("Dodge wall jump"));
        Assert.That(world.Actors[0].Vx, Is.Negative);
        int lip = 174 * CoopWorld.Scale;
        for (int i = 0; i < 26 && (world.Actors[0].Vy != 0 || world.Actors[0].Y < lip - CoopWorld.Scale); i++)
            Step(lab, world, Left | Jump);
        Assert.That(world.Actors[0].Y, Is.InRange(lip - CoopWorld.Scale, lip), "The wall launch reaches the left shelf.");

        world = lab.Restart(MovementLab.Drill.AirHypers);
        int startY = world.Actors[0].Y;
        for (int cycle = 0; cycle < 3; cycle++)
        {
            Step(lab, world, Up | Dodge);
            Step(lab, world, Up | DodgeAlt);
            for (int i = 1; i < world.Tuning.Player.DodgeCooldownTicks; i++) Step(lab, world, Up);
        }
        Assert.That(world.Actors[0].Y, Is.LessThan(startY));
    }

    [TestCase(false, 0, "Miracle grab")]
    [TestCase(false, 1, "Catch cancel")]
    [TestCase(true, 0, "Counter-shot")]
    public void RepeatableCatchFeedSupportsBothFollowups(bool shoot, int delay, string result)
    {
        var lab = new MovementLab();
        var world = lab.Restart(MovementLab.Drill.Catch);
        lab.FeedArrow();
        for (int i = 0; i < 55; i++)
        {
            var arrow = world.Arrows[0];
            if (arrow.Mode == 1 && arrow.X - world.Actors[0].X <= 11 * CoopWorld.Scale)
                break;
            Step(lab, world, 0);
        }
        Step(lab, world, Right | Dodge);
        Assert.That(lab.LastAction, Is.EqualTo("Arrow caught"));
        for (int i = 0; i < delay; i++) Step(lab, world, 0);
        Step(lab, world, Right | (shoot ? Shoot : DodgeAlt));
        if (shoot)
            for (int i = 0; i < world.Tuning.Player.CatchStopTicks; i++) Step(lab, world, 0);
        Assert.That(lab.LastAction, Is.EqualTo(result));
    }

    [Test]
    public void WallJumpDrillShowsSuccessAndExpiryAndHasAHigherTarget()
    {
        var lab = new MovementLab();
        var world = lab.Restart(MovementLab.Drill.WallJump);
        Step(lab, world, Up | Dodge);
        Step(lab, world, Left | Jump);
        for (int i = 0; i < CoopWorld.WallJumpCancelWindow; i++) Step(lab, world, Left | Jump);
        Assert.That(lab.LastAction, Is.EqualTo("Window closed"));
        Assert.That(world.Actors[0].WallJumpCancelTicks, Is.Zero);

        world = lab.Restart(MovementLab.Drill.WallJump);
        Step(lab, world, Up | Dodge);
        Step(lab, world, Left | Jump);
        Step(lab, world, Up | Left | Jump | DodgeAlt);
        Assert.That(lab.LastAction, Is.EqualTo("Wall cancel +1t"));
        Assert.That(lab.Recent(0).Edges & DodgeAlt, Is.EqualTo(DodgeAlt));
        for (int i = 0; i < 15 && world.Actors[0].Y >= 159 * CoopWorld.Scale; i++) Step(lab, world, Left | Jump);
        Assert.That(world.Actors[0].Y, Is.LessThan(159 * CoopWorld.Scale));
        Assert.That(world.Actors[0].X, Is.InRange(169 * CoopWorld.Scale, 200 * CoopWorld.Scale));
    }

    private static void Step(MovementLab lab, CoopWorld world, CoopInput input)
    {
        var before = world.Actors[0];
        int shots = world.Stats.Shots;
        lab.BeforeStep(world);
        world.Step(input, 0, seeking: false);
        lab.AfterStep(world, input, before, shots);
    }

    private static List<MovementAction> PlayGhostPass(MovementLabDemo demo, Action<CoopWorld> sample = null)
    {
        var actions = new List<MovementAction>();
        for (int i = 0; i < 150; i++)
        {
            demo.Advance(singleStep: true);
            if (demo.World.Tick == 0)
                return actions;
            actions.Add(demo.World.SoloMovement);
            sample?.Invoke(demo.World);
        }
        throw new InvalidOperationException("The ghost demonstration never looped.");
    }
}
