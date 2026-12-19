using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class BossEncounterTests
{
    private static CoopWorld Trial(BossDefense defense)
    {
        var t = GameplayConfiguration.Current;
        var world = Room(4, t with { Boss = t.Boss with { Defense = defense } }, mode: BossMode.Trial);
        Advance(world, WaveIntroTicks + 8);
        return world;
    }

    [TestCase(InterruptRule.Interruptible, BossStep.Recover)]
    [TestCase(InterruptRule.Committed, BossStep.Track)]
    [TestCase(InterruptRule.Stagger, BossStep.Recover)]
    [TestCase(InterruptRule.Counter, BossStep.Recover)]
    public void ThreeConcurrentHitsRespectOpeningLimit(InterruptRule rule, BossStep step)
    {
        var world = Trial(new BossDefense { Interrupt = rule, HitLimit = 2 });
        int initial = world.Actors[BellEye].Health;
        ShootEye(world, 0, -6);
        ShootEye(world, 1);
        ShootEye(world, 2, 6);
        Advance(world, 1);
        Assert.That(world.Actors[BellEye].Health, Is.EqualTo(initial - 2));
        Assert.That(world.Boss(BellEye).Emitter.Step, Is.EqualTo(step));
        Assert.That(world.BossVulnerable(BellEye), Is.False);
        Assert.That(world.Arrows[2].Ricochet, Is.EqualTo(4));
    }

    [TestCase(ThresholdRule.Stop, 0, 0)]
    [TestCase(ThresholdRule.Carry, -1, -1)]
    [TestCase(ThresholdRule.Bank, 0, -1)]
    public void ConcurrentHitsCrossProtectedThreshold(ThresholdRule rule, int during, int after)
    {
        var world = Trial(new BossDefense { Threshold = rule });
        int gate = world.Boss(BellEye).MaxHealth * world.Tuning.Boss.PhaseTwoPercent / 100;
        world.FixtureActors[BellEye].Health = gate + 1;
        ShootEye(world, 0, -4);
        ShootEye(world, 1, 4);
        Advance(world, 1);
        Assert.That(world.Actors[BellEye].Health, Is.EqualTo(gate + during));
        Assert.That(world.Boss(BellEye).Stage, Is.EqualTo(EncounterStage.Transition));
        Assert.That(world.BossVulnerable(BellEye), Is.False);
        Advance(world, world.Tuning.Boss.TransitionTicks);
        Assert.That(world.Actors[BellEye].Health, Is.EqualTo(gate + after));
    }
}
