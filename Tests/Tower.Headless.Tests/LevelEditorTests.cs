using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Tools;
using Tower.Simulation;

namespace Tower.Headless.Tests;

public sealed class LevelEditorTests
{
    [TestCase("visuals_1")]
    [TestCase("visuals_1-1")]
    public void VisualStudySavesAndReopensOnlyInTheToolsCatalog(string levelName)
    {
        string root = Directory.CreateTempSubdirectory("tower-visual-study-").FullName;
        try
        {
            var lights = new LightingScene("#101020", new DirectionalLight("#aabbff", -1, -2),
                [new LocalLight("#ffddaa", 20, 30, 40, Width: 5, Height: 7)]);
            var study = new LevelFile("visuals_1", levelName, ArenaDefinition.Default) { Lighting = lights };
            var editor = new LevelEditor(study);
            var revised = lights with { AmbientIntensity = 60,
                Directional = lights.Directional with { TowardX = 12, Intensity = 80 },
                Lights = [lights.Lights[0] with { X = 70, Width = 24, Intensity = 45 }] };
            editor.SetLighting(revised);
            Assert.That(editor.Dirty, Is.True);
            editor.Undo();
            Assert.That(editor.Dirty, Is.False);
            Assert.That(editor.Lighting, Is.EqualTo(lights));
            editor.Redo();
            Assert.That(editor.Draft().Lighting, Is.EqualTo(revised));
            editor.SetBackground(ArenaBackdrop.LancetChapel);
            Assert.That(editor.Save(root), Is.EqualTo(Path.Combine(root, "training", study.World, study.Name + ".json")));
            Assert.That(LevelFiles.List(root), Is.Empty);
            var reopened = LevelFiles.List(root, includeStudies: true).Single();
            Assert.That(reopened.Lighting?.Ambient, Is.EqualTo(lights.Ambient));
            Assert.That(reopened.Lighting?.AmbientIntensity, Is.EqualTo(revised.AmbientIntensity));
            Assert.That(reopened.Lighting?.Directional, Is.EqualTo(revised.Directional));
            Assert.That(reopened.Lighting?.Lights, Is.EqualTo(revised.Lights));
            Assert.That(reopened.Problem, Is.Null);
            Assert.That(reopened.Background, Is.EqualTo(ArenaBackdrop.LancetChapel));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void BackgroundSurvivesUndoPlaytestAndSave(bool pvp)
    {
        var arena = new ArenaDefinition([
            new ArenaPiece(ArenaPieceKind.Player1Spawn, 30, 90, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2Spawn, 310, 90, 1, 1)
        ], pvp: pvp);
        string root = Directory.CreateTempSubdirectory("tower-background-").FullName;
        try
        {
            LevelFiles.Save(new LevelFile("world1", "world1-2", arena), root);
            var original = LevelFiles.List(root).Single();
            var editor = new LevelEditor(original);
            var expected = ArenaBackdrop.CrescentDrift;
            Assert.That(editor.Background, Is.EqualTo(expected));
            editor.SetBackground(expected);
            Assert.That(editor.CanUndo, Is.False);
            editor.SetBackground(ArenaBackdrop.LancetChapel);
            Assert.That(editor.Dirty, Is.True);
            editor.Undo();
            Assert.That(editor.Background, Is.EqualTo(expected));
            Assert.That(editor.Dirty, Is.False);
            editor.Redo();
            Assert.That(editor.Draft().Background, Is.EqualTo(ArenaBackdrop.LancetChapel));
            editor.Save(root);
            Assert.That(editor.Dirty, Is.False);
            var reopened = LevelFiles.List(root).Single();
            Assert.That(reopened.Background, Is.EqualTo(ArenaBackdrop.LancetChapel));
            Assert.That(LevelFiles.Fingerprint(reopened.Arena), Is.EqualTo(LevelFiles.Fingerprint(arena)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestCase("\"SwitchbackPass\"", "CumulusBlue")]
    [TestCase("\"tidebellReach\"", "CrescentDrift")]
    [TestCase("\"Cinderworks\"", "LancetChapel")]
    [TestCase("\"LanternCenote\"", "LancetChapel")]
    [TestCase("\"MeridianWatch\"", "CrescentDrift")]
    [TestCase("0", "CumulusBlue")]
    [TestCase("1", "CrescentDrift")]
    [TestCase("2", "LancetChapel")]
    [TestCase("3", "LancetChapel")]
    [TestCase("4", "CrescentDrift")]
    public void SavingAnOlderBackgroundWritesItsReplacement(string stored, string expected)
    {
        string root = Directory.CreateTempSubdirectory("tower-legacy-background-").FullName;
        try
        {
            string directory = Directory.CreateDirectory(Path.Combine(root, "pve", "world1")).FullName;
            string path = Path.Combine(directory, "world1-1.json");
            File.WriteAllText(path, $$"""
                {"background":{{stored}},"pieces":[
                    {"kind":"Player1Spawn","x":30,"y":90,"width":1,"height":1},
                    {"kind":"Player2Spawn","x":310,"y":90,"width":1,"height":1}
                ]}
                """);
            var level = LevelFiles.List(root).Single();
            Assert.That(level.Problem, Is.Null);
            Assert.That(level.BackgroundOverride.ToString(), Is.EqualTo(expected));
            LevelFiles.Save(level, root);
            using var saved = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
            Assert.That(saved.RootElement.GetProperty("background").GetString(), Is.EqualTo(expected));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public void CrusherEditUndoAndRedoPreserveTheDraftLayout()
    {
        var arena = new ArenaDefinition([
            new ArenaPiece(ArenaPieceKind.Player1Spawn, 30, 90, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2Spawn, 310, 90, 1, 1)
        ], pvp: true);
        var editor = new LevelEditor(new LevelFile("world1", "world1-1", arena));
        var start = new ArenaPoint(120, 60);
        editor.Place(ArenaPieceKind.Crusher, start, new ArenaPoint(130, 60), 40);
        editor.Select(new ArenaPoint(125, 65));
        editor.CycleCrusherTrigger();
        editor.MoveSelected(new ArenaPoint(130, 70) - start);
        Assert.That(editor.Dirty, Is.True);
        Assert.That(editor.Selected.Value.Bounds, Is.EqualTo(new ArenaRect(130, 70, 20, 10)));

        editor.Undo();
        Assert.That(editor.Selected.Value.Bounds, Is.EqualTo(new ArenaRect(120, 60, 20, 10)));
        editor.Redo();

        var roundTrip = LevelFiles.Decode(LevelFiles.Encode(editor.Validate()));
        var crusher = roundTrip.Dynamic[0];
        Assert.That(roundTrip.PvP, Is.True);
        Assert.That(crusher.Bounds, Is.EqualTo(new ArenaRect(130, 70, 20, 10)));
        Assert.That(crusher.Trigger, Is.EqualTo(CrusherTrigger.Bodies));
        Assert.That(crusher.Travel, Is.EqualTo(40));
    }
}
