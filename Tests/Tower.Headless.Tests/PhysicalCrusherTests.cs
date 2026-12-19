using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.ArenaPieceKind;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed class PhysicalCrusherTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void SlamPushesAndOnlyKillsOnActualCompression(bool pinned)
    {
        var room = new ArenaDefinition([new(Player1Spawn, 120, 120, 1, 1), new(Player2Spawn, 300, 120, 1, 1),
            new(Crusher, 100, 45, 40, 10, pinned ? 65 : 30), new(SolidBlock, 0, 120, 420, 10)]);
        var w = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: room);
        w.FixtureTiles[0].Crusher = CrusherPhase.Slamming;
        w.FixtureActors[0].Y = 74 * Scale;
        w.Step(0, 0);
        Assert.That(w.Stats.Hits, Is.Zero);
        Assert.That(w.Actors[0].Y, Is.GreaterThan(74 * Scale));
        var save = w.InitialSnapshot();
        void Finish()
        {
            for (int i = 0; i < 40 && w.Tiles[0].Crusher == CrusherPhase.Slamming; i++) w.Step(0, 0);
        }
        Finish();
        Assert.That(w.Stats.Crushed, Is.EqualTo(pinned ? 1 : 0));
        Assert.That(w.Stats.Hits, Is.EqualTo(w.Stats.Crushed));
        var after = w.InitialSnapshot();
        w.Load(save);
        Finish();
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }
}
