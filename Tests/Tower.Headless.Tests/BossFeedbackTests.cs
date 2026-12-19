using NUnit.Framework;
using Tower.Session.Netcode;
using Tower.Simulation;

namespace Tower.Headless.Tests;

public sealed partial class BossEncounterTests
{
    [Test]
    public void WarningAndPulseRegenerateAndPlayOnlyAfterConfirmation()
    {
        var world = Room(mode: BossMode.Trial);
        Advance(world, CoopWorld.WaveIntroTicks + 23);
        var before = world.InitialSnapshot();
        var feedback = new CoopFeedback();
        List<WorldSound> sounds = [];
        for (int pass = 0; pass < 2; pass++)
        {
            world.Load(before);
            Assert.That(world.Sounds, Is.EqualTo(WorldSound.None));
            for (int i = 0; i <= 12; i++)
            {
                Advance(world, 1);
                feedback.Record(FeedbackFrame.Capture(world));
            }
            feedback.Present(world.Tick, world.Tick - 13, 0, f => sounds.Add(f.Sounds));
            Assert.That(sounds, Is.Empty);
        }
        for (int i = 0; i < 2; i++) feedback.Present(world.Tick, world.Tick, 0, f => sounds.Add(f.Sounds));
        Assert.That(sounds.Count(s => s.HasFlag(WorldSound.BossLock)), Is.EqualTo(1));
        Assert.That(sounds.Count(s => s.HasFlag(WorldSound.BossPulse)), Is.EqualTo(1));
    }

    [Test]
    public void FrameFollowsStageDuration()
    {
        BossChannel channel = default;
        channel.Begin(BossStep.Warning, 90, 24);
        Assert.That(channel.Frame(102, 12), Is.EqualTo(6));
        channel.Begin(BossStep.Warning, 90, 36);
        Assert.That(channel.Frame(102, 12), Is.EqualTo(4));
        Assert.That(channel.Frame(126, 12), Is.EqualTo(11));
    }
}
