using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Tools;
using Tower.Simulation;

namespace Tower.Headless.Tests;

public sealed class LevelEditorTests
{
    [Test]
    public void CrusherEditUndoAndRedoPreserveTheDraftLayout()
    {
        var arena = new ArenaDefinition([
            new ArenaPiece(ArenaPieceKind.Player1, 30, 90, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2, 310, 90, 1, 1)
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
