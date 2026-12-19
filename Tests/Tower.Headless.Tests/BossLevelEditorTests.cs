using NUnit.Framework;
using Tower.Session;
using Tower.Session.Configuration;
using Tower.Session.Tools;
using Tower.Session.Practice;
using Tower.Session.Playback;
using Tower.Simulation;
using static Tower.Simulation.ArenaPieceKind;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed class BossLevelEditorTests
{
    private static LevelFile Starter() => LevelEditor.NewBossLevel("world8", "world8-3");

    // This is the linked room saved by the first version of the workbench.
    internal static LevelFile Prototype() => new("world8", "world8-2", new ArenaDefinition([
        new(Player1Spawn, 204, 212, 1, 1), new(Player2Spawn, 158, 212, 1, 1),
        new(Player3Spawn, 296, 212, 1, 1), new(Player4Spawn, 364, 212, 1, 1),
        new(SolidBlock, 0, 212, 420, 28),
        new(ArenaPieceKind.BellEye, 210, 100, 1, 1) { Boss = BossMode.Trial, BossLink = 1 },
        new(OneWayPlatform, 10, 144, 56, 6), new(OneWayPlatform, 354, 144, 56, 6),
        new(VerticalPlatform, 82, 122, 54, 14, travel: 68, flipped: true) { BossLink = 1 },
        new(FallingPlatform, 284, 130, 50, 8) { BossLink = 1 }
    ], bossSettings: GameplayConfiguration.Current.Boss));

    [Test]
    public void BossSettingsTravelWithTheSavedLevelAndOverrideOnlyThisWorld()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var original = Starter();
            var model = new LevelEditor(original, true);
            var before = GameplayConfiguration.Current.Boss;
            var settings = before with { Toll = before.Toll with { ArcDegrees = 49 }, Duo = new() { Health = 41 },
                Order = BossOrder.Shuffle, Targeting = new() { Policy = TargetPolicy.Farthest } };
            model.SetBossSettings(settings);
            var draft = model.Draft();
            using var session = new SessionController(null, null);
            session.OpenPractice(true, draft, players: 2);
            Assert.That(session.World.Tuning.Boss, Is.EqualTo(settings));
            Assert.That(session.World.Actors[BellEyeSlot].Health, Is.EqualTo(41));
            Assert.That(model.Dirty, Is.True);
            var file = model.Save(root.FullName);
            Assert.That(file, Does.EndWith(Path.Combine("pve", "world8", "world8-3.json")));
            Assert.That(model.Dirty, Is.False);
            var copy = LevelFiles.List(root.FullName).Single();
            Assert.That(copy.Problem, Is.Null);
            Assert.That(copy.IsBossLevel, Is.True);
            Assert.That(copy.Arena.BossSettings, Is.EqualTo(settings));
            Assert.That(copy.Background, Is.EqualTo(original.Background));
            Assert.That(LevelFiles.Fingerprint(copy.Arena), Is.EqualTo(LevelFiles.Fingerprint(draft.Arena)));
            Assert.That(LevelFiles.Fingerprint(copy.Arena), Is.Not.EqualTo(LevelFiles.Fingerprint(original.Arena)));
            Assert.That(GameplayConfiguration.Current.Boss, Is.EqualTo(before));
            Assert.That(new CoopWorld(GameplayConfiguration.Current, arena: original.Arena).Tuning.Boss, Is.EqualTo(before));
            model.Undo();
            Assert.That(model.Dirty, Is.True);
            model.Redo();
            Assert.That(model.Dirty, Is.False);
        }
        finally { root.Delete(true); }
    }

    private const int BellEyeSlot = CoopWorld.BellEye;

    [Test]
    public void ConversionAndTimingScrubShareTheLevelHistory()
    {
        var level = new LevelFile("world1", "world1-1", new ArenaDefinition([
            new(Player1Spawn, 50, 210, 1, 1), new(Player2Spawn, 330, 210, 1, 1),
            new(SolidBlock, 0, 210, 420, 30), new(ArenaPieceKind.BellEye, 170, 70, 1, 1)]));
        string old = LevelFiles.Encode(level.Arena);
        Assert.That(old.TrimStart(), Does.StartWith("["));
        var model = new LevelEditor(level);
        model.SetBossLevel(true);
        Assert.That(model.Selected?.Boss, Is.EqualTo(BossMode.Bell));
        Assert.That(model.Selected?.Bounds.X, Is.EqualTo(170));
        var saved = model.BossSettings;
        model.BeginGesture();
        model.SetBossSettings(saved with { FinaleTicks = 19 });
        model.SetBossSettings(saved with { FinaleTicks = 22 });
        model.EndGesture();
        model.BeginGesture();
        model.SetBossSettings(saved with { FinaleTicks = 55 });
        model.EndGesture(cancel: true);
        Assert.That(model.BossSettings.FinaleTicks, Is.EqualTo(22));
        model.Undo();
        Assert.That(model.BossSettings, Is.EqualTo(saved));
        model.Undo();
        Assert.That(model.Dirty, Is.False);
        Assert.That(LevelFiles.Encode(model.Validate()), Is.EqualTo(old));
        model.Redo();
        model.Redo();
        model.SetBossLevel(false);
        Assert.That(LevelFiles.Encode(model.Validate()), Is.EqualTo(old));
        model.Undo();
        Assert.That(model.Validate().BossSettings.FinaleTicks, Is.EqualTo(22));
    }

    [Test]
    public void ConversionFindsAFreeMarkerWhenTheCenterIsBlocked()
    {
        var level = new LevelFile("world1", "world1-9", new ArenaDefinition([
            new(Player1Spawn, 50, 210, 1, 1), new(Player2Spawn, 330, 210, 1, 1),
            new(SolidBlock, 0, 210, 420, 30), new(SolidBlock, 195, 92, 60, 10)]));
        var editor = new LevelEditor(level);
        editor.SetBossLevel(true);
        Assert.That(editor.Validate().Enemies[0].Bounds.Center, Is.Not.EqualTo(new ArenaPoint(210, 100)));
        editor.Undo();
        Assert.That(editor.Dirty, Is.False);
    }

    [Test]
    public void SingleBossPlatformLinkingIsAtomicAndDeletionKeepsTheOtherPart()
    {
        var model = new LevelEditor(Prototype());
        model.Select(new ArenaPoint(102, 195));
        Assert.That(model.CanToggleBossPart, Is.True);
        model.ToggleBossPart();
        Assert.That(model.Validate().HandSlot(1), Is.Zero);
        Assert.That(model.Validate().DropSlot(1), Is.EqualTo(2));
        model.Select(new ArenaPoint(300, 132));
        model.ToggleBossPart();
        Assert.That(model.Validate().Enemies[0].BossLink, Is.Zero);
        model.ToggleBossPart();
        Assert.That(model.Validate().Enemies[0].BossLink, Is.EqualTo(1));
        model.Undo();
        Assert.That(model.Validate().DropSlot(1), Is.Zero);
        model.Undo();
        model.Undo();
        Assert.That(model.Dirty, Is.False);
        model.Select(new ArenaPoint(210, 95));
        model.CycleBoss();
        Assert.That(model.Validate().Enemies[0].Boss, Is.EqualTo(BossMode.Hand));
        model.Erase(new ArenaPoint(102, 195));
        Assert.That(model.Validate().Enemies[0].Boss, Is.EqualTo(BossMode.Trial));
        Assert.That(model.Validate().DropSlot(1), Is.EqualTo(1));
        model.Undo();
        Assert.That(model.Validate().HandSlot(1), Is.EqualTo(1));
    }

    [Test]
    public void FullPlaytestUsesNormalRulesAndAnUnsavedLevel()
    {
        var editor = new LevelEditor(Starter());
        editor.SetBossSettings(editor.BossSettings with { Solo = new() { Health = 21 } });
        var draft = new BossDraft(editor.BossSettings)
        {
            Shield = true, Phase = 2, Sample = BossPreviewMode.Classic, Attack = BossAttack.Split, Weapon = PracticeWeapon.Peltast
        };
        var preview = new BossPractice(editor.Draft(), draft, 0);
        Assert.That(preview.World.Boss(preview.Slot).Mode, Is.EqualTo(BossMode.Classic));
        var test = new BossPractice(editor.Draft(), draft, 0, fullTest: true);
        var world = test.World;
        Assert.That(world.InRun, Is.True);
        Assert.That(world.WaveIntroRemaining, Is.EqualTo(WaveIntroTicks));
        Assert.That(world.Tuning.PracticeSafe || world.Tuning.BossInvincible, Is.False);
        Assert.That(world.UsesPeltast(0), Is.True);
        Assert.That(world.Actors[test.Slot].Health, Is.EqualTo(21));
        for (int i = 0; i < WaveIntroTicks; i++) test.Update(0, step: true);
        Assert.That(world.Boss(test.Slot).Phase, Is.EqualTo(1));
        Assert.That(world.Boss(test.Slot).Attack, Is.EqualTo(BossAttack.Volley));
        Assert.That(editor.Dirty, Is.True);
    }

    [Test]
    public void RecordingReplaysAnEmbeddedLevelWithoutTheEditor()
    {
        var editor = new LevelEditor(Starter());
        editor.SetBossSettings(editor.BossSettings with { Toll = new() { StrikeWarning = 23 } });
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: editor.Validate());
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("TOWERSOLO2"u8);
        writer.Write(GameplayConfiguration.Fingerprint);
        writer.Write(LevelFiles.Encode(world.Arena));
        writer.Write(world.InitialSnapshot());
        for (int i = 0; i < 420; i++)
        {
            world.Step(0, 0);
            writer.Write((ushort)0);
            writer.Write(PracticeReplay.EncodeAssist(ShotAssistMode.Both));
            writer.Write(System.Security.Cryptography.SHA256.HashData(world.InitialSnapshot()));
        }
        editor.Undo();
        var playback = new PracticeReplay.Playback(stream.ToArray());
        playback.Seek(405);
        playback.Seek(207);
        Assert.That(playback.World.Tuning.Boss.Toll.StrikeWarning, Is.EqualTo(23));
        playback.Seek(420);
        Assert.That(playback.World.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
    }

    [Test]
    public void OnlyPveCanEnableAndMalformedTuningCannotLoad()
    {
        var file = Starter();
        var text = LevelFiles.Encode(file.Arena);
        Assert.Throws<ArgumentException>(() => LevelFiles.Decode(text, true));
        Assert.Throws<InvalidDataException>(() => LevelFiles.Decode(text.Replace("\"swingTicks\": 108", "\"swingTicks\": 0")));
        Assert.Throws<ArgumentException>(() => LevelFiles.Decode(text.Replace("\"lastTollPercent\": 30", "\"lastTollPercent\": 65")));
        var pieces = file.Arena.Pieces.ToArray();
        var versus = new LevelEditor(file with { Arena = new ArenaDefinition(pieces, pvp: true) });
        Assert.Throws<ArgumentException>(() => versus.SetBossLevel(true));
        var study = new LevelEditor(file with { World = "visuals_1", Arena = new ArenaDefinition(pieces) });
        Assert.Throws<ArgumentException>(() => study.SetBossLevel(true));
        var editor = new LevelEditor(file);
        editor.Select(new ArenaPoint(210, 95));
        editor.Erase(new ArenaPoint(210, 95));
        Assert.Throws<ArgumentException>(() => editor.Draft());
        editor.Undo();
        Assert.That(editor.Validate().IsBossLevel, Is.True);
    }
}
