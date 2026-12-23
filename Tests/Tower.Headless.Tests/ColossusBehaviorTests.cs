using NUnit.Framework;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class ColossusTests
{
    [Test]
    public void SequenceCommitsAndResimulatesEveryStroke()
    {
        var w = Guardian(safe: true);
        var seen = new HashSet<HandAttack>();
        var steps = new HashSet<PartStep>();
        for (int i = 0; i < 2200; i++)
        {
            if (i % 29 == 0)
            {
                var before = w.InitialSnapshot();
                w.Step(0, 0);
                var after = w.InitialSnapshot();
                w.Load(before);
                w.Step(0, 0);
                Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
            }
            else w.Step(0, 0);
            foreach (var p in w.Parts)
                if (p.IsHand && p.Step != PartStep.Idle)
                {
                    seen.Add(p.Attack);
                    steps.Add(p.Step);
                }
            Assert.That(w.PartRect(1).Right <= w.PartRect(2).Left || w.PartRect(1).Bottom <= w.PartRect(2).Top ||
                w.PartRect(2).Bottom <= w.PartRect(1).Top || w.PartRect(2).Right <= w.PartRect(1).Left, Is.True);
        }
        Assert.That(seen, Is.EquivalentTo(new[] { HandAttack.Hammer, HandAttack.Sweep, HandAttack.Alternating, HandAttack.Clap }));
        Assert.That(steps, Does.Contain(PartStep.Sweep));
        Assert.That(steps, Does.Contain(PartStep.Clap));
        Assert.That(w.Stats.Hits, Is.Zero);
    }

    [Test]
    public void DefeatRemovesAttachmentsAndRetryRebuildsBothHands()
    {
        var w = Guardian();
        w.FixtureActors[0].Respawn = int.MaxValue;
        w.FixtureArrows[0] = new Arrow { Mode = 2, SupportTile = ArenaDefinition.DynamicCapacity + 3 };
        var before = w.InitialSnapshot();
        void LoseAndRetry()
        {
            w.Step(0, 0);
            Assert.That(w.Phase, Is.EqualTo(RunPhase.Defeat));
            Assert.That(w.Parts.Length, Is.Zero);
            Assert.That(w.Arrows[0].SupportTile, Is.Zero);
            w.Step(RetryRun, 0);
            Advance(w, WaveIntroTicks);
            Assert.That(w.Parts.Length, Is.EqualTo(3));
            Assert.That(w.Parts[0].Armor, Is.Zero);
        }
        LoseAndRetry();
        var expected = w.InitialSnapshot();
        w.Load(before);
        LoseAndRetry();
        Assert.That(w.InitialSnapshot(), Is.EqualTo(expected));
    }

    [Test]
    public void FourPlayerMixedLoadoutReplaysFromAnActiveAttack()
    {
        var room = Session.Tools.LevelEditor.NewBossLevel("world1", "world1-5", BossMode.Colossus);
        var w = new CoopWorld(Session.Configuration.GameplayConfiguration.Current, arena: room.Arena,
            playerCount: 4, playRun: true, peltastMask: 2, chakramMask: 4);
        Advance(w, WaveIntroTicks + 12);
        Assert.That(w.Actors[BellEye].Health, Is.EqualTo(w.Tuning.Boss.Squad.Health));
        var start = w.InitialSnapshot();
        void Fight()
        {
            var input = new CoopInput[4];
            for (int tick = 0; tick < 960; tick++)
            {
                for (int player = 0; player < input.Length; player++)
                {
                    int age = tick + 13 * player;
                    input[player] = (age % 180 < 90 ? CoopInput.Right : CoopInput.Left) |
                        (age % 67 < 6 ? CoopInput.Jump : 0) |
                        (age % 55 < 8 ? CoopInput.Shoot | CoopInput.Up : 0) |
                        (age % 111 == 50 ? CoopInput.Dodge : 0);
                }
                w.Step(input);
            }
            Assert.That(w.Stats.Shots, Is.Positive);
            Assert.That(w.Boss(BellEye).AttackNumber, Is.GreaterThanOrEqualTo(3));
        }
        Fight();
        var expected = w.InitialSnapshot();
        w.Load(start);
        Fight();
        Assert.That(w.InitialSnapshot(), Is.EqualTo(expected));
    }

    [Test]
    public void VictoryClearsHandAttachmentsAndRetryStartsBare()
    {
        var w = Guardian();
        int id = BellEye;
        w.FixtureActors[id].Health = 1;
        w.FixtureArrows[1] = new Arrow { Mode = 2, Owner = 0, SupportTile = ArenaDefinition.DynamicCapacity + 2 };
        ShootHead(w, 0, 1);
        w.Step(0, 0, false);
        Assert.That(w.Parts.Length, Is.Zero);
        Assert.That(w.Arrows[1].SupportTile, Is.Zero);
        Assert.That(w.Boss(id).Stage, Is.EqualTo(EncounterStage.Finishing));
        Advance(w, w.Tuning.Boss.FinaleTicks);
        Assert.That(w.Phase, Is.EqualTo(RunPhase.Victory));
        w.Step(RetryRun, 0);
        Advance(w, WaveIntroTicks);
        Assert.That(w.Parts.Length, Is.EqualTo(3));
        Assert.That(w.Parts[0].Armor, Is.Zero);
    }
}
