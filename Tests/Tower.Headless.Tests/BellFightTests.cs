using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Practice;
using Tower.Session.Tools;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class BossEncounterTests
{
    private static LevelFile BellRoom() => LevelEditor.NewBossLevel("world1", "world1-5");

    private static CoopWorld StartBell(int phase = 1, int players = 1, bool contactTest = false)
    {
        var file = BellRoom();
        var model = new LevelEditor(file);
        if (contactTest)
            model.SetBossSettings(model.BossSettings with { Volley = new() { Range = 1 } });
        var draft = new BossDraft(model.BossSettings) { Phase = phase, Players = players, Safe = !contactTest };
        return new BossPractice(model.Draft(), draft, 0).World;
    }

    [Test]
    public void AwakeningTelegraphsThreePulsesAndOneHitInterruptsTheRest()
    {
        var world = StartBell();
        Assert.That(world.Arena.HasBossTerrain, Is.False);
        Assert.That(world.Arena.Dynamic.Length, Is.Zero);
        Assert.That(world.Boss(BellEye).Mode, Is.EqualTo(BossMode.Bell));
        Assert.That(BossParameter.Pages.Select(p => p.Name), Does.Not.Contain("Hand timing"));
        Advance(world, 36);
        Assert.That(world.Stats.EnemyShots, Is.EqualTo(5));
        var snapshot = world.InitialSnapshot();
        Advance(world, 30);
        Assert.That(world.Stats.EnemyShots, Is.EqualTo(15));
        world.Load(snapshot);
        ShootEye(world);
        Advance(world, 1);
        Assert.That(world.Boss(BellEye).Emitter.Step, Is.EqualTo(BossStep.Recover));
        Assert.That(world.BossVulnerable(BellEye), Is.True);
        ShootEye(world, 1, 5);
        Advance(world, 1);
        Assert.That(world.BossVulnerable(BellEye), Is.False);
        Advance(world, 28);
        Assert.That(world.Stats.EnemyShots, Is.EqualTo(5));
        Assert.That(world.Actors[BellEye].Health, Is.EqualTo(8));
    }

    [TestCase(1, 6, 3)]
    [TestCase(2, 9, 4)]
    [TestCase(3, 12, 5)]
    [TestCase(4, 14, 6)]
    public void BothChainBreaksProtectTheNextPhaseAndReplay(int players, int swingHp, int coreHp)
    {
        var world = StartBell(players: players);
        foreach (int hp in new[] { swingHp, coreHp })
        {
            int phase = world.Boss(BellEye).Phase;
            world.FixtureActors[BellEye].Health = hp + 1;
            int offset = world.BellWeakOffset(BellEye) / Scale;
            ShootEye(world, 0, offset);
            ShootEye(world, 1, offset + 4);
            Advance(world, 1);
            Assert.That(world.Actors[BellEye].Health, Is.EqualTo(hp));
            Assert.That(world.Sounds.HasFlag(WorldSound.BossPhase), Is.True);
            var boss = world.Boss(BellEye);
            Assert.That(boss.Stage, Is.EqualTo(EncounterStage.Transition));
            Assert.That(world.BossVulnerable(BellEye), Is.False);
            Assert.That(boss.Emitter.Step, Is.EqualTo(BossStep.Idle));
            var snap = world.InitialSnapshot();
            Advance(world, boss.Motion.Duration);
            Assert.That(world.Boss(BellEye).Phase, Is.EqualTo(phase + 1));
            Assert.That(world.BossVulnerable(BellEye), Is.True);
            var expected = world.InitialSnapshot();
            world.Load(snap);
            Advance(world, boss.Motion.Duration);
            Assert.That(world.InitialSnapshot(), Is.EqualTo(expected));
        }
        Assert.That(world.Actors[BellEye].Y, Is.EqualTo(184 * Scale));
        Assert.That(world.Boss(BellEye).OpenCore, Is.True);
        Assert.That(world.Sounds.HasFlag(WorldSound.CrusherImpact), Is.True);
        Assert.That(world.Stats.FallenTiles, Is.Zero);
    }

    [Test]
    public void PendulumMovesTheDamageZoneAndFansAcrossTheLockedPoint()
    {
        var world = StartBell(2);
        int offset = world.BellWeakOffset(BellEye) / Scale;
        Assert.That(offset, Is.LessThan(-world.WeakWidth(BellEye) / 2));
        var start = world.InitialSnapshot();
        ShootEye(world);
        Advance(world, 1);
        Assert.That(world.Arrows[0].Ricochet, Is.EqualTo(4));
        world.Load(start);
        ShootEye(world, offset: offset);
        Advance(world, 1);
        Assert.That(world.Arrows[0].Ricochet, Is.EqualTo(3));
        world.Load(start);
        Advance(world, 36);
        int aim = world.Actors[BellEye].AimX;
        Assert.That(world.Stats.EnemyShots, Is.Positive);
        Advance(world, 30);
        Assert.That(Math.Sign(world.Actors[BellEye].AimX), Is.Not.EqualTo(Math.Sign(aim)));
        Assert.That(world.BellWeakOffset(BellEye), Is.Positive);
    }

    [Test]
    public void BodyContactHurtsButADashPassesThrough()
    {
        var world = StartBell(2, contactTest: true);
        ref var player = ref world.FixtureActors[0];
        player.X = world.Actors[BellEye].X;
        player.Y = world.Actors[BellEye].Y;
        var snapshot = world.InitialSnapshot();
        Advance(world, 1);
        Assert.That(world.IsTangible(0), Is.False);
        world.Load(snapshot);
        world.Step(CoopInput.Dodge | CoopInput.Right, 0);
        Assert.That(world.IsTangible(0), Is.True);
        Assert.That(player.Dash, Is.Positive);
    }

    [Test]
    public void HeavyStrikeSendsTwoJumpableFrontsAcrossThePlatform()
    {
        var world = StartBell(2, 2, contactTest: true);
        int ticks = 0;
        while (world.BellWaveDistance(world.Boss(BellEye)) < 0 && ++ticks < 300) Advance(world, 1);
        Assert.That(world.BellWaveDistance(world.Boss(BellEye)), Is.Zero);
        Assert.That(world.Sounds.HasFlag(WorldSound.CrusherImpact), Is.True);
        var before = world.InitialSnapshot();
        Advance(world, 14);
        Assert.That(world.IsTangible(0) || world.IsTangible(1), Is.False);
        var after = world.InitialSnapshot();
        world.Load(before);
        Advance(world, 14);
        Assert.That(world.InitialSnapshot(), Is.EqualTo(after));
        world.Load(before);
        for (int tick = 0; tick < 14; tick++) world.Step(CoopInput.Jump, CoopInput.Jump);
        Assert.That(world.IsTangible(0) && world.IsTangible(1), Is.True);
    }

    [TestCase(ProjectileKind.Arrow)]
    [TestCase(ProjectileKind.Spear)]
    [TestCase(ProjectileKind.Chakram)]
    [TestCase(ProjectileKind.Bullet)]
    public void BrokenCasingExposesTheCoreFromTheSide(ProjectileKind kind)
    {
        var world = StartBell(3);
        int x = 198 * Scale, y = 174 * Scale;
        if (kind == ProjectileKind.Chakram)
            world.FixtureChakrams[0] = new Chakram { Mode = ChakramMode.Flying, X = x, Y = y,
                Vx = 4 * Scale, Energy = 6, Cleared = 1, IgnoreActor = -1 };
        else if (kind == ProjectileKind.Bullet)
            world.FixtureBullets[0] = new Bullet { OriginalOwner = BellEye, Owner = 0, Expires = world.ActionTick + 90,
                X = x, Y = y, Vx = 4 * Scale, LaunchSpeed = 4 * Scale };
        else
            world.FixtureArrows[0] = new Arrow { Mode = 1, Kind = kind, Cleared = 1, X = x, Y = y, Vx = 4 * Scale };
        Advance(world, 1);
        Assert.That(world.Actors[BellEye].Health, Is.EqualTo(2));
        Assert.That(world.BossVulnerable(BellEye), Is.True);
        Assert.That(world.BossRecovery(BellEye).Phase, Is.EqualTo(BellEyeRecoveryPhase.Exposed));
    }

    [Test]
    public void HighBelfryKeepsEarlierWavesAndFiresIncreasinglyOftenFromThePlatform()
    {
        var level = LevelFiles.List().Single(l => !l.PvP && l.Name == "world1-4");
        var model = new LevelEditor(level);
        Assert.That(model.BossWaves(), Is.EqualTo(new[] { 2 }));
        var trial = new BossPractice(level, new BossDraft(model.BossSettings) { Phase = 3 }, 2);
        var world = trial.World;
        Assert.That(world.Actors[trial.Slot].Y, Is.EqualTo(158 * Scale));
        var breaks = new List<int>();
        for (int i = 0; i < 400; i++)
        {
            trial.Update(0, step: true);
            var step = world.Boss(trial.Slot).Emitter;
            if (step.Step == BossStep.Recover && step.Start == world.ActionTick) breaks.Add(step.Duration);
        }
        Assert.That(breaks.Count, Is.GreaterThanOrEqualTo(3));
        Assert.That(breaks, Is.Ordered.Descending);
        Assert.That(breaks.Last(), Is.LessThan(breaks.First()));
        Assert.That(world.Stats.EnemyShots, Is.GreaterThanOrEqualTo(45));
        var expected = world.InitialSnapshot();
        trial.Seek(53);
        trial.Seek(400);
        Assert.That(world.InitialSnapshot(), Is.EqualTo(expected));
    }

    [Test]
    public void ThreeAimedShotsCanFinishTheCoreAndCreditTheArcher()
    {
        var world = new CoopWorld(GameplayConfiguration.Current with { StartBossPhase = 3 },
            solo: true, arena: BellRoom().Arena, playRun: true);
        Advance(world, WaveIntroTicks);
        for (int i = 0; i < 3; i++)
        {
            world.Step(CoopInput.Right | CoopInput.Shoot, 0);
            Advance(world, 9);
        }
        Assert.That(world.Boss(BellEye).Stage, Is.EqualTo(EncounterStage.Finishing));
        Assert.That(world.Results[0].Eliminations, Is.EqualTo(1));
        Advance(world, world.Tuning.Boss.FinaleTicks);
        Assert.That(world.Phase, Is.EqualTo(RunPhase.Victory));
    }
}
