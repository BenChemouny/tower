using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Headless.Tests;

public sealed class WallJumpCancelTests
{
    private static readonly ArenaDefinition arena = new(new[]
    {
        new ArenaPiece(ArenaPieceKind.Player1Spawn, 95, 150, 1, 1),
        new ArenaPiece(ArenaPieceKind.Player2Spawn, 300, 150, 1, 1),
        new ArenaPiece(ArenaPieceKind.SolidBlock, 100, 45, 20, 140)
    }, wavesEnabled: false);

    [TestCase(-1, 1, true)]
    [TestCase(1, CoopWorld.WallJumpCancelWindow, true)]
    [TestCase(-1, CoopWorld.WallJumpCancelWindow + 1, false)]
    public void FollowupWindowBoostsOnceAndSurvivesRestore(int away, int delay, bool succeeds)
    {
        var world = AtWall(away);
        CoopInput toward = away > 0 ? Left : Right;
        CoopInput launch = away > 0 ? Right : Left;
        world.Step(Up | Dodge, 0);
        world.Step(launch | Jump, 0);
        Assert.That(world.Actors[0].WallJumpCancelTicks, Is.EqualTo(CoopWorld.WallJumpCancelWindow));
        Assert.That(CoopWorld.IsCatchProtected(world.Actors[0]), Is.False);
        for (int tick = 1; tick < delay; tick++) world.Step(launch | Jump, 0);

        var restored = AtWall(away);
        restored.Load(world.InitialSnapshot());
        var unboosted = AtWall(away);
        unboosted.Load(world.InitialSnapshot());
        unboosted.Step(toward | Jump, 0);
        var input = toward | Jump | DodgeAlt;
        world.Step(input, 0);
        restored.Step(input, 0);
        Assert.That(restored.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
        Assert.That(restored.SoloMovement, Is.EqualTo(world.SoloMovement));
        Assert.That(world.Actors[0].WallJumpCancelTicks, Is.Zero);
        Assert.That(world.Actors[0].Dash, Is.Zero);
        Assert.That(world.Actors[0].Cooldown, Is.EqualTo(unboosted.Actors[0].Cooldown));
        if (!succeeds)
        {
            Assert.That(world.SoloMovement, Is.EqualTo(MovementAction.None));
            Assert.That(world.Actors[0].Vx, Is.EqualTo(unboosted.Actors[0].Vx));
            return;
        }

        Assert.That(world.SoloMovement, Is.EqualTo(MovementAction.WallJumpCancel));
        Assert.That(world.Actors[0].Vx * away, Is.GreaterThan(unboosted.Actors[0].Vx * away));
        Assert.That(world.Actors[0].Vy, Is.LessThan(unboosted.Actors[0].Vy));
        Assert.That(world.Actors[0].DodgeBuffer, Is.Zero);
        world.Step(launch | Jump | Dodge, 0);
        Assert.That(world.SoloMovement, Is.EqualTo(MovementAction.None));
    }

    [TestCase(false, true)]
    [TestCase(true, false)]
    public void CancelRequiresAnActiveDodgeAndMatchingReplayTuning(bool dodge, bool enabled)
    {
        var world = AtWall(-1, enabled);
        if (dodge) world.Step(Up | Dodge, 0);
        world.Step(Left | Jump, 0);
        Assert.That(world.Actors[0].WallJumpCancelTicks, Is.Zero);
        world.Step(Left | Jump | DodgeAlt, 0);
        Assert.That(world.SoloMovement, Is.Not.EqualTo(MovementAction.WallJumpCancel));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void OriginalDodgeButtonNeedsANewPress(bool heldThroughJump)
    {
        var world = AtWall(-1);
        world.Step(Up | Right | Dodge, 0);
        world.Step(Left | Jump | (heldThroughJump ? Dodge : 0), 0);
        world.Step(Left | Jump | Dodge, 0);
        Assert.That(world.SoloMovement, Is.EqualTo(heldThroughJump ? MovementAction.None : MovementAction.WallJumpCancel));
    }

    [TestCase(true, MovementAction.WallJumpCancel)]
    [TestCase(false, MovementAction.WallJump)]
    public void JumpAndFollowupOnTheSameTickResolveTheWallJumpFirst(bool current, MovementAction expected)
    {
        var world = AtWall(-1, chord: current);
        world.Step(Up | Dodge, 0);
        world.Step(Left | Jump | DodgeRightTrigger, 0);
        Assert.That(world.SoloMovement, Is.EqualTo(expected));
        Assert.That(world.Actors[0].WallJumpCancelTicks, Is.Zero);
        Assert.That(world.Actors[0].Dash, Is.Zero);
    }

    private static CoopWorld AtWall(int away, bool enabled = true, bool chord = true)
    {
        var tuning = GameplayConfiguration.Current with { WallJumpTapBoost = enabled, DodgeJumpPriority = chord };
        var world = new CoopWorld(tuning, solo: true, arena: arena);
        int halfWidth = world.ActorWidth * CoopWorld.Scale / 2;
        world.FixtureActors[0].X = away > 0 ? 120 * CoopWorld.Scale + halfWidth : 100 * CoopWorld.Scale - halfWidth;
        return world;
    }
}
