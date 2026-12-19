using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Practice;
using Tower.Session.Tools;
using Tower.Simulation;

namespace Tower.Headless.Tests;

public class CollectorEditorTests
{
    [Test]
    public void FullScenarioCanStockSixSocketsEvenWithASmallOverloadThreshold()
    {
        var file = LevelEditor.NewBossLevel("world1", "world1-6", BossMode.Collector);
        var editor = new LevelEditor(file);
        var draft = new BossDraft(editor.BossSettings) { Storage = StoragePreview.Full };
        draft = draft.WithRack(draft.Rack with { Overload = 1, Capacity = 6 });
        editor.SetBossSettings(draft.Settings);
        var w = new BossPractice(editor.Draft(), draft, 0).World;
        Assert.That(w.Sockets.ToArray().Count(s => s.Occupied), Is.EqualTo(6));
        Assert.That(w.Boss(CoopWorld.BellEye).Counter, Is.Zero);
    }

    [Test]
    public void CollectorHistoryPreviewAndDiskUseSameSettings()
    {
        var file = LevelEditor.NewBossLevel("world1", "world1-6", BossMode.Collector);
        var editor = new LevelEditor(file);
        var draft = new BossDraft(editor.BossSettings);
        foreach (var (_, rows) in BossParameter.CollectorPages)
            foreach (var field in rows)
                foreach (int sign in new[] { -1, 1 })
                {
                    var edit = field.Adjust(draft, field.Labels == null ? sign * 2000 : sign);
                    BossConfiguration.Validate(edit.Settings);
                    Assert.That(field.Write(edit, field.Read(draft)), Is.EqualTo(draft), field.Name);
                }
        var changed = draft.WithRack(draft.Rack with { SpearSpeed = 411 });
        editor.SetBossSettings(changed.Settings);
        editor.Undo();
        Assert.That(editor.BossSettings, Is.EqualTo(draft.Settings));
        editor.Redo();
        var level = editor.Draft();
        Assert.That(LevelFiles.Fingerprint(file.Arena), Is.Not.EqualTo(LevelFiles.Fingerprint(level.Arena)));
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            LevelFiles.Save(level, directory.FullName);
            Assert.That(LevelFiles.List(directory.FullName).Single().Arena.BossSettings, Is.EqualTo(changed.Settings));
        }
        finally { directory.Delete(true); }
        foreach (var scenario in Enum.GetValues<StoragePreview>())
        {
            var sample = changed with { Storage = scenario };
            var preview = new BossPractice(level, sample, 0);
            var world = preview.World;
            if (scenario == StoragePreview.Mixed)
                Assert.That(world.Sockets.ToArray().Count(s => s.Occupied), Is.EqualTo(3));
            if (scenario == StoragePreview.Chakram)
                Assert.That(world.Chakrams[0].Mode, Is.EqualTo(CoopWorld.ChakramMode.Stored));
            if (scenario == StoragePreview.Spear)
                Assert.That(world.Arrows[0].Kind, Is.EqualTo(CoopWorld.ProjectileKind.Spear));
            for (int i = 0; i < 95; i++) preview.Update(0, true);
            var after = world.InitialSnapshot();
            preview.Seek(0);
            preview.Seek(95);
            Assert.That(world.InitialSnapshot(), Is.EqualTo(after));
            var play = new BossPractice(level, sample, 0, true);
            Assert.That(play.World.Sockets.ToArray().Any(s => s.Occupied), Is.False);
        }
    }
}
