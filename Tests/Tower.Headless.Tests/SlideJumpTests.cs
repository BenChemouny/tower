using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Headless.Tests;

public sealed class SlideJumpTests
{
    private static readonly ArenaDefinition arena = new(new[]
    {
        new ArenaPiece(ArenaPieceKind.Player1Spawn, 70, 180, 1, 1),
        new ArenaPiece(ArenaPieceKind.Player2Spawn, 250, 180, 1, 1),
        new ArenaPiece(ArenaPieceKind.SolidBlock, 0, 180, CoopWorld.Width, 10)
    }, wavesEnabled: false);

    [TestCase(180, 2, 2, true, TestName = "GroundedSlideChordHopsLow")]
    [TestCase(180, 2, 3, true, TestName = "GroundedJumpThenTapHopsLow")]
    [TestCase(180, 3, 2, false, TestName = "GroundedTapThenJumpLaunchesTallWhileHoldingDown")]
    [TestCase(172, 2, 3, true, TestName = "BufferedJumpThenTapOnTouchdownHopsLow")]
    [TestCase(172, 3, 2, false, TestName = "TapBeforeTouchdownThenBufferedJumpLaunchesTall")]
    [TestCase(175, 2, 2, true, TestName = "ChordOnTouchdownHopsLow")]
    [TestCase(175, 2, 3, true, TestName = "JumpOnTouchdownThenTapHopsLow")]
    [TestCase(175, 3, 2, false, TestName = "TapOnTouchdownThenJumpLaunchesTall")]
    [TestCase(175, 3, 3, true, TestName = "ChordAfterTouchdownHopsLow")]
    [TestCase(175, 3, 4, true, TestName = "JumpThenTapAfterTouchdownHopsLow")]
    [TestCase(175, 4, 3, false, TestName = "TapAfterTouchdownThenJumpLaunchesTallWhileHoldingDown")]
    public void SlideJumpOrders(int startY, int jumpTick, int tapTick, bool low)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena);
        world.FixtureActors[0].Y = startY * CoopWorld.Scale;
        var restored = new CoopWorld(world.Tuning, solo: true, arena: arena);
        MovementAction action = MovementAction.None;
        for (int tick = 1; tick <= Math.Max(jumpTick, tapTick) + 2; tick++)
        {
            var input = Right | Down;
            if (tick == 1) input |= Dodge;
            if (tick == tapTick) input |= DodgeAlt;
            if (tick >= jumpTick) input |= Jump;
            restored.Load(world.InitialSnapshot());
            world.Step(input, 0);
            restored.Step(input, 0);
            Assert.That(restored.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()), $"Tick {tick} after restore");
            Assert.That(restored.SoloMovement, Is.EqualTo(world.SoloMovement));
            if (world.SoloMovement is MovementAction.SlideHop or MovementAction.Jump or MovementAction.LandingJump)
                action = world.SoloMovement;
        }

        if (low)
            Assert.That(action, Is.EqualTo(MovementAction.SlideHop));
        else
        {
            Assert.That(action, Is.AnyOf(MovementAction.Jump, MovementAction.LandingJump));
            Assert.That(world.Actors[0].JumpSpeed, Is.EqualTo(world.Tuning.Player.JumpSpeed));
        }
    }

    [TestCase(false, true, TestName = "RegularDodgeChordStillTapCancels")]
    [TestCase(true, false, TestName = "OlderReplayTuningPreservesSlideChordBehavior")]
    public void ChordUsesTapCancelOutsideNewSlideRule(bool slide, bool priority)
    {
        var tuning = GameplayConfiguration.Current with { SlideJumpPriority = priority };
        var world = new CoopWorld(tuning, solo: true, arena: arena);
        world.Step(Right | Dodge | (slide ? Down : 0), 0);
        world.Step(Right | DodgeAlt | Jump, 0);
        Assert.That(world.SoloMovement, Is.EqualTo(MovementAction.Jump));
        Assert.That(world.Actors[0].JumpSpeed, Is.EqualTo(tuning.Player.JumpSpeed));
    }

    [TestCase(false, MovementAction.SlideHop)]
    [TestCase(true, MovementAction.Jump)]
    public void SlideJumpsWorkOnOneWaysWhileDownStaysHeld(bool tapFirst, MovementAction expected)
    {
        var oneWay = new ArenaDefinition(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1Spawn, 70, 180, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2Spawn, 250, 180, 1, 1),
            new ArenaPiece(ArenaPieceKind.OneWayPlatform, 0, 180, CoopWorld.Width, 10)
        }, wavesEnabled: false);
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: oneWay);
        world.Step(Right | Down | Dodge, 0);
        if (tapFirst) world.Step(Right | Down | DodgeAlt, 0);
        world.Step(Right | Down | Jump | (tapFirst ? 0 : DodgeAlt), 0);
        Assert.That(world.SoloMovement, Is.EqualTo(expected));
        Assert.That(world.Actors[0].Vy, Is.Negative);

        var ordinary = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: oneWay);
        ordinary.Step(Down | Jump, 0);
        Assert.That(ordinary.Actors[0].Y, Is.GreaterThan(180 * CoopWorld.Scale));
    }
}
