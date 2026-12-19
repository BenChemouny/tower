using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class BossEncounterTests
{
    [TestCase(1, 10)]
    [TestCase(2, 15)]
    [TestCase(3, 19)]
    [TestCase(4, 23)]
    public void FixedPartyScalingAndEligibleTargets(int size, int hp)
    {
        var world = Room(size, mode: BossMode.Trial);
        Advance(world, WaveIntroTicks);
        var boss = world.Boss(BellEye);
        Assert.That(boss.MaxHealth, Is.EqualTo(hp));
        Assert.That(boss.Target, Is.EqualTo(1));
        Assert.That(boss.SecondTarget, Is.EqualTo(size > 2 ? 2 : 0));
        Assert.That(world.ChooseBossTarget(BellEye, 1), Is.EqualTo(size == 1 ? 1 : 2));
        world.FixtureActors[0].ProtectedUntil = world.ActionTick + 4;
        Assert.That(world.ChooseBossTarget(BellEye, 0), Is.EqualTo(size == 1 ? 0 : 2));
        world.FixtureActors[0].Respawn = int.MaxValue;
        Advance(world, 1);
        Assert.That(world.Actors[BellEye].Health, Is.EqualTo(hp));
        Assert.That(world.Boss(BellEye).LockX, Is.EqualTo(boss.LockX));
    }

    [TestCase(TargetPolicy.Nearest, 1)]
    [TestCase(TargetPolicy.Farthest, 4)]
    public void TrackingStopsAtWarning(TargetPolicy policy, int target)
    {
        var t = GameplayConfiguration.Current;
        var world = Room(4, t with { Boss = t.Boss with { Targeting = new() { Policy = policy } } }, mode: BossMode.Trial);
        Advance(world, WaveIntroTicks + t.Boss.Volley.TrackTicks);
        var locked = world.Boss(BellEye);
        Assert.That(locked.Target, Is.EqualTo(target));
        world.FixtureActors[target - 1].X += 25 * Scale;
        Advance(world, 6);
        Assert.That(world.Boss(BellEye).LockX, Is.EqualTo(locked.LockX));
    }
}
