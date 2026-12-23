using NUnit.Framework;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class CollectorTests
{
    [Test]
    public void EmptyLanternDoesNotCreateAttacksOrStealLooseWeapons()
    {
        var w = Room(phase: 3);
        w.FixtureArrows[0] = new Arrow { Mode = 2, X = 60 * Scale, Y = 199 * Scale, Cleared = 1 };
        Advance(w, 800);
        Assert.That(w.Boss(Id).Emitter.Step, Is.EqualTo(BossStep.Idle));
        Assert.That(w.Boss(Id).Counter, Is.Zero);
        Assert.That(w.Arrows[0].Mode, Is.EqualTo(2));
        Assert.That(w.Stats.EnemyShots, Is.Zero);
        Assert.That(w.Sockets.ToArray().Any(s => s.Occupied), Is.False);
    }

    [Test]
    public void ClosingTimeIsFixedAndOnlyTheFinalReleaseExposesTheCore()
    {
        var w = Room(3, spears: 2, phase: 2);
        Fire(w);
        Advance(w);
        var intake = w.Boss(Id).Emitter;
        Advance(w, intake.Duration - 2);
        Fire(w, 1, 1, ProjectileKind.Spear);
        Advance(w);
        Assert.That(w.Boss(Id).Emitter, Is.EqualTo(intake));
        Advance(w);
        Fire(w, 2, 2);
        Advance(w);
        Assert.That(w.Boss(Id).VolleySize, Is.EqualTo(2));
        Assert.That(w.Sockets[2].Occupied, Is.False);
        Advance(w, w.Sockets[0].Release - w.ActionTick);
        Assert.That(w.Stats.EnemyShots, Is.EqualTo(1));
        Assert.That(w.BossVulnerable(Id), Is.False);
        var second = w.Sockets[1];
        Assert.That(second.Release - w.ActionTick, Is.GreaterThanOrEqualTo(36));
        Advance(w, second.Release - w.ActionTick);
        Assert.That(w.Stats.EnemyShots, Is.EqualTo(2));
        var recoil = w.Boss(Id);
        Assert.That(recoil.Counter, Is.EqualTo(2));
        Assert.That(recoil.CoreHitLimit, Is.EqualTo(1));
        Assert.That(recoil.Emitter.Duration, Is.EqualTo(76));
        Assert.That(recoil.Overloaded, Is.False);
        int health = w.Actors[Id].Health;
        Fire(w, 4);
        Fire(w, 5, 2);
        Advance(w);
        Assert.That(w.Actors[Id].Health, Is.EqualTo(health - 1));
        Assert.That(w.BossVulnerable(Id), Is.False);
        Advance(w);
        Fire(w, 6);
        Advance(w);
        Advance(w, w.Sockets[0].Release - w.ActionTick);
        var overload = w.Boss(Id);
        Assert.That(overload.Counter, Is.Zero);
        Assert.That(overload.Overloaded, Is.True);
        Assert.That(overload.CoreHitLimit, Is.EqualTo(4));
        Assert.That(overload.Emitter.Duration, Is.EqualTo(w.Tuning.Boss.Trio.Recovery + 45));
    }

    [TestCase(CollectorShot.Crossfire, ProjectileKind.Arrow)]
    [TestCase(CollectorShot.Wrapped, ProjectileKind.Spear)]
    [TestCase(CollectorShot.Bank, ProjectileKind.Chakram)]
    [TestCase(CollectorShot.Delayed, ProjectileKind.Spear)]
    [TestCase(CollectorShot.Moving, ProjectileKind.Arrow)]
    [TestCase(CollectorShot.Direct, ProjectileKind.Arrow)]
    public void FrozenReturnSurvivesSeeksAndTargetMovement(CollectorShot style, ProjectileKind kind)
    {
        var c = new CollectorSettings { Exchange = new() { Arsenal = new() { First = style } } };
        var w = Room(2, spears: kind == ProjectileKind.Spear ? 1 : 0, rings: kind == ProjectileKind.Chakram ? 1 : 0,
            phase: 2, settings: c);
        w.FixtureActors[0].X = 170 * Scale;
        Fire(w, kind: kind);
        Advance(w);
        Advance(w, w.Boss(Id).Emitter.Duration);
        var locked = w.Boss(Id);
        var shot = w.Sockets[0];
        Assert.That(locked.ReturnStyle, Is.EqualTo(style));
        Assert.That(shot.Target, Is.EqualTo(style == CollectorShot.Crossfire ? 2 : 1));
        Assert.That(shot.Release - w.ActionTick, Is.EqualTo(c.WarningTicks +
            (kind == ProjectileKind.Spear ? c.SpearWindup : 0) + (style == CollectorShot.Delayed ? 16 : 0)));
        if (style == CollectorShot.Wrapped) Assert.That(locked.LockX, Is.GreaterThan(Width * Scale / 2));
        if (style == CollectorShot.Bank) Assert.That(locked.LockY + w.Chakrams[0].Y, Is.InRange(190 * Scale, 200 * Scale));
        var snapshot = w.InitialSnapshot();
        void Replay()
        {
            w.FixtureActors[shot.Target - 1].X = 320 * Scale;
            Advance(w, shot.Release - w.ActionTick);
            Assert.That(w.BossVulnerable(Id), Is.True);
            var expected = w.CollectorAim(locked, kind, 1);
            var velocity = kind == ProjectileKind.Chakram
                ? (w.Chakrams[0].Vx, w.Chakrams[0].Vy) : (w.Arrows[0].Vx, w.Arrows[0].Vy);
            Assert.That(velocity, Is.EqualTo((expected.X, expected.Y)));
            if (style == CollectorShot.Bank)
            {
                Advance(w, 32);
                Assert.That(w.Chakrams[0].Vy, Is.Negative);
            }
        }
        Replay();
        var after = w.InitialSnapshot();
        w.Load(snapshot);
        Replay();
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }

    [Test]
    public void CrossfireReturnsToTheShooterIfTheTeammateIsUnavailable()
    {
        var w = Room(2, phase: 2, settings: new()
        {
            Exchange = new() { Arsenal = new() { First = CollectorShot.Crossfire } }
        });
        Fire(w);
        Advance(w);
        w.FixtureActors[1].Respawn = int.MaxValue;
        Advance(w, w.Boss(Id).Emitter.Duration);
        Assert.That(w.Sockets[0].Target, Is.EqualTo(1));
        Assert.That(w.Boss(Id).ReturnStyle, Is.EqualTo(CollectorShot.Direct));
    }

    [Test]
    public void SurvivorAssistanceCanBeDisabled()
    {
        var w = Room(4, settings: new() { Exchange = new() { AssistSurvivors = false } });
        for (int i = 1; i < w.PlayerCount; i++) w.FixtureActors[i].Respawn = int.MaxValue;
        Assert.That(w.CollectorThreshold(Id), Is.EqualTo(4));
        Fire(w);
        Advance(w);
        Assert.That(w.CollectorThreshold(Id), Is.EqualTo(4));
    }

    [TestCase(1, 2)]
    [TestCase(2, 3)]
    [TestCase(3, 3)]
    [TestCase(4, 4)]
    public void ChargeScalesOncePerVolley(int players, int threshold)
    {
        var w = Room(players);
        Assert.That(w.CollectorThreshold(Id), Is.EqualTo(threshold));
        Fire(w);
        Advance(w);
        for (int slot = 1; slot < players; slot++) w.FixtureActors[slot].Respawn = int.MaxValue;
        Advance(w);
        Assert.That(w.CollectorThreshold(Id), Is.EqualTo(threshold));
        Advance(w, w.Sockets[0].Release - w.ActionTick + 65);
        Assert.That(w.CollectorThreshold(Id), Is.EqualTo(2));
        Fire(w, 1);
        Advance(w);
        for (int slot = 1; slot < players; slot++) w.FixtureActors[slot].Respawn = 0;
        Advance(w, w.Sockets[0].Release - w.ActionTick);
        Assert.That(w.Boss(Id).Overloaded, Is.True);
    }

    [TestCase(ProjectileKind.Spear)]
    [TestCase(ProjectileKind.Arrow)]
    [TestCase(ProjectileKind.Chakram)]
    public void CoreReturnsTheSameWeaponTowardItsUserWithoutAnotherCapture(ProjectileKind kind)
    {
        bool ring = kind == ProjectileKind.Chakram;
        var w = Room(spears: kind == ProjectileKind.Spear ? 1 : 0, rings: ring ? 1 : 0);
        w.FixtureCollectorPreview(Id, StoragePreview.Exposed);
        w.FixtureActors[0].Ammo = 0;
        w.FixtureActors[0].X = 234 * Scale;
        Fire(w, kind: kind);
        Advance(w);
        Assert.That(w.Weapon(ring ? ArrowCapacity : 0).Phase, Is.EqualTo(ring ? WeaponPhase.Exhausted : WeaponPhase.Ejected));
        Assert.That(ring ? w.Chakrams[0].Vx : w.Arrows[0].Vx, Is.Positive);
        Assert.That(ring ? w.Chakrams[0].Vy : w.Arrows[0].Vy, Is.Positive);
        Advance(w, 100);
        Assert.That(w.Stats.EnemyShots, Is.Zero);
        Assert.That(w.Boss(Id).Counter, Is.Zero);
        Assert.That(ring ? w.HeldChakrams(0) : w.Actors[0].Ammo, Is.EqualTo(1));
    }
}
