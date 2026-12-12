using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Tools;
using Tower.Simulation;

namespace Tower.Headless.Tests;

public sealed class PropAttachmentTests
{
    private static ArenaDefinition EmptyArena() => new([
        new(ArenaPieceKind.Player1Spawn, 30, 90, 1, 1),
        new(ArenaPieceKind.Player2Spawn, 310, 90, 1, 1)]);

    [Test]
    public void LegacyMountedFixtureReopensAsAPropWithItsOriginalLight()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var arena = new ArenaDefinition(EmptyArena().Pieces.ToArray().Append(new ArenaPiece(ArenaPieceKind.HorizontalPlatform, 90, 150, 30, 10, 40)));
            var dir = root.CreateSubdirectory("pve/world1");
            var path = Path.Combine(dir.FullName, "world1-1.json");
            File.WriteAllText(path, $$$"""
                {"pieces":{{{LevelFiles.Encode(arena)}}},"lighting":{"ambient":"#101020","lights":[
                  {"color":"#8899FF","x":110,"y":138,"radius":54,"height":6,"width":20,"intensity":43,"fixture":"GateLantern","platformSlot":0}]}}
                """);
            var file = LevelFiles.List(root.FullName).Single();
            var prop = file.Arena.Pieces[^1];
            var light = file.Lighting.Lights.Single();
            Assert.That((prop.Kind, prop.MountSlot, prop.Bounds.X, prop.Bounds.Y), Is.EqualTo((ArenaPieceKind.GateLantern, 0, 110, 138)));
            var editor = new LevelEditor(file);
            Assert.That(EditorGeometry.SelectionBounds(prop), Is.EqualTo(new ArenaRect(106, 126, 9, 18)));
            Assert.That(editor.HitTest(new(106, 126)), Is.EqualTo(3));
            Assert.That(editor.HitTest(new(115, 126)), Is.EqualTo(-1));
            Assert.That((light.OwnerPiece, light.PlatformSlot, light.Fixture), Is.EqualTo(((int?)3, (int?)null, (string)null)));
            Assert.That(LevelFiles.Fingerprint(file.Arena), Is.EqualTo(LevelFiles.Fingerprint(arena)));
            LevelFiles.Save(file, root.FullName);
            Assert.That(File.ReadAllText(path), Does.Not.Contain("\"fixture\""));
            var reopened = LevelFiles.List(root.FullName).Single();
            Assert.That(reopened.Arena.Pieces[^1], Is.EqualTo(prop));
            Assert.That(reopened.Lighting.Lights.Single(), Is.EqualTo(light));
        }
        finally { root.Delete(true); }
    }

    [TestCaseSource(nameof(Brushes))]
    public void LightsFollowTheirOwnerAndEraseUndoRestoresBoth(ArenaPieceKind kind)
    {
        var model = new LevelEditor(new LevelFile("world1", "world1-1", EmptyArena()));
        model.Place(kind, new(110, 120), new(110, 120), 30);
        int owner = model.Selection;
        model.AttachLight(false);
        model.AttachLight(true);
        var before = model.Lighting.Lights;
        model.MoveSelected(new(20, 10));
        var lights = model.Lighting.Lights;
        for (int i = 0; i < 2; i++)
        {
            Assert.That(lights[i].OwnerPiece, Is.EqualTo(owner));
            Assert.That((lights[i].X, lights[i].Y), Is.EqualTo((before[i].X + 20, before[i].Y + 10)));
        }
        Assert.That(lights[1].Width, Is.GreaterThan(1));
        model.Erase(model.Selected.Value.StartBounds.Center);
        Assert.That(model.Lighting.Lights, Is.Empty);
        model.Undo();
        Assert.That(model.Lighting.Lights, Is.EqualTo(lights));
    }

    private static ArenaPieceKind[] Brushes => Enum.GetValues<ArenaPieceKind>();

    [Test]
    public void MirroringCopiesComponentsAndRemovingEarlierPiecesKeepsTheirOwners()
    {
        var editor = new LevelEditor(new LevelFile("world1", "world1-1", EmptyArena()));
        editor.Place(ArenaPieceKind.SolidBlock, new(80, 120), new(100, 120), 0);
        editor.AttachLight(true);
        editor.MirrorTerrain(false);
        var lights = editor.Lighting.Lights;
        Assert.That(lights.Length, Is.EqualTo(2));
        Assert.That(lights[1].X, Is.EqualTo(CoopWorld.Width - 1 - lights[0].X));
        editor.Erase(new(80, 120));
        Assert.That(editor.Lighting.Lights.Single().OwnerPiece, Is.EqualTo(2));
        editor.ClearAll();
        Assert.That(editor.Lighting.Lights, Is.Empty);
        editor.Undo();
        Assert.That(editor.Lighting.Lights.Single().X, Is.EqualTo(lights[1].X));
    }
}
