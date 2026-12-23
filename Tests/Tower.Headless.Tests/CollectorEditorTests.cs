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
    public void PlaytestUsesChosenPartyAndIgnoresThePreviewFixture()
    {
        var file = LevelFiles.List().Single(l => l.Name == "world1-6" && !l.PvP);
        var draft = new BossDraft(file.Arena.BossSettings)
        {
            Players = 3, Weapon = PracticeWeapon.Chakram, Partner2 = PracticeWeapon.Peltast,
            Partner3 = PracticeWeapon.Bow, Phase = 3, Beat = 4, Storage = StoragePreview.Mixed
        };
        var changed = draft.WithReturn(2, 0, CollectorShot.Delayed);
        Assert.That(changed.WithReturn(2, 0, draft.Returns(2).First), Is.EqualTo(draft));
        var play = new BossPractice(file, draft, 0, fullTest: true);
        var w = play.World;
        Assert.That(w.PeltastMask, Is.EqualTo(2));
        Assert.That(w.UsesChakram(0), Is.True);
        Assert.That(w.UsesChakram(2), Is.False);
        for (int i = 0; i < CoopWorld.WaveIntroTicks; i++) w.Step([0, 0, 0]);
        Assert.That(w.Boss(CoopWorld.BellEye).Phase, Is.EqualTo(1));
        Assert.That(w.Boss(CoopWorld.BellEye).AttackNumber, Is.Zero);
        Assert.That(w.Sockets.ToArray().Any(s => s.Occupied), Is.False);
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
        var changed = draft.WithRack(draft.Rack with { SpearSpeed = 411 })
            .WithReturn(3, 3, CollectorShot.Moving);
        changed = changed.WithExchange(changed.Exchange with { RecoilTicks = 49, AssistSurvivors = true });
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
            if (scenario == StoragePreview.Recoil)
                Assert.That(world.Boss(preview.Slot).Emitter.Duration, Is.EqualTo(49));
            if (scenario == StoragePreview.Overload)
                Assert.That(world.Boss(preview.Slot).Overloaded, Is.True);
            if (scenario == StoragePreview.Survivor)
                Assert.That(world.CollectorThreshold(preview.Slot), Is.EqualTo(2));
            if (scenario is StoragePreview.Bank or StoragePreview.Wrapped)
                Assert.That(world.Boss(preview.Slot).ReturnStyle.ToString(), Is.EqualTo(scenario.ToString()));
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
