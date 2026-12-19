using NUnit.Framework;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class ColossusTests
{
    [Test]
    public void IndestructibleHandsKeepDistinctWeaponResponses()
    {
        var w = Guardian();
        foreach (int hand in new[] { 1, 2 })
        {
            Assert.That(w.SurfaceResponse(hand, ProjectileKind.Spear), Is.EqualTo(ComponentResponse.Embed));
            Assert.That(w.SurfaceResponse(hand, ProjectileKind.Chakram), Is.EqualTo(ComponentResponse.Deflect));
        }
    }

    private static void ShootHead(CoopWorld w, int dx, int dy, int slot = 0)
    {
        w.FixtureArrows[slot] = new Arrow { Mode = 1, Owner = slot % w.PlayerCount, Cleared = 1,
            X = (210 + dx * 23) * Scale, Y = (70 + dy * 23) * Scale, Vx = -dx * 6 * Scale, Vy = -dy * 6 * Scale };
    }

    [TestCase(ProjectileKind.Arrow)]
    [TestCase(ProjectileKind.Spear)]
    [TestCase(ProjectileKind.Chakram)]
    public void AllEightAnglesCloseBeforeTheNextCycle(ProjectileKind kind)
    {
        var w = Guardian(players: 2, safe: true);
        (int x, int y)[] angles = [(23, 0), (16, 16), (0, 23), (-16, 16), (-23, 0), (-16, -16), (0, -23), (16, -16)];
        for (int i = 0; i < 8; i++)
        {
            var (dx, dy) = angles[i];
            int x = (210 + dx) * Scale, y = (70 + dy) * Scale;
            int vx = -dx * Scale / 4, vy = -dy * Scale / 4;
            if (kind == ProjectileKind.Chakram)
                w.FixtureChakrams[0] = new Chakram { Mode = ChakramMode.Flying, X = x, Y = y,
                    Vx = vx, Vy = vy, Energy = 6, Cleared = 1, IgnoreActor = -1 };
            else
                w.FixtureArrows[0] = new Arrow { Mode = 1, Cleared = 1, Kind = kind, X = x, Y = y, Vx = vx, Vy = vy };
            w.Step(0, 0, false);
            Assert.That(w.Parts[0].Armor, Is.EqualTo((2 << i) - 1), $"sector {i}");
        }
        var before = w.InitialSnapshot();
        void Reopen()
        {
            ShootHead(w, -1, 0);
            Advance(w, 23);
            Assert.That(w.Actors[BellEye].Health, Is.EqualTo(8));
            Assert.That(w.Parts[0].Armor, Is.EqualTo(255));
            Advance(w, 1);
            Assert.That(w.Parts[0].Armor, Is.Zero);
        }
        Reopen();
        w.Load(before);
        Reopen();
    }

    [Test]
    public void DistantShotsCannotHitTheHeadAcrossAnEmptyCorner()
    {
        var w = Guardian();
        int hp = w.Actors[BellEye].Health;
        w.FixtureArrows[0] = new Arrow { Mode = 1, Owner = 0, Cleared = 1,
            X = 5 * Scale, Y = 175 * Scale, Vx = 6 * Scale };
        w.Step(0, 0, false);
        Assert.That(w.Actors[BellEye].Health, Is.EqualTo(hp));
        Assert.That(w.Parts[0].Armor, Is.Zero);
    }

    [TestCase(ProjectileKind.Arrow)]
    [TestCase(ProjectileKind.Spear)]
    [TestCase(ProjectileKind.Chakram)]
    [TestCase(ProjectileKind.Bullet)]
    public void EveryWeaponRespectsTheSameArmor(ProjectileKind kind)
    {
        var w = Guardian();
        int hp = w.Actors[BellEye].Health;
        int x = 188 * Scale, y = 70 * Scale;
        void Fire()
        {
            if (kind == ProjectileKind.Chakram)
                w.FixtureChakrams[0] = new Chakram { Mode = ChakramMode.Flying, X = x, Y = y,
                    Vx = 4 * Scale, Energy = 6, Cleared = 1, IgnoreActor = -1 };
            else if (kind == ProjectileKind.Bullet)
                w.FixtureBullets[0] = new Bullet { OriginalOwner = BellEye, Owner = 0, Expires = w.ActionTick + 90,
                    X = x, Y = y, Vx = 4 * Scale, LaunchSpeed = 4 * Scale };
            else
                w.FixtureArrows[0] = new Arrow { Mode = 1, Kind = kind, Cleared = 1, X = x, Y = y, Vx = 4 * Scale };
            w.Step(0, 0, false);
        }
        Fire();
        Assert.That(w.HeadArmored(BellEye, 4), Is.True);
        Fire();
        Assert.That(w.Actors[BellEye].Health, Is.EqualTo(hp - 1));
        Assert.That(w.Sounds.HasFlag(WorldSound.Shield), Is.True);
    }

    [Test]
    public void ArmorIsLocalImmediateAndPersistsAcrossPhaseChanges()
    {
        var w = Guardian(players: 2);
        int hp = w.Actors[BellEye].Health;
        ShootHead(w, -1, 0);
        w.Step(0, 0, seeking: false);
        Assert.That(w.HeadArmored(BellEye, 4), Is.True);
        Assert.That(w.HeadArmored(BellEye, 0), Is.False);
        var state = w.InitialSnapshot();
        void Crossfire()
        {
            ShootHead(w, -1, 0);
            ShootHead(w, 1, 0, 1);
            w.Step(0, 0, seeking: false);
        }
        Crossfire();
        Assert.That(w.Actors[BellEye].Health, Is.EqualTo(hp - 2));
        var after = w.InitialSnapshot();
        w.Load(state);
        Crossfire();
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
        ShootHead(w, 0, 1);
        w.Step(0, 0, seeking: false);
        ShootHead(w, 0, -1);
        w.Step(0, 0, seeking: false);
        Assert.That(w.HeadArmored(BellEye, 4), Is.True);
        Assert.That(w.Actors[BellEye].Health, Is.EqualTo(hp - 4));
    }
}
