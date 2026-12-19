using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;
using static Tower.Simulation.ArenaPieceKind;

namespace Tower.Headless.Tests;

public sealed partial class ColossusTests
{
    private static CoopWorld Guardian(BossTuning settings = null, int players = 1, bool safe = false)
    {
        var arena = new ArenaDefinition([
            new(Player1Spawn, 90, 200, 1, 1), new(Player2Spawn, 330, 200, 1, 1),
            new(SolidBlock, 0, 200, 420, 16),
            new(Colossus, 210, 90, 1, 1) { Boss = BossMode.Colossus }
        ], bossSettings: settings ?? ColossusSettings.Defaults());
        var copy = LevelFiles.Decode(LevelFiles.Encode(arena));
        Assert.That(copy.BossSettings, Is.EqualTo(arena.BossSettings));
        var world = new CoopWorld(GameplayConfiguration.Current with { PracticeSafe = safe }, arena: copy, playerCount: players, playRun: true);
        Advance(world, WaveIntroTicks);
        return world;
    }

    private static void Advance(CoopWorld w, int ticks)
    {
        for (int i = 0; i < ticks; i++) w.Step([0, 0, 0, 0]);
    }

    [Test]
    public void HandsWaitForClearSpaceAndRejectSolidStartingPositions()
    {
        ArenaPiece[] room = [new(Player1Spawn, 70, 200, 1, 1), new(Player2Spawn, 260, 200, 1, 1),
            new(Colossus, 210, 90, 1, 1) { Boss = BossMode.Colossus }];
        var settings = ColossusSettings.Defaults();
        Assert.Throws<ArgumentException>(() => new ArenaDefinition([.. room, new(SolidBlock, 85, 112, 10, 10)],
            bossSettings: settings));
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true,
            arena: new ArenaDefinition(room, bossSettings: settings));
        Advance(world, WaveIntroTicks - 1);
        world.FixtureActors[0].Y = 120 * Scale;
        world.Step(0, 0);
        Assert.That(world.Parts.Length, Is.Zero);
        world.FixtureActors[0].X = 145 * Scale;
        world.Step(0, 0);
        Assert.That(world.Parts.Length, Is.EqualTo(3));
    }

    [Test]
    public void OneEncounterOwnsIndependentPartsAcrossRestore()
    {
        var w = Guardian();
        Assert.That(w.Stats.Spawned, Is.EqualTo(1));
        Assert.That(w.Parts.Length, Is.EqualTo(3));
        Assert.That(w.Parts[2].Role, Is.EqualTo(PartRole.RightHand));
        Assert.That(w.Parts[1].Generation, Is.EqualTo(w.Boss(CoopWorld.BellEye).Generation));
        var state = w.InitialSnapshot();
        w.FixtureParts[2].Duration = 77;
        w.Load(state);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(state));
        Assert.That(w.PartRect(1), Is.EqualTo(new ArenaRect(56, 110, 32, 32)));
    }
}
