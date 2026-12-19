using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Practice;
using Tower.Session.Tools;
using Tower.Simulation;

namespace Tower.Headless.Tests;

public sealed partial class ColossusTests
{
    [Test]
    public void HandPathGestureAndSequencePersistIntoUnsavedPlaytestAndDisk()
    {
        var editor = new LevelEditor(LevelEditor.NewBossLevel("world1", "world1-5", BossMode.Colossus));
        var original = editor.BossSettings;
        editor.BeginGesture();
        for (int n = 1; n <= 5; n++)
            editor.SetBossSettings(original with { Colossus = original.Colossus with { LeftX = 48 + n, Second = HandAttack.Clap } });
        editor.EndGesture();
        var changed = editor.Draft();
        Assert.That(LevelFiles.Fingerprint(changed.Arena), Is.Not.EqualTo(LevelFiles.Fingerprint(editor.File.Arena)));
        editor.Undo();
        Assert.That(editor.BossSettings, Is.EqualTo(original));
        editor.Redo();
        var preview = new BossPractice(editor.Draft(), new BossDraft(editor.BossSettings) { Beat = 2 }, 0);
        Assert.That(preview.World.PartRect(1).X, Is.EqualTo(53));
        Assert.That(preview.World.Parts[1].Attack, Is.EqualTo(HandAttack.Clap));
        for (int i = 0; i < 100; i++) preview.Update(0, true);
        var save = preview.World.InitialSnapshot();
        preview.Seek(16);
        preview.Seek(100);
        Assert.That(preview.World.InitialSnapshot(), Is.EqualTo(save));
        var root = Directory.CreateTempSubdirectory();
        try
        {
            LevelFiles.Save(changed, root.FullName);
            Assert.That(LevelFiles.List(root.FullName).Single().Arena.BossSettings, Is.EqualTo(editor.BossSettings));
        }
        finally { root.Delete(true); }
        editor.SetBossLevel(false);
        Assert.That(editor.Draft().Arena.IsBossLevel, Is.False);
        editor.Undo();
        Assert.That(editor.HasColossus, Is.True);
    }

    [Test]
    public void EveryGuardianFieldIsBoundedAndReversible()
    {
        var basic = new BossDraft(ColossusSettings.Defaults());
        foreach (var (_, rows) in BossParameter.ColossusPages)
            foreach (var field in rows)
                foreach (int sign in new[] { -1, 1 })
                {
                    var edited = field.Adjust(basic, field.Labels == null ? sign * 2000 : sign);
                    BossConfiguration.Validate(edited.Settings);
                    Assert.That(field.Write(edited, field.Read(basic)), Is.EqualTo(basic), field.Name);
                }
    }
}
