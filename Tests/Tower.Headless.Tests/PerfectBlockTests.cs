using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed class PerfectBlockTests
{
    private static readonly ArenaDefinition Arena = new([
        new(ArenaPieceKind.Player1Spawn, 100, 180, 1, 1),
        new(ArenaPieceKind.Player2Spawn, 180, 180, 1, 1),
        new(ArenaPieceKind.SolidBlock, 0, 180, 420, 60)
    ], wavesEnabled: false);

    private static CoopWorld World(PerfectBlockTuning settings = null, int mask = 1)
    {
        var tuning = GameplayConfiguration.Current;
        if (settings != null)
            tuning = tuning with { Peltast = tuning.Peltast with { PerfectBlock = settings } };
        return new(tuning, arena: Arena, peltastMask: mask);
    }

    private static Bullet Incoming(int tick = 0) => new()
    {
        Owner = FirstFlyer, OriginalOwner = FirstFlyer, LaunchSpeed = 620,
        X = 112 * Scale, Y = 171 * Scale, Vx = -620, Born = tick, Expires = tick + 90
    };

    [TestCase(1, 6, true)]
    [TestCase(6, 6, true)]
    [TestCase(7, 6, false)]
    [TestCase(3, 2, false)]
    [TestCase(1, 0, false)]
    public void ContactUsesActualGuardAge(int frame, int window, bool perfect)
    {
        var world = World(new() { WindowTicks = window });
        for (int i = 1; i < frame; i++) world.Step(Shoot | Right, 0);
        world.FixtureBullets[0] = Incoming();
        world.Step(Shoot | Right, 0);
        Assert.That(world.Sounds.HasFlag(WorldSound.PerfectBlock), Is.EqualTo(perfect));
        Assert.That(world.Bullets[0].Reflected, Is.EqualTo(perfect));
        Assert.That(world.Bullets[0].Expires, Is.EqualTo(perfect ? world.ActionTick + 90 : 0));
        Assert.That(world.Stats.Hits, Is.Zero);
    }

    [Test]
    public void CooldownSurvivesSwitchingButtonsTurningAndRollback()
    {
        var world = World();
        world.FixtureActors[0].Ammo = 0;
        for (int i = 0; i < 6; i++) world.Step(Shoot | Left, 0);
        world.Step(ShootAlt | Right, 0);
        Assert.That(world.PerfectBlockActive(0), Is.False);
        world.Step(0, 0);
        var copy = World();
        copy.Load(world.InitialSnapshot());
        foreach (var sim in new[] { world, copy })
        {
            sim.Step(ShootAlt | Right, 0);
            Assert.That(sim.PerfectBlockActive(0), Is.False);
            while (sim.ActionTick < 26) sim.Step(0, 0);
            sim.Step(Shoot | Right, 0);
            Assert.That(sim.PerfectBlockActive(0), Is.True);
        }
        Assert.That(copy.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void WindowCanReturnMultipleShotsAndRearmOnSuccess(bool multiple)
    {
        var world = World(new() { ReflectMultipleProjectiles = multiple });
        world.FixtureActors[0].Ammo = 0;
        world.FixtureBullets[0] = world.FixtureBullets[1] = Incoming();
        world.Step(Shoot | Right, 0);
        Assert.That(world.Bullets[0].Vx, Is.EqualTo(620));
        Assert.That(world.Bullets[1].Reflected, Is.EqualTo(multiple));
        world.Step(0, 0);
        world.Step(ShootAlt | Up, 0);
        Assert.That(world.PerfectBlockActive(0), Is.True);
    }

    [Test]
    public void ReturningAnEyeBulletTwiceKeepsItsSourceAndUsesBaseSpeed()
    {
        var arena = new ArenaDefinition([
            new(ArenaPieceKind.Player1Spawn, 100, 180, 1, 1),
            new(ArenaPieceKind.Player2Spawn, 140, 180, 1, 1),
            new(ArenaPieceKind.SolidBlock, 0, 180, 420, 60)
        ], wavesEnabled: false, pvp: true);
        var tuning = GameplayConfiguration.Current;
        tuning = tuning with { Peltast = tuning.Peltast with { PerfectBlock = new() { ReflectionSpeedPercent = 150 } } };
        var world = new CoopWorld(tuning, arena: arena, peltastMask: 3);
        world.FixtureBullets[0] = Incoming();
        world.Step(Shoot | Right, ShootAlt | Left);
        Assert.That(world.Bullets[0].Owner, Is.Zero);
        var copy = new CoopWorld(tuning, arena: arena);
        copy.Load(world.InitialSnapshot());
        for (int i = 0; i < 5; i++)
        {
            world.Step(Shoot | Right, ShootAlt | Left);
            copy.Step(Shoot | Right, ShootAlt | Left);
        }
        var shot = world.Bullets[0];
        Assert.That((shot.OriginalOwner, shot.Owner, shot.Vx), Is.EqualTo((FirstFlyer, 1, -930)));
        Assert.That(copy.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
    }

    [TestCase(ProjectileKind.Arrow, 1)]
    [TestCase(ProjectileKind.Arrow, GroundEnemy)]
    [TestCase(ProjectileKind.Spear, 1)]
    public void ReflectionKeepsKindAndSourceButRelaunchesWithGuardAim(ProjectileKind kind, int owner)
    {
        var world = World(mask: kind == ProjectileKind.Spear ? 3 : 1);
        world.FixtureArrows[0] = new Arrow
        {
            Kind = kind, OriginalOwner = owner, Owner = owner, Mode = 1, Age = 9,
            X = 114 * Scale, Y = 171 * Scale, Vx = -600, HitMask = 1 << 3, Cleared = 1
        };
        world.Step(Shoot | Right | Up, 0, false);
        var shot = world.Arrows[0];
        int speed = (kind == ProjectileKind.Spear ? 205 : 180) * Scale / 60 * 181 / 256;
        Assert.That(shot.SeekTarget, Is.Zero);
        Assert.That((shot.Kind, shot.Owner, shot.OriginalOwner), Is.EqualTo((kind, 0, owner)));
        Assert.That((shot.Vx, shot.Vy, shot.Age, shot.HitMask), Is.EqualTo((speed, -speed, 0, 0)));
        Assert.That(world.Actors[0].Ammo, Is.EqualTo(1));
        var copy = World();
        copy.Load(world.InitialSnapshot());
        for (int i = 0; i < 30; i++)
        {
            world.Step(Shoot | Right, 0, false);
            copy.Step(Shoot | Right, 0, false);
        }
        Assert.That(copy.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void OnlyPerfectGuardChangesRingControl(bool perfect)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: Arena, peltastMask: 1, chakramMask: 2);
        for (int i = 0; i < 30; i++)
        {
            world.Step(!perfect || i >= 13 ? Shoot | Right : 0, i == 0 ? Shoot | Left : 0);
            var ring = world.Chakrams[1];
            var block = perfect ? ImpactKind.PerfectBlock : ImpactKind.PeltastBlock;
            if (!world.Impacts.Any(hit => hit.Kind == block && hit.Target == 0)) continue;
            Assert.That(ring.AimStart, Is.Zero);
            Assert.That(ring.Controller, Is.EqualTo(perfect ? 0 : 1));
            Assert.That(ring.Energy, Is.EqualTo(perfect ? 6 : 5));
            Assert.That(ring.Vx, Is.Positive);
            return;
        }
        Assert.Fail("Ring did not reach the shield.");
    }

    [Test]
    public void ReflectedVolleyDamagesBellEyeOnlyOnceEvenWithStaggeredArrival()
    {
        var world = World();
        world.FixtureActors[BellEye] = new Actor
        {
            X = 100 * Scale, Y = 122 * Scale, Kind = ArenaPieceKind.BellEye,
            StaggerUntil = 300, Health = 5, FlyerAttackTick = 300
        };
        for (int i = 0; i < 3; i++)
            world.FixtureBullets[i] = Incoming() with
            {
                OriginalOwner = BellEye, Owner = BellEye, X = 100 * Scale, Y = (156 + i * 3) * Scale,
                Vx = 0, Vy = 704, LaunchSpeed = 704
            };
        world.Step(Shoot | Up, 0);
        Assert.That(world.Impacts.Count(h => h.Kind == ImpactKind.PerfectBlock), Is.EqualTo(3));
        for (int i = 0; i < 24; i++) world.Step(Shoot | Up, 0);
        Assert.That(world.Actors[BellEye].Health, Is.EqualTo(4));
    }

    [TestCase("A53A7DF987F4A7FEBC008852B98CF4437A83654D89E2F0EB6B1AC6C4AD56EAA2", 18_856, 1)]
    [TestCase("AECCAD5FB23D6B3D816DF48F69B94A12671B345D2BB450567045D0D7E56EADFB", 17_672, 0)]
    public void PreviousQuarterReplaysRetainTheirGuardRulesAndSnapshotLayout(string fingerprint, int size, int controller)
    {
        var tuning = GameplayConfiguration.ReplayTuning(fingerprint);
        var world = new CoopWorld(tuning, arena: Arena, peltastMask: 1, chakramMask: 2);
        var copy = new CoopWorld(tuning, arena: Arena);
        world.Step(Shoot | Right, Shoot | Left);
        world.Step(Shoot | Right, 0);
        Assert.That(world.SnapshotSize, Is.EqualTo(size));
        copy.Load(world.InitialSnapshot());
        for (int i = 0; i < 19; i++)
        {
            world.Step(Shoot | Right, 0);
            copy.Step(Shoot | Right, 0);
        }
        Assert.That(world.Chakrams[1].Controller, Is.EqualTo(controller));
        // The aim word held both players' color bits in these recordings.
        Assert.That(world.Chakrams[1].AimStart, Is.EqualTo(3));
        Assert.That(copy.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
    }
}
