using NUnit.Framework;
using Tower.Session;
using Tower.Session.Configuration;
using Tower.Session.Practice;
using Tower.Session.Tools;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed class BossPracticeTests
{
    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void EditorRestartForecastAndSeekStayLocal(int sample)
    {
        var editor = new LevelEditor(BossLevelEditorTests.Prototype());
        var original = editor.Draft();
        var saved = editor.BossSettings;
        editor.SetBossSettings(saved with { Hand = saved.Hand with { Slam = 20 } });
        var draft = new BossDraft(editor.BossSettings) { Sample = (BossPreviewMode)sample, Players = 4 };
        var drill = new BossPractice(editor.Draft(), draft, 0) { Paused = false };
        Assert.That(drill.World.Tuning.Boss.Hand.Slam, Is.EqualTo(20));
        Assert.That(original.Arena.BossSettings, Is.EqualTo(saved));
        editor.Undo();
        Assert.That(editor.Dirty, Is.False);
        editor.Redo();
        Assert.That(editor.Draft().Arena.BossSettings, Is.EqualTo(draft.Settings));
        for (int i = 0; i < 145; i++) drill.Update(i % 12 == 0 ? CoopInput.Dodge : CoopInput.Left);
        drill.Tools.AdjustForecast(8);
        var prediction = drill.Forecast().InitialSnapshot();
        for (int i = 0; i < 8; i++) drill.Update(CoopInput.Dodge);
        Assert.That(drill.World.InitialSnapshot(), Is.EqualTo(prediction));
        drill.Seek(57);
        Assert.That(drill.Position, Is.EqualTo(57));
        drill.Seek(153);
        Assert.That(drill.World.InitialSnapshot(), Is.EqualTo(prediction));
        drill.Seek(103);
        drill.Update(CoopInput.Left, step: true);
        Assert.That(drill.Latest, Is.EqualTo(104));
        Assert.That(editor.File.Arena.BossSettings, Is.EqualTo(saved));
    }

    [Test]
    public void LoopAndSlowPlaybackRestartFromSameState()
    {
        var level = LevelEditor.NewBossLevel("world1", "world1-1");
        var draft = new BossDraft(level.Arena.BossSettings) { Sample = BossPreviewMode.Bell };
        var drill = new BossPractice(level, draft, 0) { Loop = true, Paused = false, SpeedDivisor = 4 };
        drill.Update(CoopInput.Jump);
        Assert.That(drill.Position, Is.Zero);
        for (int i = 0; i < 3; i++) drill.Update(0);
        Assert.That(drill.Position, Is.EqualTo(1));
        var reference = drill.World.InitialSnapshot();
        for (int i = 0; i < (drill.LoopTicks - 1) * 4; i++) drill.Update(0);
        for (int i = 0; i < 4; i++) drill.Update(CoopInput.Jump);
        Assert.That(drill.Position, Is.EqualTo(1));
        Assert.That(drill.World.InitialSnapshot(), Is.EqualTo(reference));
    }

    [Test]
    public void PreviewUsesTheMovedBossAndSkipsEarlierWavesWithoutMutatingTheLevel()
    {
        var editor = new LevelEditor(LevelEditor.NewBossLevel("world2", "world2-1"));
        editor.Select(new ArenaPoint(210, 96));
        editor.MoveSelected(new ArenaPoint(-40, 0));
        editor.AdjustWave(1);
        editor.BrowseWave(-1);
        editor.Place(ArenaPieceKind.Archer, new ArenaPoint(20, 200), default, 0);
        var room = editor.Draft();
        Assert.That(editor.BossWaves(), Is.EqualTo(new[] { 1 }));
        var drill = new BossPractice(room, new BossDraft(editor.BossSettings) { Phase = 2, Shield = true }, 1);
        Assert.That(drill.World.Boss(drill.Slot).Phase, Is.EqualTo(2));
        Assert.That(drill.World.Actors[drill.Slot].PatrolX, Is.EqualTo(170 * Scale));
        Assert.That(drill.World.Stats.Wave, Is.EqualTo(2));
        var normal = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: room.Arena);
        Assert.That(normal.Stats.Wave, Is.EqualTo(1));
        Assert.That(normal.Tuning.BossInvincible, Is.False);
        Assert.That(normal.Tuning.StartBossPhase, Is.EqualTo(1));
    }

    [Test]
    public void SpatialEditingAndUndoKeepLinks()
    {
        var arena = BossLevelEditorTests.Prototype().Arena;
        var model = new LevelEditor(new LevelFile("training", "test", arena));
        model.Select(new ArenaPoint(210, 96));
        model.CycleBoss();
        Assert.That(model.Selected?.Boss, Is.EqualTo(BossMode.Hand));
        model.SetBossLink(9);
        Assert.Throws<ArgumentException>(() => model.Validate());
        model.Undo();
        Assert.That(model.Validate().HandSlot(1), Is.EqualTo(1));
        model.Undo();
        Assert.That(model.Dirty, Is.False);
    }
}
