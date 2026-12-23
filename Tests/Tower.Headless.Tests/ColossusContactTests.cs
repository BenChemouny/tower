using NUnit.Framework;
using Tower.Session.Playback;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class ColossusTests
{
    [Test]
    public void PreviousCathedralClearKeepsItsOriginalContactsAndCanSeek()
    {
        var replay = new PracticeReplay.Playback(File.ReadAllBytes(Path.Combine(
            TestContext.CurrentContext.TestDirectory, "Baseline", "colossus-v70.replay")));
        replay.Seek(520);
        replay.Seek(190);
        while (replay.Advance()) { }
        Assert.That(replay.World.Stats.Stomps, Is.Zero);
        Assert.That(replay.World.Phase, Is.EqualTo(RunPhase.Victory));
    }

    private static void DropOnHead(CoopWorld w, int offset, int player = 0)
    {
        ref var feet = ref w.FixtureActors[player];
        feet.X = (210 + offset) * Scale;
        feet.Y = 49 * Scale;
        feet.Vy = 3 * Scale;
    }

    [TestCase(-16, 5)]
    [TestCase(0, 6)]
    [TestCase(16, 7)]
    public void StompUsesTheUpperArcAndBouncesOnAnExistingPlate(int offset, int sector)
    {
        var w = Guardian();
        int hp = w.Actors[BellEye].Health;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            DropOnHead(w, offset);
            for (int i = 0; i < 5 && w.Stats.Stomps == attempt; i++) w.Step(0, 0);
            Assert.That(w.Stats.Stomps, Is.EqualTo(attempt + 1));
            Assert.That(w.Actors[0].Vy, Is.EqualTo(-w.Tuning.Player.StompBounceSpeed));
            Assert.That(w.Actors[BellEye].Health, Is.EqualTo(hp - 1));
            Assert.That(w.Parts[0].Armor, Is.EqualTo(1 << sector));
            Assert.That(w.Sounds.HasFlag(attempt == 0 ? WorldSound.Hit : WorldSound.Shield), Is.True);
        }
    }

    [Test]
    public void TwoStompsOnOneSectorBounceBothPlayersAndDealOneHitAcrossRestore()
    {
        var w = Guardian(players: 2);
        DropOnHead(w, 0);
        DropOnHead(w, 0, player: 1);
        var before = w.InitialSnapshot();
        w.Step(0, 0);
        Assert.That(w.Stats.Stomps, Is.EqualTo(2));
        Assert.That(w.Stats.Hits, Is.EqualTo(1));
        Assert.That(w.Actors[0].Vy, Is.Negative);
        Assert.That(w.Actors[1].Vy, Is.EqualTo(w.Actors[0].Vy));
        var after = w.InitialSnapshot();
        w.Load(before);
        w.Step(0, 0);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }

    [Test]
    public void StompCanFinishTheSealAndCreditThePlayer()
    {
        var w = Guardian();
        w.FixtureActors[BellEye].Health = 1;
        w.FixtureParts[0].Armor = 255 ^ (1 << 6);
        DropOnHead(w, 0);
        w.Step(0, 0);
        Assert.That(w.Results[0].Eliminations, Is.EqualTo(1));
        Assert.That(w.Boss(BellEye).Stage, Is.EqualTo(EncounterStage.Finishing));
        Assert.That(w.Actors[0].Vy, Is.Negative);
    }

    [TestCase(0, 53, -3)] // Rising through the crown.
    [TestCase(23, 49, 3)] // Empty corner of the bounding box.
    [TestCase(0, 72, 3)]  // Already inside the passable body.
    public void OnlyLandingFromAboveCountsAsAStomp(int offset, int y, int speed)
    {
        var w = Guardian();
        DropOnHead(w, offset);
        w.FixtureActors[0].Y = y * Scale;
        w.FixtureActors[0].Vy = speed * Scale;
        Advance(w, 3);
        Assert.That(w.Stats.Stomps, Is.Zero);
        Assert.That(w.Parts[0].Armor, Is.Zero);
    }

    [Test, Combinatorial]
    public void ReboundLeavesTheCrownOnceAndCanBeRecoveredAfterRestore(
        [Values(ProjectileKind.Arrow, ProjectileKind.Spear)] ProjectileKind kind, [Values] bool plated)
    {
        var room = Guardian(safe: true);
        var w = new CoopWorld(room.Tuning, arena: room.Arena, playerCount: 1, playRun: true,
            peltastMask: kind == ProjectileKind.Spear ? 1 : 0);
        Advance(w, WaveIntroTicks);
        if (plated) w.FixtureParts[0].Armor = 1 << 6;
        var hp = w.Actors[BellEye].Health;
        ShootHead(w, 0, -1);
        w.FixtureArrows[0].Kind = kind;
        w.Step(0, 0, false);
        Assert.That(w.Sounds.HasFlag(plated ? WorldSound.Shield : WorldSound.Hit), Is.True);
        Assert.That(w.Actors[BellEye].Health, Is.EqualTo(plated ? hp : hp - 1));
        Assert.That(w.Arrows[0].Vx, Is.Not.Zero);
        Advance(w, 8);
        Assert.That(w.Arrows[0].Mode, Is.EqualTo(1));
        Assert.That(w.Arrows[0].HitMask & (1 << BellEye), Is.Not.Zero);
        var airborne = w.InitialSnapshot();

        void Recover()
        {
            for (int i = 0; i < 150 && w.Arrows[0].Mode == 1; i++)
            {
                w.Step(0, 0);
                foreach (var impact in w.Impacts)
                    if (impact.Target == BellEye && impact.Kind is ImpactKind.Shield or ImpactKind.EnemyHurt)
                        Assert.Fail($"The shot returned to the head on tick {w.Tick}.");
            }
            Assert.That(w.Arrows[0].Mode, Is.EqualTo(2));
            Assert.That(w.Parts[0].Armor, Is.EqualTo(1 << 6));
            w.FixtureActors[0].X = w.Arrows[0].X;
            w.FixtureActors[0].Y = 200 * Scale;
            w.FixtureActors[0].Ammo = 0;
            Advance(w, 14);
            Assert.That(w.Actors[0].Ammo, Is.EqualTo(1));
            Assert.That(w.Arrows[0].Mode, Is.Zero);
        }
        Recover();
        var after = w.InitialSnapshot();
        w.Load(airborne);
        Recover();
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }
}
