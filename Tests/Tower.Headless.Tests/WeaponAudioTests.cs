using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Headless.Tests;

public sealed class WeaponAudioTests
{
    private const WorldSound Releases = WorldSound.Bow | WorldSound.SpearRelease | WorldSound.ChakramRelease;

    [TestCase(Shoot)]
    [TestCase(ShootAlt)]
    public void ThrowsSoundOnlyWhenAProjectileLeavesTheHand(CoopInput button)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, peltastMask: 1, chakramMask: 2);
        world.Step(button | Up, button | Up);
        Assert.That(world.Sounds & Releases, Is.EqualTo(WorldSound.None));
        world.Step(0, 0);
        Assert.That(world.Sounds & Releases, Is.EqualTo(WorldSound.SpearRelease | WorldSound.ChakramRelease));
        world.Step(button | Up, button | Up);
        world.Step(0, 0);
        Assert.That(world.Sounds & Releases, Is.EqualTo(WorldSound.None));
    }

    [Test]
    public void MixedReleasesSurviveRollbackOncePerShotOnBothLocalControllers()
    {
        var arena = new ArenaDefinition([
            new(ArenaPieceKind.Player1Spawn, 40, 180, 1, 1),
            new(ArenaPieceKind.Player2Spawn, 140, 180, 1, 1),
            new(ArenaPieceKind.Player3Spawn, 240, 180, 1, 1),
            new(ArenaPieceKind.Player4Spawn, 340, 180, 1, 1)
        ], wavesEnabled: false);
        var world = new CoopWorld(GameplayConfiguration.Current, arena: arena, playerCount: 4,
            peltastMask: 0b0010, chakramMask: 0b0100);
        world.Step([Shoot, Shoot, Shoot, Shoot | ShootAlt]);
        var saved = world.InitialSnapshot();
        var feedback = new CoopFeedback();
        List<(int, WorldSound)> heard = [];
        void Play(FeedbackFrame frame)
        {
            if ((frame.Sounds & Releases) != 0)
                heard.Add((frame.Impacts.Single().Target, frame.Sounds));
        }

        for (int pass = 0; pass < 2; pass++)
        {
            world.Load(saved);
            world.Step([0, 0, 0, 0]);
            feedback.Record(FeedbackFrame.Capture(world));
            feedback.Present(world.Tick, world.Tick - 1, 2, Play, 0b1100);
            Assert.That(heard, Is.EqualTo(new[] { (2, WorldSound.ChakramRelease), (3, WorldSound.Bow), (3, WorldSound.Bow) }));
        }
        feedback.Present(world.Tick, world.Tick, 2, Play, 0b1100);
        feedback.Present(world.Tick, world.Tick, 2, Play, 0b1100);
        Assert.That(heard.Skip(3), Is.EqualTo(new[] { (0, WorldSound.Bow), (1, WorldSound.SpearRelease) }));
    }
}
