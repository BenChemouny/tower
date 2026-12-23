using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.ArenaPieceKind;
using static Tower.Simulation.CoopInput;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed class LaunchClearanceTests
{
    private const string V68 = "752BF124DF8E76C7483385C5FF4D7D5BF0E0D0581886CA4B102A0B49D0EBAB41";
    private static readonly ArenaDefinition room = new([
        new(Player1Spawn, 200, 180, 1, 1), new(Player2Spawn, 280, 180, 1, 1),
        new(SolidBlock, 0, 180, Width, 10)
    ], wavesEnabled: false);

    private static CoopWorld FallingArcher(ArenaPieceKind kind, int fallTicks, bool seeking, bool legacy = false)
    {
        var tuning = legacy ? GameplayConfiguration.ReplayTuning(V68) : GameplayConfiguration.Current;
        var world = new CoopWorld(tuning, solo: true, arena: room);
        while (world.ArcherTicksUntilShot(GroundEnemy) > fallTicks)
            world.Step(0, 0, seeking);
        world.FixtureActors[GroundEnemy] = new Actor
        {
            Kind = kind, X = 200 * Scale, Y = 61 * Scale, Facing = 1, Ammo = 2, Generation = 1, Health = 1
        };
        for (int i = 0; i < fallTicks; i++) world.Step(0, 0, seeking);
        Assert.That(world.Arrows[0].Owner, Is.EqualTo(GroundEnemy));
        Assert.That(world.Arrows[0].Vy, Is.GreaterThan(world.Actors[GroundEnemy].Vy));
        return world;
    }

    [TestCase(Archer, false)]
    [TestCase(Archer, true)]
    [TestCase(ArmorArcher, false)]
    [TestCase(ArmorArcher, true)]
    public void FallingShooterNeverTakesItsOutgoingArrow(ArenaPieceKind kind, bool seeking)
    {
        for (int fall = 1; fall <= 20; fall++)
        {
            var world = FallingArcher(kind, fall, seeking);
            for (int i = 0; i < 45; i++)
            {
                world.Step(0, 0, seeking);
                var shot = world.Arrows[0];
                Assert.That(shot.Mode == 3 && shot.PendingTarget == GroundEnemy, Is.False,
                    $"Self-hit after {fall} falling ticks at tick {world.Tick}");
            }
            Assert.That(world.Actors[GroundEnemy].Respawn, Is.Zero);
        }
    }

    [Test]
    public void ArcherCanHitPlayerWhileShaftStillOverlapsAcrossRollback()
    {
        var world = FallingArcher(ArmorArcher, 15, seeking: false);
        for (int i = 0; i < 30 && world.Arrows[0].Mode == 1; i++) world.Step(0, 0, false);
        var shot = world.Arrows[0];
        Assert.That((shot.Mode, shot.PendingTarget, shot.Cleared), Is.EqualTo((3, 0, 2)));
        var checkpoint = world.InitialSnapshot();
        var copy = new CoopWorld(world.Tuning, solo: true, arena: room);
        copy.Load(checkpoint);
        copy.Step(Dodge | Right, 0, false);
        Assert.That(copy.Stats.Catches, Is.EqualTo(1));
        copy.Load(checkpoint);
        for (int i = 0; i < 10; i++)
        {
            world.Step(0, 0, false);
            copy.Step(0, 0, false);
            Assert.That(copy.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
        }
        Assert.That(world.Actors[0].Respawn, Is.Positive);
        Assert.That(world.Actors[GroundEnemy].Respawn, Is.Zero);
        Assert.That(world.Stats.Hits, Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void EndOfBurstDoesNotArmAnOverlappingShot(bool spear)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: room, solo: true, peltastMask: spear ? 1 : 0);
        world.FixtureActors[0].Y = 35 * Scale;
        world.FixtureActors[0].Vy = world.Tuning.Player.FallSpeed;
        world.Step(Down | Shoot, 0, false);
        world.Step(0, 0, false);
        var shot = world.Arrows[0];
        Assert.That(world.IsSpear(shot), Is.EqualTo(spear));
        Assert.That(shot.Vy, Is.Positive);
        int burst = world.ProjectileTuning(shot).ArrowBurstTicks;
        for (int tick = 1; tick <= burst; tick++) world.Step(0, 0, false);
        Assert.That(world.Arrows[0].Age, Is.GreaterThan(burst));
        Assert.That(world.Arrows[0].Cleared, Is.EqualTo(2));
        for (int tick = 0; tick < 15; tick++) world.Step(0, 0, false);
        Assert.That(world.Arrows[0].Cleared, Is.EqualTo(1));
        Assert.That(world.Stats.Hits, Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PlayerShotStaysProtectedThroughPendingContact(bool spear)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: room, peltastMask: spear ? 3 : 0);
        world.FixtureActors[1].X = 212 * Scale;
        world.Step(Shoot | Right, 0, false);
        world.Step(0, 0, false);
        var shot = world.Arrows[0];
        Assert.That(world.IsSpear(shot), Is.EqualTo(spear));
        Assert.That((shot.Mode, shot.PendingTarget, shot.Cleared), Is.EqualTo((3, 1, 2)));
        var restored = new CoopWorld(world.Tuning, arena: room);
        restored.Load(world.InitialSnapshot());
        for (int i = 0; i < 12; i++)
        {
            world.Step(Right, 0, false);
            restored.Step(Right, 0, false);
            Assert.That(restored.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
        }
        Assert.That(world.Actors[1].Respawn, Is.Positive);
        Assert.That(world.Actors[0].Respawn, Is.Zero);
        Assert.That(world.Arrows[0].Cleared, Is.EqualTo(1));
    }

    [TestCase(Archer)]
    [TestCase(ArmorArcher)]
    public void ClashReturnsALethalArrowBeforeShaftSeparation(ArenaPieceKind kind)
    {
        var world = FallingArcher(kind, 15, seeking: false);
        var shot = world.Arrows[0];
        Assert.That(shot.Cleared, Is.EqualTo(2));
        world.FixtureArrows[1] = new Arrow
        {
            Mode = 1, Owner = 0, Cleared = 1, Kind = ProjectileKind.Arrow,
            X = shot.X, Y = shot.Y + 3 * Scale, Vy = -3 * Scale
        };
        var restored = new CoopWorld(world.Tuning, solo: true, arena: room);
        restored.Load(world.InitialSnapshot());
        for (int i = 0; i <= world.Tuning.Player.HitGraceTicks; i++)
        {
            world.Step(0, 0, false);
            restored.Step(0, 0, false);
            if (i == 0)
            {
                var rebound = world.Arrows[0];
                Assert.That((rebound.Ricochet, rebound.Cleared, rebound.Mode, rebound.PendingTarget),
                    Is.EqualTo((2, 1, 3, GroundEnemy)));
            }
            Assert.That(restored.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
        }
        Assert.That(world.Actors[GroundEnemy].Respawn, Is.Positive);
    }

    [Test]
    public void V68RetainsTheFallingArcherSelfHit()
    {
        var world = FallingArcher(Archer, 15, seeking: false, legacy: true);
        for (int i = 0; i <= world.Tuning.Player.HitGraceTicks; i++) world.Step(0, 0, false);
        Assert.That(world.Actors[GroundEnemy].Respawn, Is.Positive);
    }
}
