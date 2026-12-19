using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class BossEncounterTests
{
    [Test]
    public void OverlappingMotionAndFireRestoreMidWarning()
    {
        var world = Room(mode: BossMode.Trial);
        Advance(world, WaveIntroTicks + 24);
        var state = world.Boss(BellEye);
        Assert.That(state.Motion.Step, Is.EqualTo(BossStep.Outbound));
        Assert.That(state.Emitter.Step, Is.EqualTo(BossStep.Warning));
        var warning = world.InitialSnapshot();
        Advance(world, 12);
        Assert.That(world.Boss(BellEye).Emitter.Step, Is.EqualTo(BossStep.Fire));
        Assert.That(world.Stats.EnemyShots, Is.EqualTo(5));
        Advance(world, 30);
        Assert.That(world.Stats.EnemyShots, Is.EqualTo(15));
        var expected = world.InitialSnapshot();
        Advance(world, 40);
        world.Load(warning);
        Advance(world, 42);
        Assert.That(world.InitialSnapshot(), Is.EqualTo(expected));
    }

    [TestCase(BossOrder.Weighted)]
    [TestCase(BossOrder.Shuffle)]
    public void PhaseTwoOrderReplaysFromTheMiddleOfAPair(BossOrder order)
    {
        var settings = new BossTuning
        {
            Order = order, Solo = new() { Recovery = 2 },
            Volley = new() { TrackTicks = 2, WarningTicks = 2, Pulses = 1, Rays = 1 },
            Targeting = new() { RequireSight = false }
        };
        var tuning = GameplayConfiguration.Current with { Boss = settings, PracticeSafe = true, StartBossPhase = 2 };
        var world = Room(tuning: tuning, mode: BossMode.Trial);
        Advance(world, WaveIntroTicks + 3);
        var start = world.InitialSnapshot();
        var attacks = new BossAttack[40];
        for (int i = 0; i < attacks.Length; i++)
        {
            var state = world.Boss(BellEye);
            Assert.That(state.AttackNumber, Is.EqualTo(i + 1));
            attacks[i] = state.Attack;
            if (order == BossOrder.Shuffle && i % 2 == 1)
                Assert.That(attacks[i], Is.Not.EqualTo(attacks[i - 1]));
            Advance(world, 7);
        }
        Assert.That(attacks, Does.Contain(BossAttack.Split));
        Assert.That(attacks, Does.Contain(BossAttack.Volley));
        var expected = world.InitialSnapshot();
        world.Load(start);
        Advance(world, attacks.Length * 7);
        Assert.That(world.InitialSnapshot(), Is.EqualTo(expected));
    }

    [Test]
    public void ForcedAndReactiveAttacksOverrideWeights()
    {
        var state = new BossState { Phase = 2, ActorSlot = BellEye };
        var volley = new BossTuning { Order = BossOrder.Weighted, SplitPercent = 0 };
        var split = volley with { SplitPercent = 100 };
        for (state.AttackNumber = 0; state.AttackNumber < 128; state.AttackNumber++)
        {
            Assert.That(BossSequence.Select(state, BossAttack.Auto, volley), Is.EqualTo(BossAttack.Volley));
            Assert.That(BossSequence.Select(state, BossAttack.Auto, split), Is.EqualTo(BossAttack.Split));
        }
        state.Counter = 1;
        Assert.That(BossSequence.Select(state, BossAttack.Auto, volley), Is.EqualTo(BossAttack.Split));
        Assert.That(BossSequence.Select(state, BossAttack.Volley, split), Is.EqualTo(BossAttack.Volley));
    }

    [Test]
    public void TransitionRestartsChannelsAndChangesAttack()
    {
        var world = Room(mode: BossMode.Trial);
        Advance(world, WaveIntroTicks);
        world.FixtureActors[BellEye].Health = 2;
        Advance(world, 1);
        Assert.That(world.Boss(BellEye).Stage, Is.EqualTo(EncounterStage.Transition));
        Advance(world, world.Tuning.Boss.TransitionTicks);
        var state = world.Boss(BellEye);
        Assert.That((state.Phase, state.Attack), Is.EqualTo((2, BossAttack.Split)));
        Assert.That(BossSequence.Select(state, BossAttack.Auto, world.Tuning.Boss), Is.EqualTo(BossAttack.Volley));
        Assert.That(world.Actors[BellEye].Health, Is.EqualTo(2));
    }
}
