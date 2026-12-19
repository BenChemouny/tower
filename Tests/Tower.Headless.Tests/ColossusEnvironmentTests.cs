using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.ArenaPieceKind;

namespace Tower.Headless.Tests;

public sealed partial class ColossusTests
{
    [Test]
    public void OnlyLinkedBridgeDropsWhenPhaseChanges()
    {
        var arena = new ArenaDefinition([
            new(Player1Spawn, 70, 200, 1, 1), new(Player2Spawn, 350, 200, 1, 1),
            new(SolidBlock, 0, 200, 420, 10),
            new(Colossus, 210, 90, 1, 1) { Boss = BossMode.Colossus, BossLink = 4 },
            new(FallingPlatform, 145, 145, 30, 10) { BossLink = 4 },
            new(FallingPlatform, 260, 145, 30, 10)
        ], bossSettings: ColossusSettings.Defaults());
        var w = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena);
        Advance(w, CoopWorld.WaveIntroTicks);
        w.FixtureActors[CoopWorld.BellEye].Health = w.Boss(CoopWorld.BellEye).MaxHealth * w.Tuning.Boss.PhaseTwoPercent / 100;
        var save = w.InitialSnapshot();
        Advance(w, 2);
        Assert.That(w.Stats.FallenTiles, Is.EqualTo(1));
        Assert.That(w.Tiles[1].Mode, Is.Zero);
        var after = w.InitialSnapshot();
        w.Load(save);
        Advance(w, 2);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }
}
