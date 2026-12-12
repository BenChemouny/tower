using NUnit.Framework;
using Tower.Session.Netcode;
using Tower.Session.Playback;
using Tower.Simulation;

namespace Tower.Headless.Tests;

public sealed class BlockFeedbackTests
{
    private static WorldImpact Block(int actor) => new(ImpactKind.PerfectBlock, 10, 20, 1, 0, actor);

    [Test]
    public void VolleyPlaysOncePerLocalDefenderAndWaitsForRemoteConfirmation()
    {
        var feedback = new CoopFeedback();
        List<FeedbackFrame> shown = [];
        var frame = new FeedbackFrame(1, WorldSound.PerfectBlock | WorldSound.Hit,
            [Block(2), Block(3), Block(3), Block(0), new(ImpactKind.Defeat, 1, 2, 0, 1, 1)]);
        for (int i = 0; i < 3; i++)
        {
            feedback.Record(frame);
            feedback.Present(1, 0, 2, shown.Add, 0b1100);
        }
        Assert.That(shown.Select(f => f.Impacts.Single().Target), Is.EqualTo(new[] { 2, 3 }));
        Assert.That(shown.All(f => f.Sounds == WorldSound.PerfectBlock), Is.True);
        feedback.Present(1, 1, 2, shown.Add, 0b1100);
        feedback.Present(1, 1, 2, shown.Add, 0b1100);
        Assert.That(shown.Select(f => f.Impacts.Single().Target), Is.EqualTo(new[] { 2, 3, 0, 1 }));
        Assert.That(shown.Last().Sounds, Is.EqualTo(WorldSound.Hit));
    }

    [Test]
    public void RewrittenBlockDoesNotSuppressOtherDefenderOrLaterTick()
    {
        var feedback = new CoopFeedback();
        List<FeedbackFrame> shown = [];
        for (int tick = 1; tick <= 35; tick++)
        {
            feedback.Record(new(tick, WorldSound.PerfectBlock, [Block(0)]));
            feedback.Present(tick, tick - 1, 0, shown.Add);
            feedback.Record(new(tick, WorldSound.PerfectBlock, [Block(1)]));
            feedback.Present(tick, tick, 0, shown.Add);
        }
        Assert.That(shown.Count, Is.EqualTo(70));
    }

    private static PerfectBlockDrill Attempt(int delay, int press)
    {
        var tools = new PlaygroundTools();
        tools.AdjustDelay(delay);
        var drill = new PerfectBlockDrill();
        for (int tick = 1; tick <= 145 && !drill.Resolved; tick++)
            drill.Step(tools, tick >= press ? CoopInput.ShootAlt : 0);
        Assert.That(drill.Resolved, Is.True);
        return drill;
    }

    [Test]
    public void DrillForecastFollowsTheReleaseAndRepeatedAttemptsRequireFreshGuards()
    {
        var tools = new PlaygroundTools();
        tools.AdjustForecast(10);
        tools.AdjustDelay(4);
        var drill = new PerfectBlockDrill();
        for (int i = 0; i < 26; i++) drill.Step(tools, 0);
        var forecast = tools.Predict(drill.World, CoopInput.Shoot, true, drill).InitialSnapshot();
        for (int i = 0; i < 10; i++) drill.Step(tools, CoopInput.Shoot);
        Assert.That(drill.World.InitialSnapshot(), Is.EqualTo(forecast));
        for (int i = 36; i < PerfectBlockDrill.AttemptTicks * 2; i++) drill.Step(tools, CoopInput.Shoot);
        Assert.That((drill.Normal, drill.Missed), Is.EqualTo((1, 1)));
    }

    [TestCase(0)]
    [TestCase(2)]
    [TestCase(6)]
    [TestCase(12)]
    public void DelayShiftsAllSixGuardFrames(int delay)
    {
        var early = Attempt(delay, 1);
        Assert.That(early.Normal, Is.EqualTo(1));
        int contact = early.World.Tick;
        for (int age = 1; age <= 7; age++)
        {
            var drill = Attempt(delay, contact - delay - age + 1);
            Assert.That(drill.Perfect, Is.EqualTo(age <= 6 ? 1 : 0), drill.Result);
        }
        Assert.That(Attempt(delay, 200).Missed, Is.EqualTo(1));
    }
}
