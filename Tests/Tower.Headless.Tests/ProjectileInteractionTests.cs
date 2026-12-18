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
    private const string V61 = "860A378B22717CE1AD0B1F72CD117E781DCC3075AE9A301915EA40114EEB98DC";

    private static CoopWorld Room(ArenaPiece? piece = null, bool legacy = false, int chakramMask = 1, bool pvp = true)
    {
        var arena = new ArenaDefinition([
            new(Player1Spawn, 40, 160, 1, 1), new(Player2Spawn, 280, 160, 1, 1),
            new(SolidBlock, 0, 160, 420, 10), piece ?? new(SolidBlock, 0, 0, 10, 10)
        ], pvp: pvp, wavesEnabled: false);
        return new CoopWorld(legacy ? GameplayConfiguration.ReplayTuning(V46) : GameplayConfiguration.Current,
            arena: arena, chakramMask: chakramMask, peltastMask: 2 & ~chakramMask);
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

    [TestCase(1, ProjectileKind.Arrow)]
    [TestCase(2, ProjectileKind.Arrow)]
    [TestCase(3, ProjectileKind.Spear)]
    [TestCase(4, ProjectileKind.Spear)]
    public void FastRisingRicochetHitsDuringPickupDelay(int ricochet, ProjectileKind kind)
    {
        var world = Room();
        world.FixtureActors[FirstFlyer] = new Actor
        {
            Kind = FlyingEye, X = 100 * Scale, Y = 115 * Scale, Health = 1, StaggerUntil = 500, FlyerAttackTick = 500
        };
        world.FixtureArrows[0] = Shot(100, kind: kind) with
        {
            Ricochet = ricochet, Vx = 0, Vy = -2 * Scale, PickupDelay = 10, DeflectUntil = 10, Harmless = 18 * Scale
        };
        world.Step(0, 0, false);
        Assert.That(world.Stats.Hits, Is.EqualTo(1));
        Assert.That(world.Stats.Pickups, Is.Zero);
    }

    [TestCase(191, false)]
    [TestCase(192, true)]
    public void SpeedAloneSeparatesPickupFromDamage(int speed, bool lethal)
    {
        var world = Room(chakramMask: 0);
        world.FixtureActors[0].Ammo = 0;
        world.FixtureArrows[0] = Shot(40, 151) with { Vx = speed, Age = 10 };
        for (int t = 0; t <= world.Tuning.Player.HitGraceTicks; t++) world.Step(0, 0, false);
        Assert.That(world.Stats.Pickups, Is.EqualTo(lethal ? 0 : 1));
        Assert.That(world.Stats.Hits, Is.EqualTo(lethal ? 1 : 0));
    }

    [TestCase(0, 0, ProjectileKind.Arrow, false, "catch")]
    [TestCase(0, 0, ProjectileKind.Arrow, true, "deflect")]
    [TestCase(0, 1, ProjectileKind.Arrow, false, "deflect")]
    [TestCase(1, 1, ProjectileKind.Arrow, false, "deflect")]
    [TestCase(0, 0, ProjectileKind.Spear, false, "hit")]
    [TestCase(0, 1, ProjectileKind.Spear, false, "hit")]
    [TestCase(1, 1, ProjectileKind.Spear, false, "catch")]
    [TestCase(1, 1, ProjectileKind.Spear, true, "deflect")]
    public void DashAndSlideApplyLoadoutRulesToAnyShooter(int target, int chakramMask,
        ProjectileKind kind, bool full, string outcome)
    {
        foreach (var input in new[] { Dodge | Left, Dodge | Left | Down })
        foreach (int owner in new[] { 0, 1, GroundEnemy })
        {
            var world = Room(chakramMask: chakramMask);
            int ammo = full ? (target == 1 ? 1 : world.Tuning.Player.ArrowInventoryCapacity) : 0;
            world.FixtureActors[target].Ammo = ammo;
            int x = world.Actors[target].X / Scale;
            world.FixtureArrows[0] = Shot(x - 6, 154, kind) with { Owner = owner };
            world.Step(target == 0 ? input : 0, target == 1 ? input : 0, false);
            var shot = world.Arrows[0];
            Assert.That(world.Stats.Hits, Is.EqualTo(outcome == "hit" ? 1 : 0));
            Assert.That(world.Stats.Catches, Is.EqualTo(outcome == "catch" ? 1 : 0));
            Assert.That(world.Actors[target].Ammo, Is.EqualTo(ammo + world.Stats.Catches));
            Assert.That(shot.Mode, Is.EqualTo(outcome == "catch" ? 0 : 1));
            Assert.That(shot.Ricochet, Is.EqualTo(outcome == "deflect" ? 1 : 0));
        }
    }

    [TestCase(0, 0)]
    [TestCase(0, 1)]
    [TestCase(1, 1)]
    public void OneCoopDashClearsIncomingAndReturnedBullets(int target, int chakramMask)
    {
        foreach (var input in new[] { Dodge | Left, Dodge | Down | Left })
        {
            var world = Room(chakramMask: chakramMask, pvp: false);
            int ammo = world.Actors[target].Ammo;
            int x = world.Actors[target].X / Scale;
            world.FixtureBullets[0] = Ray(x, 154);
            world.FixtureBullets[1] = Ray(x - 5, 154, true) with { Owner = target };
            world.FixtureBullets[2] = Ray(x - 12, 154, true) with { Owner = 1 - target, Vx = 3 * Scale };
            world.Step(target == 0 ? input : 0, target == 1 ? input : 0);
            Assert.That(world.Impacts.Count(i => i.Kind == ImpactKind.BulletImpact), Is.EqualTo(3));
            Assert.That(world.Actors[target].Ammo, Is.EqualTo(ammo));
            Assert.That(world.Stats.Hits, Is.Zero);
        }
    }

    [TestCase(Archer)]
    [TestCase(ArmorArcher)]
    public void DashingGroundArchersDestroyBulletsAndReturnRings(ArenaPieceKind kind)
    {
        var world = Room();
        world.FixtureActors[GroundEnemy] = new Actor
        {
            Kind = kind, X = 150 * Scale, Y = 160 * Scale, Facing = -1,
            Dash = world.Tuning.Player.DodgeTicks, DashStarted = world.ActionTick + 1
        };
        world.FixtureBullets[0] = Ray(150, 151);
        world.FixtureBullets[1] = Ray(149, 151, true);
        world.FixtureChakrams[0] = Ring(145, 151);
        world.Step(0, 0, false);
        Assert.That(world.Stats.Hits, Is.Zero);
        Assert.That(world.Impacts.Count(i => i.Kind == ImpactKind.BulletImpact), Is.EqualTo(2));
        Assert.That(world.Chakrams[0].Vx, Is.Negative);
        Assert.That(world.Chakrams[0].Energy, Is.EqualTo(5));
    }

    [TestCase(0, 3)]
    [TestCase(1, 3)]
    [TestCase(1, 0)]
    public void ExhaustedRingIsImmediatelyRecoverableAtAnySpeed(int controller, int speed)
    {
        var world = Room();
        world.FixtureChakrams[0] = Ring(40, 151) with
        {
            Mode = ChakramMode.Exhausted, Energy = 0, Vx = 0, Vy = speed * Scale, Controller = controller
        };
        world.Step(0, 0, false);
        Assert.That(world.Stats.Hits, Is.Zero);
        Assert.That(world.Stats.Catches, Is.EqualTo(1));
        Assert.That(world.Chakrams[0].Energy, Is.EqualTo(6));
    }

    [TestCase(1, 0, false, 3)]
    [TestCase(1, 1, true, 3)]
    [TestCase(1, 0, false, 1)]
    [TestCase(1, 1, true, 1)]
    [TestCase(0, 1, false, 0)]
    [TestCase(0, 1, true, 0)]
    public void DashReturnsActiveRingWithSpinAndOneLessBounce(int target, int controller, bool slide, int chakramMask)
    {
        var world = Room(chakramMask: chakramMask);
        int x = world.Actors[target].X / Scale;
        int speed = controller == 1 ? 6 * Scale : 4 * Scale;
        world.FixtureChakrams[0] = Ring(x - 10, 154) with { Controller = controller, Vx = speed };
        world.FixtureActors[target].Shield = 1;
        var input = Dodge | Left | (slide ? Down : 0);
        world.Step(target == 0 ? input : 0, target == 1 ? input : 0);
        Assert.That(world.Actors[target].Dash, Is.Positive);
        Assert.That(world.Actors[target].Shield, Is.EqualTo(1));
        Assert.That(world.Stats.Hits, Is.Zero);
        Assert.That(world.Stats.Catches, Is.Zero);
        var ring = world.Chakrams[0];
        Assert.That((ring.Controller, ring.Energy), Is.EqualTo((controller, 5)));
        Assert.That(ring.Vx, Is.Negative);
        Assert.That(ring.Vy, Is.Negative);
        Assert.That(Math.Sqrt(ring.Vx * ring.Vx + ring.Vy * ring.Vy), Is.EqualTo(speed).Within(1));
        Assert.That(world.Impacts.Count(i => i.Kind == ImpactKind.ChakramRicochet), Is.EqualTo(1));
        Assert.That(world.Sounds.HasFlag(WorldSound.PerfectBlock), Is.False);
    }

    [TestCase(false, 0)]
    [TestCase(true, 1)]
    public void EmptyChakramDashCatchesOwnReturningRing(bool slide, int controller)
    {
        var world = Room();
        world.FixtureChakrams[0] = Ring(30, 154) with { Controller = controller, Energy = 1 };
        world.Step(Dodge | Left | (slide ? Down : 0), 0);
        Assert.That(world.Chakrams[0].Mode, Is.EqualTo(ChakramMode.Held));
        Assert.That(world.Chakrams[0].Energy, Is.EqualTo(world.Tuning.Chakram.Ricochets));
        Assert.That(world.Stats.Catches, Is.EqualTo(1));
        Assert.That(world.Stats.Hits, Is.Zero);
        Assert.That(world.Sounds.HasFlag(WorldSound.ChakramRicochet), Is.False);
        Assert.That(world.Impacts.Single(i => i.Kind == ImpactKind.Catch).Target, Is.Zero);
    }

    [TestCase(0, false)]
    [TestCase(1, true)]
    public void CatchingAnotherRingPreservesTheOutstandingThrowAcrossRollback(int catcher, bool slide)
    {
        var world = Room(chakramMask: 3);
        int other = 1 - catcher;
        int x = world.Actors[catcher].X / Scale;
        world.FixtureChakrams[other] = Ring(x - 10, 154) with { Controller = other };
        world.FixtureChakrams[catcher] = Ring(140) with { Controller = other, Energy = 3 };
        var input = Dodge | Left | (slide ? Down : 0);
        var before = world.InitialSnapshot();
        void Advance() => world.Step(catcher == 0 ? input : 0, catcher == 1 ? input : 0);
        Advance();
        Assert.That(world.Stats.Catches, Is.EqualTo(1));
        Assert.That(world.Chakrams[catcher].Mode, Is.EqualTo(ChakramMode.Held));
        Assert.That(world.Chakrams[other], Is.EqualTo(Ring(144) with { Controller = other, Energy = 3 }));
        Assert.That(world.ChakramThrower(other), Is.EqualTo(catcher));
        var after = world.InitialSnapshot();
        world.Load(before);
        Advance();
        Assert.That(world.InitialSnapshot(), Is.EqualTo(after));
        var restored = Room(chakramMask: 3);
        restored.Load(after);
        Assert.That(restored.ChakramThrower(other), Is.EqualTo(catcher));
        restored.FixtureChakrams[other] = restored.Chakrams[other] with
        {
            Mode = ChakramMode.Exhausted, Vx = 0, Energy = 0,
            X = restored.Actors[other].X, Y = 151 * Scale
        };
        restored.Step(0, 0);
        Assert.That(restored.Chakrams[other].Mode, Is.EqualTo(ChakramMode.Held));
        Assert.That(restored.ChakramThrower(other), Is.EqualTo(other));
    }

    [Test]
    public void ReturningRingPassesThroughFullThrowerThenAutoCatchesWhenFree()
    {
        var world = Room(chakramMask: 3);
        // P1 catches P2's ring. P1's original throw moves to P2's recovery slot.
        world.FixtureChakrams[0] = Ring(140);
        world.FixtureChakrams[1] = Ring(30, 154) with { Controller = 1 };
        world.Step(Dodge | Left, 0);
        Assert.That(world.Stats.Catches, Is.EqualTo(1));
        Assert.That(world.ChakramThrower(1), Is.Zero);
        world.FixtureActors[0].Dash = 0;
        world.FixtureActors[0].Shield = 1;
        world.FixtureChakrams[1] = world.Chakrams[1] with { X = world.Actors[0].X, Y = 151 * Scale };
        world.Step(0, 0);
        Assert.That(world.Stats.Catches, Is.EqualTo(1));
        Assert.That(world.Actors[0].Shield, Is.EqualTo(1));
        Assert.That(world.Chakrams[1].Energy, Is.EqualTo(6));
        Assert.That(world.Chakrams[1].Vx, Is.EqualTo(4 * Scale));

        // P1 throws again before the first ring returns. Catching the first
        // ring must leave the second in flight, with no extra copy or step.
        world.FixtureChakrams[1] = world.Chakrams[1] with { X = 200 * Scale };
        world.Step(Shoot | Up, 0);
        world.Step(0, 0);
        Assert.That(world.Chakrams[0].Mode, Is.EqualTo(ChakramMode.Flying));
        world.FixtureChakrams[0] = world.Chakrams[0] with { Y = 95 * Scale };
        world.FixtureChakrams[1] = world.Chakrams[1] with { X = world.Actors[0].X };
        world.Step(0, 0);
        Assert.That(world.Stats.Catches, Is.EqualTo(2));
        Assert.That(world.Chakrams[0].Mode, Is.EqualTo(ChakramMode.Held));
        Assert.That(world.Chakrams[1].Y, Is.EqualTo(91 * Scale));
        Assert.That(world.ChakramThrower(1), Is.Zero);
    }

    [TestCase(1, 0)]
    [TestCase(3, 8)]
    public void CrossCatchKeepsTheOutstandingRingOnItsMovingPlatform(int capacity, int slot)
    {
        var arena = Room(new(HorizontalPlatform, 110, 100, 70, 10, travel: 40), chakramMask: 3, pvp: false).Arena;
        var tuning = GameplayConfiguration.Current with { Chakram = new() { InventoryCapacity = capacity } };
        var world = new CoopWorld(tuning, arena: arena, chakramMask: 3);
        world.FixtureChakrams[slot + 1] = Ring(140, 95) with
        {
            Mode = ChakramMode.Exhausted, Energy = 0, Controller = 1, Vx = 0, Vy = 2 * Scale
        };
        world.Step(0, 0);
        int offset = world.Chakrams[slot + 1].X - world.Tiles[0].X;
        world.FixtureChakrams[slot] = Ring(270, 154);
        world.Step(0, Dodge | Left);
        Assert.That(world.Chakrams[slot + 1].Mode, Is.EqualTo(ChakramMode.Held));
        Assert.That(world.Chakrams[slot].Mode, Is.EqualTo(ChakramMode.Exhausted));
        Assert.That(world.HeldChakrams(1), Is.EqualTo(capacity));
        Assert.That(world.HeldChakrams(0), Is.EqualTo(capacity - 1));
        var restored = new CoopWorld(tuning, arena: arena, chakramMask: 3);
        restored.Load(world.InitialSnapshot());
        for (int i = 0; i < 30; i++)
        {
            restored.Step(0, 0);
            Assert.That(restored.Chakrams[slot].X - restored.Tiles[0].X, Is.EqualTo(offset));
            Assert.That(restored.ChakramThrower(slot), Is.EqualTo(1));
        }
    }

    [Test]
    public void V51DashSpendsFinalBounceBeforeOwnerCanRecover()
    {
        const string v51 = "F996AD82688ECBBDF2A5AC6118567FD5E658A0646E305040AEA7F051AE47D92D";
        var world = new CoopWorld(GameplayConfiguration.ReplayTuning(v51), arena: Room().Arena, chakramMask: 1);
        world.FixtureChakrams[0] = Ring(30, 154) with { Energy = 1 };
        world.Step(Dodge | Left, 0);
        Assert.That(world.Chakrams[0].Mode, Is.EqualTo(ChakramMode.Exhausted));
        Assert.That(world.Chakrams[0].Energy, Is.Zero);
        Assert.That(world.Stats.Catches, Is.Zero);
        world.Step(0, 0);
        Assert.That(world.Stats.Catches, Is.EqualTo(1));
        Assert.That(world.Stats.Hits, Is.Zero);
    }

    [Test]
    public void ContinuousOverlapSpendsOneBouncePerDasherAcrossRollback()
    {
        var world = Room(chakramMask: 0);
        world.FixtureActors[1].X = world.Actors[0].X;
        world.FixtureChakrams[0] = Ring(40, 151);
        world.Step(Dodge | Right, Dodge | Right);
        Assert.That(world.Chakrams[0].Energy, Is.EqualTo(5));
        var before = world.InitialSnapshot();
        byte[] Advance()
        {
            for (int i = 0; i < 5; i++)
            {
                // Keep both dashes overlapping the same moving ring.
                world.FixtureActors[0].X = world.FixtureActors[1].X = world.Chakrams[0].X;
                world.Step(0, 0);
                Assert.That(world.Chakrams[0].Energy, Is.EqualTo(4));
            }
            world.FixtureActors[0].X = world.FixtureActors[1].X = 200 * Scale;
            world.Step(0, 0);
            world.FixtureActors[0].X = world.Chakrams[0].X;
            world.Step(0, 0);
            Assert.That(world.Chakrams[0].Energy, Is.EqualTo(3));
            Assert.That(world.Stats.Hits, Is.Zero);
            return world.InitialSnapshot();
        }
        var after = Advance();
        world.Load(before);
        Assert.That(Advance(), Is.EqualTo(after));
    }

    [Test]
    public void V50DashStillTakesTheRingHit()
    {
        const string v50 = "C38462E4477FE41DC6DB4C652EE353D179BF56116C28D41A1746381BEE1E98A5";
        var world = new CoopWorld(GameplayConfiguration.ReplayTuning(v50), arena: Room().Arena, chakramMask: 1);
        world.FixtureChakrams[0] = Ring(30, 154);
        world.Step(Dodge | Left, 0);
        Assert.That(world.IsTangible(0), Is.False);
        Assert.That(world.Stats.Hits, Is.EqualTo(1));
    }

    [Test]
    public void FastExhaustedRingPassesThroughOtherPlayers()
    {
        var world = Room();
        world.FixtureChakrams[0] = Ring(280, 150) with
        {
            Mode = ChakramMode.Exhausted, Energy = 0, Vx = 0, Vy = 3 * Scale, Controller = 1
        };
        world.Step(0, Shoot | Up);
        Assert.That(world.Stats.Hits, Is.Zero);
        Assert.That(world.Stats.Catches, Is.Zero);
        Assert.That(world.Chakrams[0].Mode, Is.EqualTo(ChakramMode.Exhausted));
        Assert.That(world.Chakrams[0].Vy, Is.EqualTo(3 * Scale));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void BulletCanHitItsShooterOnlyAfterLeaving(bool reflected)
    {
        var world = Room();
        world.FixtureActors[FirstFlyer] = new Actor
        {
            Kind = FlyingEye, X = 100 * Scale, Y = 115 * Scale, Health = 1, StaggerUntil = 500, FlyerAttackTick = 500
        };
        world.FixtureBullets[0] = (reflected ? Ray(40, 151, true) : Ray(100)) with { ContactMask = Bullet.AtMuzzle };
        for (int i = 0; i < 6; i++) world.Step(0, 0, false);
        Assert.That(world.Stats.Hits, Is.Zero);
        Assert.That(world.Bullets[0].Expires, Is.Positive);
        world.FixtureBullets[0].Vx = 3 * Scale;
        for (int i = 0; i < 6; i++) world.Step(0, 0, false);
        Assert.That(world.Stats.Hits, Is.EqualTo(1));
        Assert.That(world.Bullets[0].Expires, Is.Zero);
    }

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

    [TestCase(ProjectileKind.Arrow, 0)]
    [TestCase(ProjectileKind.Spear, 0)]
    [TestCase(ProjectileKind.Arrow, 1)]
    [TestCase(ProjectileKind.Spear, 2)]
    [TestCase(ProjectileKind.Arrow, 3)]
    [TestCase(ProjectileKind.Spear, 4)]
    public void ClearingBulletsInBothMovementPassesLeavesTheShotUnchanged(ProjectileKind kind, int ricochet)
    {
        var world = Room();
        var control = Room();
        world.FixtureArrows[0] = control.FixtureArrows[0] = Shot(100, kind: kind) with
        {
            Ricochet = ricochet, PickupDelay = ricochet == 0 ? 0 : 10
        };
        world.FixtureBullets[0] = world.FixtureBullets[1] = Ray(104);
        world.FixtureBullets[2] = Ray(108, returned: true);
        world.Step(0, 0, false);
        control.Step(0, 0, false);
        Assert.That(world.Impacts.Count(i => i.Kind == ImpactKind.BulletImpact), Is.EqualTo(3));
        Assert.That(world.InitialSnapshot(), Is.EqualTo(control.InitialSnapshot()));
    }

    [TestCase(false, false, FirstFlyer + 1, false)]
    [TestCase(true, false, 0, true)]
    [TestCase(false, true, FirstFlyer, true)]
    [TestCase(true, true, 0, false)]
    [TestCase(true, true, 1, true)]
    [TestCase(false, true, 1, false)]
    public void BulletClashesUseCurrentSidesAcrossTheSeam(bool pvp, bool returned, int otherOwner, bool clash)
    {
        var world = Room(pvp: pvp);
        world.FixtureBullets[0] = Ray(Width - 4, returned: returned) with { Vx = 3 * Scale };
        world.FixtureBullets[1] = Ray(4) with { Owner = otherOwner };
        world.Step(0, 0, false);
        Assert.That(world.Bullets[0].Expires == 0, Is.EqualTo(clash));
        Assert.That(world.Bullets[1].Expires == 0, Is.EqualTo(clash));
        Assert.That(world.Impacts.Count(i => i.Kind == ImpactKind.BulletImpact), Is.EqualTo(clash ? 2 : 0));
    }

    [Test]
    public void PerfectBlockReturnCancelsOnlyOneIncomingBulletAcrossRollback()
    {
        var world = Room(pvp: false);
        world.FixtureBullets[0] = Ray(292, 151);
        world.FixtureBullets[1] = world.FixtureBullets[2] = Ray(300, 151);
        world.Step(0, Shoot | Right, false);
        Assert.That(world.Bullets[0].Reflected, Is.True);
        var copy = Room(pvp: false);
        copy.Load(world.InitialSnapshot());
        world.Step(0, 0, false);
        copy.Step(0, 0, false);
        Assert.That(world.Bullets[0].Expires, Is.Zero);
        Assert.That(world.Bullets[1].Expires, Is.Zero);
        Assert.That(world.Bullets[2].Expires, Is.Positive);
        Assert.That(copy.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
    }

    [TestCase(105)]
    [TestCase(109)]
    public void V61ArrowInterceptsOneBulletAndIsRecoveredOnce(int x)
    {
        var world = new CoopWorld(GameplayConfiguration.ReplayTuning(V61), arena: Room().Arena);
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

    [Test]
    public void V61BulletsPassThroughEachOtherAndFastRebounds()
    {
        var world = new CoopWorld(GameplayConfiguration.ReplayTuning(V61), arena: Room().Arena);
        world.FixtureArrows[0] = Shot(100) with { Ricochet = 1 };
        world.FixtureBullets[0] = Ray(104);
        world.FixtureBullets[1] = Ray(100, returned: true) with { Vx = 3 * Scale };
        world.Step(0, 0, false);
        Assert.That(world.Bullets[0].Expires, Is.Positive);
        Assert.That(world.Bullets[1].Expires, Is.Positive);
    }

    [TestCase("slow")]
    [TestCase("held")]
    [TestCase("embedded")]
    [TestCase("pending")]
    [TestCase("deflected")]
    public void FastReboundsClearBulletsButStillIgnoreRings(string state)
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
        // A separate lane keeps the ring from clearing the bullet itself.
        world.FixtureArrows[1] = world.Arrows[0] with { Y = 80 * Scale };
        world.FixtureBullets[0] = Ray(107, 80);
        world.Step(0, 0, false);
        Assert.That(world.Chakrams[0], Is.EqualTo(Ring(104)));
        Assert.That(world.Stats.Tinks, Is.Zero);
        Assert.That(world.Bullets[0].Expires == 0, Is.EqualTo(state == "deflected"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void BodyCarrierPassesThroughOtherProjectiles(bool bullet)
    {
        var world = Room();
        world.FixtureActors[FirstFlyer] = new Actor
        {
            X = 100 * Scale, Y = 115 * Scale, Health = 1, Kind = FlyingEye, StaggerUntil = 500, FlyerAttackTick = 500
        };
        world.FixtureArrows[0] = Shot(90);
        world.Step(0, 0, false);
        Assert.That(world.Corpses[0].Phase, Is.EqualTo(CorpsePhase.Attached));
        if (bullet)
            world.FixtureBullets[0] = Ray(99);
        else
            world.FixtureChakrams[0] = Ring(101) with { Vx = -4 * Scale };
        world.Step(0, 0, false);
        if (bullet)
            Assert.That(world.Bullets[0].Expires, Is.Positive);
        else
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
