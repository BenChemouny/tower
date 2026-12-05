using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Tools;
using Tower.Simulation;

namespace Tower.Headless.Tests;

public sealed class WorkbenchTests
{
    private static ArenaDefinition Arena(params ArenaPiece[] extra) => new(new ArenaPiece[]
    {
        new(ArenaPieceKind.Player1Spawn, 35, 100, 1, 1),
        new(ArenaPieceKind.Player2Spawn, 315, 100, 1, 1)
    }.Concat(extra));

    private static LevelEditor Editor(params ArenaPiece[] extra) => new(new LevelFile("world1", "world1-1", Arena(extra)));

    [TestCase("missing player")]
    [TestCase("embedded enemy")]
    [TestCase("empty wave")]
    public void InvalidDraftBlocksBothPlaytestAndSave(string fault)
    {
        var editor = Editor();
        switch (fault)
        {
            case "missing player":
                editor.Erase(new ArenaPoint(35, 96));
                break;
            case "empty wave":
                editor.BrowseWave(1);
                goto default;
            default:
                if (fault == "embedded enemy")
                    editor.Place(ArenaPieceKind.SolidBlock, new(100, 60), new(130, 90), 0);
                editor.Place(ArenaPieceKind.Archer, new(110, 80), new(110, 80), 0);
                break;
        }
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var preflight = Assert.Throws<ArgumentException>(() => editor.Draft());
            var save = Assert.Throws<ArgumentException>(() => editor.Save(root.FullName));
            Assert.That(save!.Message, Is.EqualTo(preflight!.Message));
            Assert.That(root.EnumerateFileSystemInfos(), Is.Empty);
        }
        finally { root.Delete(true); }
    }

    [Test]
    public void GesturesAreOneRevisionAndCancelledScrubsPreserveRedo()
    {
        var editor = Editor();
        var p = new ArenaPoint(150, 80);
        editor.Place(ArenaPieceKind.FlyingEye, p, p, 0, 30);
        editor.BeginGesture();
        for (int ticks = 31; ticks <= 160; ticks++) editor.SetSpawnDelay(ticks);
        editor.EndGesture();
        editor.Undo();
        Assert.That(editor.Selected!.Value.SpawnDelayTicks, Is.EqualTo(30));
        editor.BeginGesture();
        editor.MoveSelected(new(10, 20));
        editor.EndGesture(cancel: true);
        editor.Redo();
        Assert.That(editor.Selected!.Value.Bounds.X, Is.EqualTo(155));
        Assert.That(editor.Selected.Value.SpawnDelayTicks, Is.EqualTo(160));
        editor.FlipSelected();
        editor.MoveSelected(new(10, 0));
        editor.AdjustWave(1);
        editor.ReorderWave(-1);
        string layout = LevelFiles.Encode(editor.Draft().Arena);
        Assert.That(LevelFiles.Decode(layout).Enemies[0].SpawnDelayTicks, Is.EqualTo(160));
        editor.Undo();
        Assert.That(editor.Wave, Is.EqualTo(1));
        editor.Redo();
        Assert.That(editor.Wave, Is.Zero);
        Assert.That(LevelFiles.Encode(editor.Draft().Arena), Is.EqualTo(layout));
    }

    [Test]
    public void RemovingAPlatformRemapsAttachedLightsAndUndoRestoresThem()
    {
        var arena = Arena(new(ArenaPieceKind.HorizontalPlatform, 40, 150, 20, 10, 40),
            new(ArenaPieceKind.VerticalPlatform, 220, 110, 20, 10, 40));
        var editor = new LevelEditor(new LevelFile("world1", "world1-1", arena)
        {
            Lighting = new LightingScene("#777777", Lights: [new("#AAAAFF", 30, 40, 20, PlatformSlot: 0),
                new("#FFAABB", 60, 60, 16, PlatformSlot: 1)])
        });
        editor.Erase(new(45, 155));
        Assert.That(editor.Draft().Lighting.Lights.Select(l => l.PlatformSlot), Is.EqualTo(new int?[] { null, 0 }));
        editor.Undo();
        Assert.That(editor.Dirty, Is.False);
        editor.MirrorTerrain(false);
        Assert.That(editor.Draft().Lighting.Lights.Select(l => l.PlatformSlot), Is.EqualTo(new int?[] { 0, null }));
    }

    [Test]
    public void DeepHistoryRestoresTheOriginalDocumentAndScrubbingBackIsClean()
    {
        var editor = Editor();
        for (int i = 0; i < 256; i++) editor.SetBackground(i % 2 == 0 ? ArenaBackdrop.LancetChapel : ArenaBackdrop.CrescentDrift);
        for (int i = 0; i < 256; i++) editor.Undo();
        Assert.That(editor.Dirty, Is.False);
        Assert.That(editor.CanUndo, Is.False);
        editor.BeginGesture();
        editor.SetBackground(ArenaBackdrop.CrescentDrift);
        editor.SetBackground(editor.File.Background);
        editor.EndGesture();
        Assert.That(editor.CanUndo, Is.False);
        Assert.That(editor.CanRedo, Is.True);
    }

    [Test]
    public void LegacyLightingWithOmittedPropertiesLoadsWithDefaults()
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            string folder = Directory.CreateDirectory(Path.Combine(root, "pve", "world1")).FullName;
            string pieces = LevelFiles.Encode(Arena());
            File.WriteAllText(Path.Combine(folder, "world1-1.json"), $$$"""
                {"pieces":{{{pieces}}},"lighting":{"ambient":"#778899","lights":[{"color":"#FFAA77","x":50,"y":60,"radius":40}]}}
                """);
            var level = LevelFiles.List(root).Single();
            Assert.That(level.Problem, Is.Null);
            var light = level.Lighting.Lights.Single();
            Assert.That((light.Width, light.Height, light.Intensity, light.CastsShadows), Is.EqualTo((1, 1, 100, true)));
            Assert.That(level.Lighting.AmbientIntensity, Is.EqualTo(100));
        }
        finally { Directory.Delete(root, true); }
    }

    [Test]
    public void HiddenPiecesCannotInterceptSelectionOrErase()
    {
        var editor = Editor();
        var p = new ArenaPoint(150, 70);
        editor.Place(ArenaPieceKind.SolidBlock, p, p, 0);
        editor.Place(ArenaPieceKind.Archer, p, p, 0);
        editor.Erase(new ArenaPoint(155, 70), piece => ArenaDefinition.IsTerrain(piece.Kind));
        Assert.That(editor.Pieces.Any(piece => piece.Kind == ArenaPieceKind.Archer), Is.True);
        Assert.That(editor.Pieces.Any(piece => ArenaDefinition.IsTerrain(piece.Kind)), Is.False);
    }

    [Test]
    public void DelayedEnemyReservesTheWaveAndRestoresBeforeActivation()
    {
        var arena = Arena(new ArenaPiece(ArenaPieceKind.FlyingEye, 170, 90, 1, 1, spawnDelayTicks: 60));
        var world = new CoopWorld(GameplayConfiguration.Current, arena: arena);
        int id = Enumerable.Range(CoopWorld.PlayerCapacity, world.Actors.Length - CoopWorld.PlayerCapacity)
            .Single(i => world.Actors[i].SpawnWave == 1);
        int due = world.Actors[id].SpawnUntil;
        Assert.That(due, Is.EqualTo(world.Tick + world.WaveIntroRemaining + 60));
        while (world.Tick < due - 25) world.Step(0, 0);
        byte[] snapshot = world.InitialSnapshot();
        var restored = new CoopWorld(GameplayConfiguration.Current, arena: arena);
        restored.Load(snapshot);
        while (world.Tick < due)
        {
            Assert.That(world.WaveEnemiesRemaining, Is.EqualTo(1));
            Assert.That(world.IsTangible(id), Is.False);
            Assert.That(world.Actors[id].X, Is.EqualTo(170 * CoopWorld.Scale));
            world.Step(0, 0);
            restored.Step(0, 0);
        }
        Assert.That(world.IsTangible(id), Is.True);
        Assert.That(restored.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
    }

    [Test]
    public void ZeroDelayKeepsLegacyArrayAndObjectEncodingCompatible()
    {
        var old = Arena(new ArenaPiece(ArenaPieceKind.Archer, 145, 80, 1, 1));
        string array = LevelFiles.Encode(old);
        Assert.That(array, Does.Not.Contain("spawnDelayTicks"));
        foreach (string json in new[] { array, "{\"pieces\":" + array + "}" })
        {
            var loaded = LevelFiles.Decode(json);
            Assert.That(loaded.Enemies[0].SpawnDelayTicks, Is.Zero);
            Assert.That(LevelFiles.Encode(loaded), Is.EqualTo(array));
        }
    }
}
