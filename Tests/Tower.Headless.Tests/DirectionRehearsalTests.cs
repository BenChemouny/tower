using NUnit.Framework;
using Tower.Session;
using Tower.Session.Playback;
using Tower.Session.Configuration;
using Tower.Session.Practice;
using Tower.Session.Tools;
using Tower.Simulation;

namespace Tower.Headless.Tests;

public sealed class DirectionRehearsalTests
{
    [Test]
    public void PresentationScrubIsOneRevisionAndSurvivesSaveWithoutChangingTheReplayHash()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var level = LevelEditor.NewBossLevel("world8", "world8-1", BossMode.Bell);
            var editor = new LevelEditor(level);
            var t = BossDirection.Standard.At(BossMoment.Phase, ShowTrack.Light);
            editor.BeginGesture();
            for (int i = 1; i <= 20; i++)
                editor.SetPresentation(BossDirection.Standard.With(t with { Gain = 100 + i, Hue = 3, Curve = ShowCurve.Pulse }));
            editor.EndGesture();
            Assert.That(editor.Dirty, Is.True);
            editor.Undo();
            Assert.That(editor.Dirty, Is.False);
            editor.Redo();
            editor.Save(root.FullName);
            var copy = LevelFiles.List(root.FullName).Single();
            Assert.That(copy.Presentation.At(t.Event, t.Track), Is.EqualTo(t with { Gain = 120, Hue = 3, Curve = ShowCurve.Pulse }));
            Assert.That(LevelFiles.Fingerprint(copy.Arena), Is.EqualTo(LevelFiles.Fingerprint(level.Arena)));
            Assert.That(editor.Dirty, Is.False);
            editor.BeginGesture();
            editor.SetPresentation(null);
            editor.EndGesture(cancel: true);
            Assert.That(editor.Dirty, Is.False);
            Assert.Throws<ArgumentException>(() => editor.SetPresentation(new BossDirection { Edits = [t, t] }));
        }
        finally { root.Delete(true); }
    }

    [Test]
    public void PresentationSoloSeekRebuildsFinaleWithoutReplayingAudio()
    {
        using var session = new SessionController(null, null);
        var file = Path.Combine(TestContext.CurrentContext.TestDirectory, "Baseline", "collector-v66.replay");
        Assert.That(session.OpenReplay(file), Is.Null);
        var history = new BossPlayback();
        session.RestoreBossCue += c => history.Remember([c], silent: true);
        session.PresentationReset += history.Reset;
        session.Feedback += _ => Assert.Fail("Scrubbing cannot play feedback.");
        session.SeekReplay(session.ReplayLength);
        Assert.That(session.ReplayError, Is.Null);
        Assert.That(Enumerable.Range(0, history.Count).Any(i => history[i].Moment == BossMoment.Defeat), Is.True);
        for (int i = 0; i < history.Count; i++) Assert.That(history.TakeSound(session.World, i), Is.False);
        session.SeekReplay(1);
        Assert.That(history.Count, Is.Zero);
        session.SeekReplay(session.ReplayLength);
        Assert.That(session.World.Phase, Is.EqualTo(CoopWorld.RunPhase.Victory));
    }

    [Test]
    public void PresentationSerpentStudyIsIsolatedAndSeekable()
    {
        var level = LevelEditor.NewBossLevel("world8", "world8-1", BossMode.Bell);
        var study = new BossPractice(level, new BossDraft(level.Arena.BossSettings), 0, serpent: true);
        Assert.That(study.World.Parts.Length, Is.EqualTo(8));
        Assert.That(study.Room.Arena, Is.Not.SameAs(level.Arena));
        for (int i = 0; i < 180; i++) study.Update(0, true);
        var state = study.World.InitialSnapshot();
        study.Seek(19);
        study.Seek(180);
        Assert.That(study.World.InitialSnapshot(), Is.EqualTo(state));
    }

    [TestCase(BossMode.Bell, BossMoment.Lock)]
    [TestCase(BossMode.Bell, BossMoment.Fire)]
    [TestCase(BossMode.Bell, BossMoment.Hit)]
    [TestCase(BossMode.Bell, BossMoment.Impact)]
    [TestCase(BossMode.Colossus, BossMoment.Plate)]
    [TestCase(BossMode.Colossus, BossMoment.Windup)]
    [TestCase(BossMode.Colossus, BossMoment.Shatter)]
    [TestCase(BossMode.Colossus, BossMoment.Impact)]
    [TestCase(BossMode.Collector, BossMoment.Capture)]
    [TestCase(BossMode.Collector, BossMoment.Lock)]
    [TestCase(BossMode.Collector, BossMoment.Release)]
    [TestCase(BossMode.Collector, BossMoment.Break)]
    [TestCase(BossMode.Collector, BossMoment.Expose)]
    [TestCase(BossMode.Collector, BossMoment.Hit)]
    public void PresentationTracksCanSeekAheadWithoutPlayingFirst(BossMode mode, BossMoment moment)
    {
        var level = LevelEditor.NewBossLevel("world8", "world8-1", mode);
        var draft = new BossDraft(level.Arena.BossSettings) { Phase = 2 };
        var preview = new BossPractice(level, draft, 0, rehearsal: moment);
        var events = new List<BossCue>();
        preview.SeekRehearsal(7, events.Add);
        Assert.That(preview.Position, Is.EqualTo(7));
        Assert.That(events.Any(c => c.Moment == moment), Is.True);
        var direct = new BossPractice(level, draft, 0, rehearsal: moment);
        for (int i = 0; i < 7; i++) direct.Update(0, true);
        Assert.That(preview.World.InitialSnapshot(), Is.EqualTo(direct.World.InitialSnapshot()));
        if (moment is BossMoment.Release or BossMoment.Fire)
            Assert.That(preview.World.Stats.EnemyShots, Is.Positive);
    }

    [TestCase(BossMode.Bell)]
    [TestCase(BossMode.Colossus)]
    [TestCase(BossMode.Collector)]
    public void PresentationRehearsalReplaysTheSamePhaseAndDefeat(BossMode mode)
    {
        var level = LevelEditor.NewBossLevel("world8", "world8-1", mode);
        var draft = new BossDraft(level.Arena.BossSettings) { Phase = 2 };
        foreach (var cue in new[] { BossMoment.Entrance, BossMoment.Phase, BossMoment.Defeat })
        {
            var practice = new BossPractice(level, draft, 0, rehearsal: cue);
            var w = practice.World;
            practice.Update(0, true);
            if (cue == BossMoment.Entrance)
                Assert.That(w.WaveIntroRemaining, Is.EqualTo(CoopWorld.WaveIntroTicks - 1));
            else
                Assert.That(w.BossCues.ToArray().Any(c => c.Moment == cue), Is.True, cue.ToString());
            var frame = w.InitialSnapshot();
            for (int i = 0; i < 45; i++) practice.Update(0, true);
            var restored = new List<BossCue>();
            practice.Seek(1, restored.Add);
            if (cue != BossMoment.Entrance) Assert.That(restored.Any(c => c.Moment == cue), Is.True);
            Assert.That(w.InitialSnapshot(), Is.EqualTo(frame));
        }
    }
}
