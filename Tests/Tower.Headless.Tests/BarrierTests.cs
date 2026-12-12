using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Tools;
using Tower.Simulation;
using static Tower.Simulation.ArenaPieceKind;
using static Tower.Simulation.CoopInput;

namespace Tower.Headless.Tests;

public sealed class BarrierTests
{
    private static ArenaDefinition Room() => new([
        new(Player1Spawn, 126, 150, 1, 1), new(Player2Spawn, 285, 150, 1, 1),
        new(SolidBlock, 100, 150, 220, 10), new(Feather, 260, 132, 14, 14)
    ], pvp: true, wavesEnabled: false);

    [Test]
    public void ProtectedPlayerLeavesSecondPickupForAnotherPlayer()
    {
        var arena = new ArenaDefinition([
            new(Player1Spawn, 126, 150, 1, 1), new(Player2Spawn, 160, 150, 1, 1),
            new(SolidBlock, 100, 150, 220, 10),
            new(ArenaPieceKind.Barrier, 120, 132, 14, 14),
            new(ArenaPieceKind.Barrier, 120, 132, 14, 14)
        ], wavesEnabled: false);
        var world = new CoopWorld(GameplayConfiguration.Current, arena: arena);
        world.Step(0, 0, false);
        world.Step(0, 0, false);
        Assert.That(world.HasBarrier(0), Is.False);
        Assert.That(world.HasBarrier(1), Is.True);
        for (int i = 0; i < 30; i++)
            world.Step(0, Left, false);
        Assert.That(world.HasBarrier(1), Is.False);
        Assert.That(world.Actors[0].Shield, Is.EqualTo(1));
        Assert.That(world.Actors[1].Shield, Is.EqualTo(1));
    }

    [Test]
    public void EditorPickupAndArrowBreakReplayAcrossRollback()
    {
        var editor = new LevelEditor(new LevelFile("test", "barrier", Room()));
        editor.Place(ArenaPieceKind.Barrier, new(160, 130), new(160, 130), 0);
        var arena = LevelFiles.Decode(LevelFiles.Encode(editor.Validate()));
        Assert.That(arena.Barriers.Length, Is.EqualTo(1));
        var world = new CoopWorld(GameplayConfiguration.Current, arena: arena);
        var start = world.InitialSnapshot();
        void Pickup()
        {
            for (int i = 0; i < 42; i++)
                world.Step(Right, 0, false);
            Assert.That(world.Actors[0].Shield, Is.EqualTo(1));
            Assert.That(world.HasBarrier(0), Is.False);
            Assert.That(world.HasFeather(0), Is.True);
        }
        void Break()
        {
            for (int i = 0; i < 120; i++)
                world.Step(0, i < 40 ? Left | Shoot : 0, false);
            Assert.That(world.Actors[0].Shield, Is.Zero);
            Assert.That(world.Actors[0].Respawn, Is.Zero);
            Assert.That(world.HasBarrier(0), Is.False);
        }
        Pickup();
        var shielded = world.InitialSnapshot();
        Break();
        var end = world.InitialSnapshot();
        world.Load(start);
        Assert.That(world.HasBarrier(0), Is.True);
        Assert.That(world.Actors[0].Shield, Is.Zero);
        Pickup();
        Assert.That(world.InitialSnapshot(), Is.EqualTo(shielded));
        world.Load(shielded);
        Break();
        Assert.That(world.InitialSnapshot(), Is.EqualTo(end));
    }
}
