using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;
using static Tower.Simulation.ArenaPieceKind;

namespace Tower.Headless.Tests;

public class HazardTests
{
    [Test]
    public void WrappedWarningHitsOnceThenDissipatesAndRetires()
    {
        var w = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: new ArenaDefinition([
            new(Player1Spawn, 4, 180, 1, 1), new(Player2Spawn, 210, 180, 1, 1), new(SolidBlock, 0, 180, 420, 30)], wavesEnabled: false));
        w.FixtureActors[0].Shield = 1;
        Assert.That(w.AddHazard(new(413, 170, 18, 10), 3, 4, 2, vx: Scale), Is.True);
        void Step(int n) { for (int i = 0; i < n; i++) w.Step(0, 0); }
        Step(2);
        Assert.That(w.StageOf(w.Hazards[0]), Is.EqualTo(HazardStage.Warning));
        Assert.That(w.Stats.Hits, Is.Zero);
        var state = w.InitialSnapshot();
        Step(5);
        Assert.That(w.Stats.Hits, Is.EqualTo(1));
        Assert.That(w.StageOf(w.Hazards[0]), Is.EqualTo(HazardStage.Dissipating));
        var after = w.InitialSnapshot();
        w.Load(state);
        Step(5);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
        Step(2);
        Assert.That(w.Hazards[0], Is.EqualTo(default(Hazard)));
    }

    [Test]
    public void ShockwaveHasAnExclusiveRangeAndBoundedStorage()
    {
        var wave = new Shockwave(3, 210, 10, 9);
        Assert.That((wave.At(-1), wave.At(0), wave.At(69), wave.At(70)), Is.EqualTo((-1, 0, 207, -1)));
        var w = new CoopWorld(GameplayConfiguration.Current);
        for (int i = 0; i < w.Hazards.Length; i++) Assert.That(w.AddHazard(new(1, 2, 3, 4), 5, 6, 7), Is.True);
        Assert.That(w.AddHazard(new(1, 2, 3, 4), 5, 6, 7), Is.False);
    }
}
