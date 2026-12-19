using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Playback;
using Tower.Simulation;

namespace Tower.Headless.Tests;

public sealed partial class CollectorTests
{
    [Test]
    public void PresentationHistoryIsBoundedAndAgesBySimulationTime()
    {
        var w = Room();
        Fire(w);
        Advance(w);
        var film = new BossPlayback();
        for (int i = 0; i < 160; i++) film.Remember(w.BossCues);
        Assert.That(film.Count, Is.EqualTo(128));
        float Value() => film.Strength(w, Id, BossMoment.Capture, ShowTrack.Flash);
        Assert.That(Value(), Is.EqualTo(1));
        var bytes = w.InitialSnapshot();
        Advance(w, 10);
        Assert.That(Value(), Is.Zero);
        w.Load(bytes);
        Assert.That(Value(), Is.EqualTo(1));
        film.Reset();
        Assert.That(Value(), Is.Zero);
    }

    [Test]
    public void PresentationHoldLeavesTimeAndColliderFreeToAdvance()
    {
        var w = Room();
        Fire(w);
        Advance(w);
        var film = new BossPlayback();
        film.Remember(w.BossCues);
        int impact = w.ActionTick;
        Advance(w);
        Assert.That(film.AnimationTick(w, Id), Is.EqualTo(impact));
        Assert.That(w.ActionTick, Is.GreaterThan(impact));
        Advance(w);
        Assert.That(film.AnimationTick(w, Id), Is.EqualTo(w.ActionTick));
        var slam = film[0] with { Moment = BossMoment.Impact, ActionTick = w.ActionTick };
        film.Remember([slam, slam, slam]);
        Assert.That(film.Shake(w).Y, Is.EqualTo(4));
        film.Direction = BossDirection.Standard with { Motion = 0 };
        Assert.That(film.Shake(w), Is.EqualTo((0, 0)));
    }

    [Test]
    public void PresentationAccentsObserveTrackDelayAndRemainSilentOnSeek()
    {
        var w = Room();
        Fire(w);
        Advance(w);
        var film = new BossPlayback
        {
            Direction = BossDirection.Standard.With(new(BossMoment.Capture, ShowTrack.Sound, 50, 50, 100))
        };
        var cues = w.BossCues.ToArray();
        film.Remember(cues);
        Assert.That(film.TakeSound(w, 0), Is.False);
        Advance(w, 9);
        Assert.That(film.TakeSound(w, 0), Is.True);
        Assert.That(film.TakeSound(w, 0), Is.False);
        film.Reset();
        film.Remember(cues, silent: true);
        Assert.That(film.TakeSound(w, 0), Is.False);
    }

    [Test]
    public void TrackResizesWithTheActionAndStopsOnItsExclusiveEnd()
    {
        var track = new TrackEdit(BossMoment.Impact, ShowTrack.Debris, 25, 50, 100);
        Assert.That(track.Sample(4, 20), Is.Zero);
        Assert.That(track.Sample(10, 40), Is.EqualTo(1));
        Assert.That(track.Sample(10, 20), Is.EqualTo(track.Sample(20, 40)));
        Assert.That(track.Sample(15, 20), Is.Zero);
        Assert.Throws<ArgumentException>(() => BossDirection.Standard.With(track with { Length = 95 }).Validate());
    }
}
