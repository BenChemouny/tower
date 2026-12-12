using System.Buffers.Binary;
using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.ArenaPieceKind;
using static Tower.Simulation.CoopInput;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed class ProjectileInteractionTests
{
    private const string V46 = "E1B86A7FA09BB62B1F531DDE29ECDC37F74CCCAADBC824AB07E5C297B605EE08";

    private static CoopWorld Room(ArenaPiece? piece = null, bool legacy = false, int chakramMask = 1)
    {
        var arena = new ArenaDefinition([
            new(Player1Spawn, 40, 160, 1, 1), new(Player2Spawn, 280, 160, 1, 1),
            new(SolidBlock, 0, 160, 420, 10), piece ?? new(SolidBlock, 0, 0, 10, 10)
        ], pvp: true);
        return new CoopWorld(legacy ? GameplayConfiguration.ReplayTuning(V46) : GameplayConfiguration.Current,
            arena: arena, chakramMask: chakramMask, peltastMask: 2);
    }

    private static Chakram Ring(int x = 100, int y = 110) => new()
    {
        Mode = ChakramMode.Flying, X = x * Scale, Y = y * Scale, Vx = 4 * Scale,
        Energy = 6, Cleared = 1, IgnoreActor = -1
    };

    private static Arrow Shot(int x, int y = 110, ProjectileKind kind = ProjectileKind.Arrow) => new()
    {
        Mode = 1, Kind = kind, X = x * Scale, Y = y * Scale, Vx = 3 * Scale, Cleared = 1
    };

    private static Bullet Ray(int x, int y = 110, bool returned = false) => new()
    {
        OriginalOwner = FirstFlyer, Owner = returned ? 0 : FirstFlyer, Expires = 90,
        X = x * Scale, Y = y * Scale, Vx = -3 * Scale, LaunchSpeed = 3 * Scale
    };

    [Test]
    public void ThreeRingBouncesShatterOnceAndFinalBounceCanExhaustAcrossRollback()
    {
        var world = Room(new(BreakableBlock, 106, 100, 10, 20));
        for (int hit = 1; hit <= 3; hit++)
        {
            world.FixtureChakrams[0] = Ring() with { Energy = 4 - hit };
            var before = world.InitialSnapshot();
            world.Step(0, 0, false);
            Assert.That(world.Tiles[0].BreakHits, Is.EqualTo(hit));
            Assert.That(world.Tiles[0].Mode, Is.EqualTo(hit == 3 ? 3 : 0));
            Assert.That(world.Chakrams[0].Energy, Is.EqualTo(3 - hit));
            Assert.That(world.Chakrams[0].Vx, Is.Negative);
            Assert.That(world.Impacts.Count(i => i.Kind == ImpactKind.BreakableShatter), Is.EqualTo(hit == 3 ? 1 : 0));
            var after = world.InitialSnapshot();
            world.Load(before);
            world.Step(0, 0, false);
            Assert.That(world.InitialSnapshot(), Is.EqualTo(after));
        }
        Assert.That(world.Chakrams[0].Mode, Is.EqualTo(ChakramMode.Exhausted));
        Assert.That(world.Stats.BrokenTiles, Is.EqualTo(1));
    }

    [Test]
    public void DiagonalCornerChargesOneHitAndOneBounce()
    {
        var world = Room(new(BreakableBlock, 105, 115, 10, 10));
        world.FixtureChakrams[0] = Ring() with { Vy = 3 * Scale, Vx = 3 * Scale };
        world.Step(0, 0, false);
        Assert.That(world.Tiles[0].BreakHits, Is.EqualTo(1));
        Assert.That(world.Chakrams[0].Energy, Is.EqualTo(5));
    }

    [TestCase(0)]
    [TestCase(2)]
    public void SpearShattersAndContinuesThroughAnEnemy(int cracks)
    {
        var world = Room(new(BreakableBlock, 102, 100, 10, 20));
        world.FixtureTiles[0].BreakHits = cracks;
        world.FixtureActors[FirstFlyer] = new Actor
        {
            X = 125 * Scale, Y = 115 * Scale, Health = 1, Kind = FlyingEye, StaggerUntil = 500, FlyerAttackTick = 500
        };
        world.FixtureArrows[0] = Shot(100, kind: ProjectileKind.Spear);
        for (int t = 0; t < 8; t++) world.Step(0, 0, false);
        Assert.That(world.Tiles[0].BreakHits, Is.EqualTo(3));
        Assert.That(world.Stats.BrokenTiles, Is.EqualTo(1));
        Assert.That(world.Arrows[0].X, Is.EqualTo(124 * Scale));
        Assert.That(world.Arrows[0].Vx, Is.EqualTo(3 * Scale));
        Assert.That(world.IsTangible(FirstFlyer), Is.False);
    }

    [TestCase(CrusherTrigger.Arrows, true)]
    [TestCase(CrusherTrigger.Both, true)]
    [TestCase(CrusherTrigger.Bodies, false)]
    public void OnlyFlyingRingsArmProjectileLanes(CrusherTrigger trigger, bool armed)
    {
        var world = Room(new(Crusher, 102, 80, 20, 10, 70, trigger: trigger));
        world.FixtureChakrams[0] = Ring() with { Mode = ChakramMode.Exhausted, Energy = 0 };
        world.Step(0, 0, false);
        Assert.That(world.Tiles[0].Crusher, Is.EqualTo(CrusherPhase.Idle));
        world.FixtureChakrams[0] = Ring();
        world.Step(0, 0, false);
        Assert.That(world.Tiles[0].Crusher == CrusherPhase.Warning, Is.EqualTo(armed));
    }

    [Test]
    public void RingClearsVolleyInBothMovementPassesAndKeepsCourse()
    {
        var world = Room();
        world.FixtureChakrams[0] = Ring();
        world.FixtureBullets[0] = Ray(106);
        world.FixtureBullets[1] = Ray(111, returned: true);
        world.Step(0, 0, false);
        Assert.That(world.Impacts.Count(i => i.Kind == ImpactKind.BulletImpact), Is.EqualTo(2));
        Assert.That(world.Chakrams[0], Is.EqualTo(Ring(104)));
        world.FixtureChakrams[0] = Ring() with { Mode = ChakramMode.Exhausted, Energy = 0 };
        world.FixtureBullets[0] = Ray(106);
        world.Step(0, 0, false);
        Assert.That(world.Bullets[0].Expires, Is.Positive);
    }

    [TestCase(105)]
    [TestCase(109)]
    public void ArrowInterceptsOneBulletAndIsRecoveredOnce(int x)
    {
        var world = Room(chakramMask: 0);
        world.FixtureActors[0].Ammo = 0;
        world.FixtureArrows[0] = Shot(100, 151);
        world.FixtureBullets[0] = Ray(x, 151);
        world.FixtureBullets[1] = Ray(x, 151, true);
        world.Step(0, 0, false);
        Assert.That(world.Bullets[0].Expires, Is.Zero);
        Assert.That(world.Bullets[1].Expires, Is.Positive);
        Assert.That(world.Arrows[0].Mode, Is.EqualTo(1));
        Assert.That((world.Arrows[0].Vx, world.Arrows[0].Vy), Is.EqualTo((0, 0)));
        world.FixtureBullets[1] = default;
        for (int t = 0; t < 40; t++) world.Step(0, 0, false);
        Assert.That(world.Arrows[0].Mode, Is.EqualTo(2));
        world.FixtureActors[0].X = 102 * Scale;
        world.Step(0, 0, false);
        Assert.That(world.Actors[0].Ammo, Is.EqualTo(1));
        Assert.That(world.Stats.Pickups, Is.EqualTo(1));
        Assert.That(world.Arrows[0].Mode, Is.Zero);
    }

    [TestCase("slow")]
    [TestCase("held")]
    [TestCase("embedded")]
    [TestCase("pending")]
    [TestCase("deflected")]
    public void InactiveShotsCannotRedirectRing(string state)
    {
        var world = Room();
        world.FixtureChakrams[0] = Ring();
        var shot = Shot(104);
        world.FixtureArrows[0] = state switch
        {
            "slow" => shot with { Vx = Scale / 4 },
            "held" => shot with { ImpactHoldUntil = 5 },
            "embedded" => shot with { Mode = 2 },
            "pending" => shot with { Mode = 3, PendingUntil = 4 },
            _ => shot with { Ricochet = 2, DeflectUntil = 5 }
        };
        world.Step(0, 0, false);
        Assert.That(world.Chakrams[0], Is.EqualTo(Ring(104)));
        Assert.That(world.Stats.Tinks, Is.Zero);
    }

    [Test]
    public void BodyCarrierCrossesRingWithoutEitherChangingCourse()
    {
        var world = Room();
        world.FixtureActors[FirstFlyer] = new Actor
        {
            X = 100 * Scale, Y = 115 * Scale, Health = 1, Kind = FlyingEye, StaggerUntil = 500, FlyerAttackTick = 500
        };
        world.FixtureArrows[0] = Shot(90);
        world.Step(0, 0, false);
        Assert.That(world.Corpses[0].Phase, Is.EqualTo(CorpsePhase.Attached));
        world.FixtureChakrams[0] = Ring(101) with { Vx = -4 * Scale };
        world.Step(0, 0, false);
        Assert.That(world.Chakrams[0].Energy, Is.EqualTo(6));
        Assert.That(world.Arrows[0].Ricochet, Is.Zero);
        Assert.That(world.Arrows[0].X, Is.EqualTo(96 * Scale));
    }

    [TestCase(SolidBlock, false)]
    [TestCase(Glass, true)]
    public void GuardRespectsProjectileSpecificCover(ArenaPieceKind material, bool passes)
    {
        foreach (var kind in new[] { ProjectileKind.Arrow, ProjectileKind.Spear, ProjectileKind.Bullet, ProjectileKind.Chakram })
        {
            var world = Room(new(material, 270, 125, 4, 35));
            if (kind == ProjectileKind.Bullet)
                world.FixtureBullets[0] = Ray(265, 151) with { Vx = 3 * Scale };
            else if (kind == ProjectileKind.Chakram)
                world.FixtureChakrams[0] = Ring(264, 151);
            else
                world.FixtureArrows[0] = Shot(265, 151, kind);
            world.Step(0, Left | Shoot, false);
            Assert.That(world.Sounds.HasFlag(WorldSound.PerfectBlock),
                Is.EqualTo(passes && kind is ProjectileKind.Arrow or ProjectileKind.Spear), kind.ToString());
        }
    }

    [Test]
    public void V46StillBouncesWithoutDamageAndLeavesBulletsAlone()
    {
        var world = Room(new(BreakableBlock, 106, 100, 10, 20), legacy: true);
        Assert.That(BinaryPrimitives.ReadInt32LittleEndian(world.InitialSnapshot()), Is.EqualTo(46));
        world.FixtureChakrams[0] = Ring();
        world.FixtureBullets[0] = Ray(103);
        world.Step(0, 0, false);
        Assert.That(world.Tiles[0].BreakHits, Is.Zero);
        Assert.That(world.Chakrams[0].Energy, Is.EqualTo(5));
        Assert.That(world.Bullets[0].Expires, Is.Positive);
    }
}
