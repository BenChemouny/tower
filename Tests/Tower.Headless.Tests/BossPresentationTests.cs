using NUnit.Framework;
using Tower.Session.Netcode;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class CollectorTests
{
    [Test]
    public void CaptureIsRewrittenAndDeliveredOnceOnConfirmation()
    {
        var world = Room();
        Fire(world);
        var before = world.InitialSnapshot();
        Advance(world);
        var frame = FeedbackFrame.Capture(world);
        var cue = frame.BossCues.Single(e => e.Moment == BossMoment.Capture);
        Assert.That((cue.Source, cue.Weapon, cue.Part), Is.EqualTo((0, ProjectileKind.Arrow, 0)));
        world.Load(before);
        Assert.That(world.BossCues.Length, Is.Zero);
        Advance(world);
        Assert.That(world.BossCues.ToArray(), Is.EqualTo(frame.BossCues));
        var pending = new CoopFeedback();
        var log = new List<BossCue>();
        void Play(FeedbackFrame f) => log.AddRange(f.BossCues ?? []);
        pending.Record(frame);
        pending.Present(frame.Tick, frame.Tick - 1, 0, Play);
        Assert.That(log, Is.Empty);
        pending.Record(FeedbackFrame.Capture(world));
        pending.Present(frame.Tick, frame.Tick, 0, Play);
        pending.Present(frame.Tick, frame.Tick, 0, Play);
        Assert.That(log, Is.EqualTo(frame.BossCues));
    }

    [Test]
    public void LastPoseSurvivesLanternRetirement()
    {
        var w = Room(phase: 3);
        w.FixtureActors[Id].Health = 1;
        w.FixtureCollectorPreview(Id, StoragePreview.Exposed);
        Fire(w);
        Advance(w);
        Assert.That(w.Parts.Length, Is.Zero);
        var cues = w.BossCues.ToArray();
        Assert.That(cues.Single(c => c.Moment == BossMoment.Fragment).Role, Is.EqualTo(PartRole.Container));
        Assert.That(cues.Single(c => c.Moment == BossMoment.Defeat).Source, Is.Zero);
    }
}
