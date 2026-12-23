using NUnit.Framework;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class CollectorTests
{
    [TestCase(true)]
    [TestCase(false)]
    public void TwoPlayersReachTheThresholdTogether(bool legacy)
    {
        var w = Room(2, phase: 2, settings: new() { Overload = 1 }, legacy: legacy);
        Fire(w);
        Advance(w);
        Assert.That(w.BossRecovery(Id).Phase, Is.EqualTo(BellEyeRecoveryPhase.Armored));
        Fire(w, 1, 1);
        Fire(w, 2);
        var before = w.InitialSnapshot();
        int hp = w.Actors[Id].Health;
        Advance(w);
        if (!legacy)
        {
            Assert.That(w.Boss(Id).Counter, Is.EqualTo(2));
            Assert.That(w.BossVulnerable(Id), Is.False);
            Assert.That(w.Weapon(1).Phase, Is.EqualTo(WeaponPhase.Stored));
        }
        var threshold = w.InitialSnapshot();
        if (!legacy) Advance(w, w.Sockets[1].Release - w.ActionTick);
        Assert.That(w.Boss(Id).Counter, Is.Zero);
        Assert.That(w.Boss(Id).Emitter.Step, Is.EqualTo(BossStep.Recover));
        Assert.That(w.BossRecovery(Id).Phase, Is.EqualTo(BellEyeRecoveryPhase.Exposed));
        Assert.That(w.Actors[Id].Health, Is.EqualTo(hp));
        if (legacy)
        {
            Assert.That(w.Weapon(1).Phase, Is.EqualTo(WeaponPhase.Ejected));
            Assert.That(w.Weapon(2).Phase, Is.EqualTo(WeaponPhase.InFlight));
        }
        else Assert.That(w.Stats.EnemyShots, Is.EqualTo(2));
        Assert.That(w.Sockets.ToArray().Any(s => s.Occupied), Is.False);
        var after = w.InitialSnapshot();
        w.Load(before);
        Advance(w);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(threshold));
        if (!legacy) Advance(w, w.Sockets[1].Release - w.ActionTick);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ReflectedSpearResolvesAgainstTheCurrentLanternState(bool legacy)
    {
        var w = Room(spears: 1, settings: new() { Overload = 3 }, legacy: legacy);
        w.FixtureActors[0].Ammo = 0;
        w.FixtureActors[0].X = 188 * Scale;
        Fire(w, kind: ProjectileKind.Spear);
        Advance(w);
        Advance(w, w.Sockets[0].Release - w.ActionTick);
        for (int i = 0; i < 18 && w.Arrows[0].Y < 177 * Scale; i++) Advance(w);
        var state = w.InitialSnapshot();
        void Block()
        {
            bool reflected = false;
            for (int i = 0; i < 8 && !reflected; i++)
            {
                w.Step(CoopInput.Up | CoopInput.Shoot, 0, false);
                reflected = w.Sounds.HasFlag(WorldSound.PerfectBlock);
            }
            Assert.That(reflected, Is.True);
            Assert.That(w.Boss(Id).Counter, Is.EqualTo(1));
            Assert.That(w.Weapon(0).Controller, Is.Zero);
            Advance(w, 20);
            Assert.That(w.Boss(Id).Counter, Is.EqualTo(legacy ? 2 : 1));
            Assert.That(w.Weapon(0).Possessor, Is.EqualTo(legacy ? Id : -1));
            Assert.That(w.Stats.Hits, Is.EqualTo(legacy ? 0 : 1));
        }
        Block();
        var after = w.InitialSnapshot();
        w.Load(state);
        Block();
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }

    [Test]
    public void RevivingTheShooterCannotReplaceTheirStolenSpear()
    {
        var w = Room(2, spears: 2, safe: false, reserves: 1, settings: new() { RecoveryTicks = 600 });
        void KillShooter()
        {
            int x = w.Actors[1].X / Scale;
            w.AddHazard(new(x - 6, 189, 12, 11), 0, 2, 0);
            Advance(w);
            Assert.That(w.IsTangible(1), Is.False);
        }
        KillShooter();
        Advance(w, 151);
        w.FixtureActors[1].Ammo = 0;
        Fire(w, 0, 1, ProjectileKind.Spear);
        Advance(w);
        KillShooter();
        Assert.That(w.Sockets[0].Occupied, Is.True);
        int recovery = w.Sockets[0].Deadline + w.Tuning.Boss.Collector.RecoveryTicks;
        w.FixtureActors[0].ProtectedUntil = w.ActionTick + 200;
        Advance(w, 240);
        var corpse = w.Corpses.ToArray().Single(c => c.Phase != CorpsePhase.None && c.Target == 1);
        w.FixtureActors[0].X = corpse.X - 10 * Scale;
        var before = w.InitialSnapshot();
        void Revive()
        {
            for (int i = 0; i < 100 && w.Downed(1); i++) w.Step(Give, 0, false);
            Assert.That(w.Revives(0), Is.EqualTo(1));
            Assert.That(w.Actors[1].Ammo, Is.Zero);
            Assert.That(w.Arrows.ToArray().Count(a => a.Mode != 0), Is.EqualTo(1));
            Advance(w, recovery - w.ActionTick + 10);
            Assert.That(w.Actors[1].Ammo, Is.EqualTo(1));
            Assert.That(w.Arrows.ToArray().Any(a => a.Mode != 0), Is.False);
        }
        Revive();
        var after = w.InitialSnapshot();
        w.Load(before);
        Revive();
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }

    [Test]
    public void AFailedAttemptCannotLeakAWeaponOrHazardIntoARetry()
    {
        var w = Room(rings: 1, safe: false, reserves: 0);
        Fire(w, kind: ProjectileKind.Chakram);
        Advance(w);
        Assert.That(w.Sockets[0].Occupied, Is.True);
        w.AddHazard(new(202, 190, 16, 10), 0, 90, 3);
        Advance(w);
        Assert.That(w.Phase, Is.EqualTo(RunPhase.Defeat));
        Assert.That(w.Sockets[0].Occupied, Is.False);
        Assert.That(w.Chakrams[0].Mode, Is.EqualTo(ChakramMode.Exhausted));
        var failure = w.InitialSnapshot();
        void Retry()
        {
            w.Step(RetryRun, 0);
            Advance(w, WaveIntroTicks);
            Assert.That(w.HeldChakrams(0), Is.EqualTo(1));
            Assert.That(w.Boss(Id).Counter, Is.Zero);
            Assert.That(w.Stats.EnemyShots, Is.Zero);
            Assert.That(w.Hazards.ToArray().Any(h => h.Remove != 0), Is.False);
        }
        Retry();
        var after = w.InitialSnapshot();
        w.Load(failure);
        Retry();
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }

    [Test]
    public void CatchImmediatelyBeforeCorrectionDoesNotDuplicateASpear()
    {
        var w = Room(spears: 1);
        w.FixtureActors[0].Ammo = 0;
        Fire(w, kind: ProjectileKind.Spear);
        Advance(w);
        Advance(w, w.Sockets[0].Release - w.ActionTick);
        var shot = w.Arrows[0];
        w.FixtureActors[0].X = shot.X;
        w.FixtureActors[0].Y = shot.Y + 12 * Scale;
        var state = w.InitialSnapshot();

        void Catch()
        {
            w.Step(CoopInput.Up | CoopInput.Dodge, 0, false);
            Assert.That(w.Stats.Catches, Is.EqualTo(1));
            Assert.That(w.Weapon(0).Phase, Is.EqualTo(WeaponPhase.Empty));
            Assert.That(w.Actors[0].Ammo, Is.EqualTo(1));
        }

        Catch();
        var predicted = w.InitialSnapshot();
        w.Load(state);
        Advance(w);
        Assert.That(w.Stats.Catches, Is.Zero);
        Assert.That(w.Actors[0].Ammo, Is.Zero);
        w.Load(state);
        Catch();
        Assert.That(w.InitialSnapshot(), Is.EqualTo(predicted));
    }

    [Test]
    public void DefeatWhileLoadedRetiresLanternAndEjectsEveryWeapon()
    {
        var w = Room(4, spears: 2, rings: 4, phase: 3);
        w.FixtureCollectorPreview(Id, StoragePreview.Mixed);
        Assert.That(w.Sockets.ToArray().Count(s => s.Occupied), Is.EqualTo(4));
        // Force a final opening with storage still populated to exercise teardown
        // independently of the normal overload ejection.
        w.FixtureBosses[Id - PlayerCapacity].Emitter.Begin(BossStep.Recover, w.ActionTick, 20);
        w.FixtureActors[Id].Health = 1;
        Fire(w, 6);
        Advance(w);
        Assert.That(w.Sockets.ToArray().Any(s => s.Occupied), Is.False);
        Assert.That(w.Parts.Length, Is.Zero);
        Assert.That(w.Weapon(ArrowCapacity + 2).Phase, Is.EqualTo(WeaponPhase.Exhausted));
        foreach (int slot in new[] { 0, 1, 3 })
            Assert.That(w.Weapon(slot).Phase, Is.EqualTo(WeaponPhase.Ejected));
    }
}
