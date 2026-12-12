using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Headless.Tests;

public sealed class PeltastTests
{
    private const int Scale = CoopWorld.Scale;
    private static readonly ArenaDefinition arena = new([
        new(ArenaPieceKind.SolidBlock, 0, 180, 420, 10),
        new(ArenaPieceKind.Player1Spawn, 5, 180, 1, 1),
        new(ArenaPieceKind.Player2Spawn, 260, 180, 1, 1)
    ], wavesEnabled: false);

    [Test]
    public void EmptyGuardTurnsWithoutMovingAndReplaysAcrossTheWrap()
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: arena, peltastMask: 1);
        world.Step(Shoot | ShootAlt | Right, 0);
        world.Step(Shoot | Right, 0);
        Assert.That(world.Actors[0].Ammo, Is.Zero);
        Assert.That(world.Stats.Shots, Is.EqualTo(1));
        int x = world.Actors[0].X, y = world.Actors[0].Y;
        foreach (var direction in new[] { Up, Up | Right, Right, Right | Down, Down, Down | Left, Left, Left | Up })
        {
            world.Step(Shoot | direction, 0);
            var a = world.Actors[0];
            Assert.That((a.X, a.Y, a.Dash, a.Aiming), Is.EqualTo((x, y, 0, (int)Shoot)));
            Assert.That((a.AimX, a.AimY), Is.EqualTo((
                direction.HasFlag(Left) ? -1 : direction.HasFlag(Right) ? 1 : 0,
                direction.HasFlag(Up) ? -1 : direction.HasFlag(Down) ? 1 : 0)));
        }
        world.FixtureArrows[1] = new CoopWorld.Arrow
        {
            Mode = 1, Owner = 1, Cleared = 1, Age = 8,
            X = 415 * Scale, Y = y - world.ActorHeight * Scale / 2, Vx = 3 * Scale
        };
        byte[] saved = world.InitialSnapshot();
        world.Step(Shoot | Left, 0);
        Assert.That(world.Arrows[1].Ricochet, Is.EqualTo(1));
        var restored = new CoopWorld(world.Tuning, arena: arena);
        restored.Load(saved);
        restored.Step(Shoot | Left, 0);
        Assert.That(restored.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AimingUsesBowGroundBrakingAndJumpMomentum(bool empty)
    {
        var bow = new CoopWorld(GameplayConfiguration.Current, arena: arena);
        var shield = new CoopWorld(bow.Tuning, arena: arena, peltastMask: 1);
        if (empty) shield.FixtureActors[0].Ammo = 0;

        void Step(CoopInput input)
        {
            bow.Step(input, 0, seeking: false);
            shield.Step(input, 0, seeking: false);
            var b = bow.Actors[0];
            var p = shield.Actors[0];
            Assert.That((p.X, p.Y, p.Vx, p.Vy, p.JumpHold, p.Dash, p.Aiming),
                Is.EqualTo((b.X, b.Y, b.Vx, b.Vy, b.JumpHold, b.Dash, b.Aiming)), $"tick {shield.Tick}");
        }

        for (int i = 0; i < 12; i++) Step(Right);
        int running = shield.Actors[0].Vx;
        Step(Shoot | Left);
        Assert.That(shield.Actors[0].Vx, Is.InRange(1, running - 1));
        for (int i = 0; i < 12; i++) Step(Right);
        Step(Right | Jump);
        Step(Jump | Shoot | Up | Left);
        Assert.That(shield.Actors[0].Vx, Is.Positive);
        Assert.That(shield.Actors[0].Vy, Is.Negative);
        for (int i = 0; i < 10; i++) Step(Jump | Shoot | Up);
        Step(Dodge | Shoot | Right);
        Assert.That(shield.Actors[0].Dash, Is.Positive);
        for (int i = 0; i < 12; i++) Step(Dodge | Shoot | Right);
    }

    [TestCase(-1, -1)]
    [TestCase(0, -1)]
    [TestCase(1, -1)]
    [TestCase(-1, 0)]
    [TestCase(1, 0)]
    [TestCase(-1, 1)]
    [TestCase(0, 1)]
    [TestCase(1, 1)]
    public void ShieldInterceptsAnIncomingBulletInEachDirection(int dx, int dy)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: arena, peltastMask: 1);
        ref var p = ref world.FixtureActors[0];
        p.X = p.Y = 100 * Scale;
        p.Ammo = 0;
        CoopInput aim = (dx < 0 ? Left : dx > 0 ? Right : 0) | (dy < 0 ? Up : dy > 0 ? Down : 0);
        for (int i = 0; i < world.Tuning.Peltast.PerfectBlock.WindowTicks; i++) world.Step(Shoot | aim, 0);
        world.FixtureBullets[0] = new CoopWorld.Bullet
        {
            X = p.X + dx * 10 * Scale, Y = p.Y - world.ActorHeight * Scale / 2 + dy * 10 * Scale,
            Vx = -dx * Scale, Vy = -dy * Scale, Expires = 30
        };
        world.Step(Shoot | aim, 0);
        Assert.That(world.Sounds.HasFlag(WorldSound.Shield), Is.True);
        Assert.That(world.Impacts.Any(hit => hit.Kind == ImpactKind.PeltastBlock && hit.Target == 0), Is.True);
        Assert.That(world.Impacts.Any(hit => hit.Kind == ImpactKind.Shield), Is.False);
        Assert.That(world.Bullets[0].Expires, Is.Zero);
        Assert.That(world.Stats.Hits, Is.Zero);
    }

    [TestCase(5)]
    [TestCase(8)]
    public void FlyingSpearBreaksBulletWithoutSlowingDown(int distance)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: arena, peltastMask: 1);
        world.FixtureArrows[0] = new CoopWorld.Arrow
        {
            Mode = 1, Owner = 0, X = 100 * Scale, Y = 100 * Scale, Vx = 3 * Scale, Cleared = 1
        };
        world.FixtureBullets[0] = new CoopWorld.Bullet
        {
            X = (100 + distance) * Scale, Y = 100 * Scale, Vx = -3 * Scale, Expires = 30
        };
        world.Step(0, 0, false);
        Assert.That(world.Bullets[0].Expires, Is.Zero);
        Assert.That(world.Impacts.Count(hit => hit.Kind == ImpactKind.BulletImpact), Is.EqualTo(1));
        var spear = world.Arrows[0];
        Assert.That((spear.X, spear.Vx, spear.Ricochet), Is.EqualTo((103 * Scale, 3 * Scale, 0)));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void BulletsRespectTheGuardDirection(bool front)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: arena, peltastMask: 1);
        var p = world.Actors[0];
        world.FixtureBullets[0] = new CoopWorld.Bullet
        {
            X = p.X + (front ? 4 : -4) * Scale, Y = p.Y - world.ActorHeight * Scale / 2,
            Vx = (front ? -1 : 1) * Scale, Expires = 30
        };
        world.Step(Shoot | Right, 0);
        Assert.That(world.Stats.Hits, Is.EqualTo(front ? 0 : 1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void DeathAndRespawnPreserveTheSingleSpear(bool thrown)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: arena, peltastMask: 1);
        Assert.That(world.Actors[0].Ammo, Is.EqualTo(1));
        if (thrown)
        {
            world.Step(Right | Shoot, 0);
            world.Step(0, 0, seeking: false);
        }
        var p = world.Actors[0];
        world.FixtureBullets[0] = new CoopWorld.Bullet
        {
            X = p.X, Y = p.Y - world.ActorHeight * Scale / 2, Vx = Scale, Expires = world.ActionTick + 30
        };
        world.Step(0, 0);
        Assert.That(world.Actors[0].Respawn, Is.Positive);
        var restored = new CoopWorld(world.Tuning, arena: arena);
        restored.Load(world.InitialSnapshot());
        for (int i = 0; i < 91; i++)
        {
            world.Step(0, 0);
            restored.Step(0, 0);
        }
        Assert.That(world.Stats.Respawns, Is.EqualTo(1));
        Assert.That(world.Actors[0].Ammo, Is.EqualTo(thrown ? 0 : 1));
        Assert.That(world.Arrows.ToArray().Count(a => a.Mode != 0 && a.Owner == 0), Is.EqualTo(thrown ? 1 : 0));
        Assert.That(restored.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
    }

    [Test]
    public void OnlySpearsRefillTheSingleThrow()
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: arena, peltastMask: 1);
        world.Step(Right | Shoot, 0);
        world.Step(0, 0, false);
        Assert.That(world.Arrows[0].Vx, Is.EqualTo(world.Tuning.Peltast.Throw.ArrowLaunchSpeed * Scale / 60));
        var pickup = new CoopWorld.Arrow { Mode = 2, Rest = 12, X = world.Actors[0].X, Y = world.Actors[0].Y - 4 * Scale };
        world.FixtureArrows[0] = pickup with { Owner = 1 };
        world.Step(Shoot, 0);
        Assert.That(world.Actors[0].Ammo, Is.Zero);
        world.FixtureArrows[1] = pickup;
        world.Step(Shoot, 0);
        Assert.That(world.Actors[0].Ammo, Is.EqualTo(1));
    }

    private static void ThrowSpearAt(CoopWorld world, int target, int distance = 4)
    {
        var actor = world.Actors[target];
        world.FixtureActors[0].Ammo = 0;
        world.FixtureArrows[0] = new CoopWorld.Arrow
        {
            Mode = 1, Owner = 0, Cleared = 1, Age = 7,
            X = actor.X - distance * Scale, Y = actor.Y - world.BodyHeight(target, actor) * Scale / 2,
            Vx = world.Tuning.Peltast.Throw.ArrowLaunchSpeed * Scale / 60
        };
    }

    [TestCase(false)]
    [TestCase(true)]
    public void OnlyAnEmptyHandedPeltastCanDashCatchASpear(bool late)
    {
        foreach (bool peltast in new[] { false, true })
        {
            var world = new CoopWorld(GameplayConfiguration.Current, arena: arena, peltastMask: peltast ? 3 : 1);
            world.FixtureActors[1].Ammo = 0;
            ThrowSpearAt(world, 1);
            if (late)
            {
                world.Step(0, 0, seeking: false);
                Assert.That(world.Arrows[0].Mode, Is.EqualTo(peltast ? 3 : 1));
                Assert.That(world.Stats.Hits, Is.EqualTo(peltast ? 0 : 1));
            }
            world.Step(0, Left | Dodge, seeking: false);
            Assert.That(world.Stats.Catches, Is.EqualTo(peltast ? 1 : 0));
            Assert.That(world.Actors[1].Ammo, Is.EqualTo(peltast ? 1 : 0));
            Assert.That(world.Actors[1].Respawn == 0, Is.EqualTo(peltast));
            Assert.That(world.Arrows[0].Mode, Is.EqualTo(peltast ? 0 : 1));
            Assert.That(world.Arrows[0].Ricochet, Is.Zero);
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    public void SpearCrossesArrowAndPiercesTwoFlyingEyes(int spearSlot)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: arena, peltastMask: 1);
        int speed = world.Tuning.Peltast.Throw.ArrowLaunchSpeed * Scale / 60;
        world.FixtureArrows[spearSlot] = new CoopWorld.Arrow
        {
            Mode = 1, Owner = 0, Cleared = 1, X = 120 * Scale, Y = 173 * Scale, Vx = speed
        };
        world.FixtureArrows[1 - spearSlot] = new CoopWorld.Arrow
        {
            Mode = 1, Owner = 1, Cleared = 1, X = 124 * Scale, Y = 173 * Scale, Vx = -speed
        };
        for (int i = 0; i < 2; i++)
            world.FixtureActors[CoopWorld.GroundEnemy + i] = new CoopWorld.Actor
            {
                Kind = ArenaPieceKind.FlyingEye, X = (133 + i * 10) * Scale, Y = 177 * Scale, StaggerUntil = 60
            };

        world.Step(0, 0, seeking: false);
        Assert.That(world.Arrows[1 - spearSlot].Ricochet, Is.EqualTo(2));
        for (int i = 1; i < 10; i++) world.Step(0, 0, seeking: false);
        Assert.That(world.Stats.Hits, Is.EqualTo(2));
        Assert.That(world.Arrows[spearSlot].X, Is.EqualTo(120 * Scale + 10 * speed));
        Assert.That(world.Arrows[spearSlot].Vy, Is.Zero);
        Assert.That(world.Arrows[spearSlot].Ricochet, Is.Zero);
    }

    [TestCase(ArenaPieceKind.Archer, -1, false)]
    [TestCase(ArenaPieceKind.ArmorArcher, -1, false)]
    [TestCase(ArenaPieceKind.ArmorArcher, 1, true)]
    public void EnemyDashOnlyStopsASpearWhenItHitsBackArmor(ArenaPieceKind kind, int facing, bool armored)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: arena, peltastMask: 1);
        const int enemy = CoopWorld.GroundEnemy;
        world.FixtureActors[enemy] = new CoopWorld.Actor
        {
            Kind = kind, X = 150 * Scale, Y = 180 * Scale, Facing = facing,
            Dash = world.Tuning.Player.DodgeTicks, DashStarted = world.ActionTick + 1
        };
        ThrowSpearAt(world, enemy);
        world.Step(0, 0, seeking: false);
        Assert.That(world.Actors[enemy].Respawn == 0, Is.EqualTo(armored));
        Assert.That(world.Stats.Catches, Is.Zero);
        Assert.That(world.Arrows[0].Mode, Is.EqualTo(1));
        Assert.That(world.Arrows[0].Ricochet, Is.EqualTo(armored ? 1 : 0));
    }

    [Test]
    public void SpearHitsBowPlayerDuringArrowCatchStop()
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: arena, peltastMask: 1);
        world.FixtureActors[1].CatchStop = 3;
        ThrowSpearAt(world, 1);
        world.Step(0, 0, seeking: false);
        Assert.That(world.Stats.Hits, Is.EqualTo(1));
        Assert.That(world.Actors[1].Respawn, Is.Positive);
        Assert.That(world.Arrows[0].Ricochet, Is.Zero);
    }

    [TestCase(Dodge | Left)]
    [TestCase(Shoot | Left)]
    public void EquippedPeltastCanDeflectButCannotKeepASecondSpear(CoopInput input)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: arena, peltastMask: 3);
        if (input.HasFlag(Shoot))
            for (int i = 0; i < world.Tuning.Peltast.PerfectBlock.WindowTicks; i++) world.Step(0, input);
        ThrowSpearAt(world, 1, input.HasFlag(Shoot) ? 10 : 4);
        world.Step(0, input, seeking: false);
        Assert.That(world.Actors[1].Ammo, Is.EqualTo(1));
        Assert.That(world.Stats.Catches, Is.Zero);
        Assert.That(world.Stats.Hits, Is.Zero);
        Assert.That(world.Arrows[0].Ricochet, Is.EqualTo(1));
    }
}
