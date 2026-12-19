using NUnit.Framework;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class CollectorTests
{
    [TestCase(ProjectileKind.Arrow)]
    [TestCase(ProjectileKind.Spear)]
    [TestCase(ProjectileKind.Chakram)]
    public void StolenWeaponFollowsTheCommittedLockWithoutCloning(ProjectileKind kind)
    {
        var w = Room(rings: kind == ProjectileKind.Chakram ? 1 : 0, spears: kind == ProjectileKind.Spear ? 1 : 0);
        w.FixtureActors[0].X = 244 * Scale;
        Fire(w, kind: kind);
        Advance(w);
        int key = w.Sockets[0].Weapon - 1;
        int delay = w.Sockets[0].Release - w.ActionTick;
        Advance(w, delay - 1);
        Assert.That(w.Sockets[0].Target, Is.EqualTo(1));
        var before = w.InitialSnapshot();
        w.FixtureActors[0].X = 90 * Scale;
        Advance(w);
        Assert.That(w.Sockets[0].Occupied, Is.False);
        Assert.That(w.Stats.EnemyShots, Is.EqualTo(1));
        var info = w.Weapon(key);
        Assert.That((info.Source, info.Controller, info.Launcher, info.Possessor), Is.EqualTo((0, Id, Id, -1)));
        Assert.That(kind == ProjectileKind.Chakram ? w.Chakrams[0].Vx : w.Arrows[0].Vx, Is.Positive);
        var after = w.InitialSnapshot();
        w.Load(before);
        w.FixtureActors[0].X = 90 * Scale;
        Advance(w);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }

    [Test]
    public void PerfectBlockOnReleaseIsANormalPlayerShot()
    {
        var w = Room(spears: 1);
        w.FixtureActors[0].Ammo = 0;
        Fire(w, kind: ProjectileKind.Spear);
        Advance(w);
        Advance(w, w.Sockets[0].Release - w.ActionTick - 1);
        var pos = w.WeaponPosition(0);
        w.FixtureActors[0].X = pos.X;
        w.FixtureActors[0].Y = pos.Y + 20 * Scale;
        var state = w.InitialSnapshot();
        void Reflect()
        {
            w.Step(CoopInput.Up | CoopInput.Shoot, 0, false);
            Assert.That(w.Sounds.HasFlag(WorldSound.PerfectBlock), Is.True);
            Assert.That(w.Weapon(0).Controller, Is.Zero);
            Assert.That(w.Weapon(0).Source, Is.Zero);
            Assert.That(w.Boss(Id).Counter, Is.EqualTo(1));
        }
        Reflect();
        var after = w.InitialSnapshot();
        w.Load(state);
        Reflect();
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }
}
