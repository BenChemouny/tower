using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Headless.Tests;

public sealed class DashShotTests
{
    private const int S = CoopWorld.Scale;
    private static readonly ArenaDefinition arena = new(new[]
    {
        new ArenaPiece(ArenaPieceKind.Player1Spawn, 70, 180, 1, 1),
        new ArenaPiece(ArenaPieceKind.Player2Spawn, 250, 180, 1, 1),
        new ArenaPiece(ArenaPieceKind.SolidBlock, 0, 180, CoopWorld.Width, 10)
    });

    private static CoopWorld World() => new(GameplayConfiguration.Current, solo: true, arena: arena);
    private static void Step(CoopWorld world, CoopInput input) => world.Step(input, 0, seeking: false);
    private static int Launch(CoopWorld world) => world.Tuning.Arrows.ArrowLaunchSpeed * S / 60;

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void StartupTapFiresOnFourthDashFrameEvenIfReleasedAndRewound(int pressTick)
    {
        var world = World();
        for (int tick = 0; tick < 3; tick++)
        {
            Step(world, Right | (tick == 0 ? Dodge : 0) | (tick == pressTick ? Shoot : 0));
            Assert.That(world.Stats.Shots, Is.Zero);
            Assert.That(CoopWorld.IsCatchProtected(world.Actors[0]), Is.True);
        }
        var before = world.Actors[0];
        var restored = World();
        restored.Load(world.InitialSnapshot());

        Step(world, 0);
        Step(restored, 0);
        Assert.That(restored.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
        Assert.Multiple(() =>
        {
            Assert.That(world.Stats.Shots, Is.EqualTo(1));
            Assert.That(world.Actors[0].Ammo, Is.EqualTo(before.Ammo - 1));
            Assert.That(world.Actors[0].X - before.X, Is.EqualTo(before.Vx));
            Assert.That(world.Actors[0].Vx, Is.EqualTo(before.Vx));
            Assert.That(world.Actors[0].Cooldown, Is.EqualTo(world.Tuning.Player.DodgeCooldownTicks));
            Assert.That(CoopWorld.IsCatchProtected(world.Actors[0]), Is.False);
            Assert.That(world.Arrows[0].Vx, Is.EqualTo(Launch(world) + before.Vx / 4));
        });
    }

    [Test]
    public void OppositeAimKeepsTheDashDirectionAndFiresOnPress()
    {
        var world = World();
        Step(world, Right | Up | Dodge);
        for (int i = 0; i < 3; i++)
            Step(world, 0);
        var before = world.Actors[0];

        Step(world, Left | ShootAlt);
        Assert.Multiple(() =>
        {
            Assert.That(world.Stats.Shots, Is.EqualTo(1));
            Assert.That(world.Actors[0].X - before.X, Is.EqualTo(before.Vx));
            Assert.That(world.Actors[0].Y - before.Y, Is.EqualTo(before.Vy));
            Assert.That(world.Arrows[0].Vx, Is.EqualTo(-Launch(world) + before.Vx / 4));
            Assert.That(world.Arrows[0].Vy, Is.EqualTo(before.Vy / 4));
        });
        Step(world, Left);
        Assert.That(world.Stats.Shots, Is.EqualTo(1), "Releasing the consumed button doesn't fire a second arrow.");
    }

    [Test]
    public void AimHeldBeforeDashCanFireOnRelease()
    {
        var world = World();
        Step(world, Left | ShootAlt);
        Step(world, Right | Dodge | ShootAlt);
        Step(world, ShootAlt);
        Step(world, ShootAlt);
        Step(world, 0);
        Assert.That(world.Stats.Shots, Is.EqualTo(1));
        Assert.That(world.Arrows[0].Vx, Is.LessThan(0));
        Assert.That(world.Actors[0].Vx, Is.GreaterThan(0));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void HyperJumpKeepsItsLaunchAndCanFireOnTheNextPress(bool airborne)
    {
        var world = World();
        if (airborne)
            world.FixtureActors[0].Y = 175 * S;
        Step(world, Right | Down | Dodge);
        if (airborne)
        {
            Assert.That(world.Actors[0].Slide, Is.Zero);
            Step(world, Right | Down);
        }
        Assert.That(world.Actors[0].Slide, Is.Not.Zero);
        Step(world, Right | Jump);
        var launch = world.Actors[0];
        Assert.That(launch.Dash, Is.Zero);
        Assert.That(launch.Vx, Is.GreaterThan(world.Tuning.Player.SuperJumpHorizontalSpeedPixelsPerSecond * S / 60));
        Assert.That(launch.Vy, Is.LessThan(0));

        Step(world, Right | Jump | Shoot);
        Assert.That(world.Stats.Shots, Is.EqualTo(1));
        Assert.That(world.Arrows[0].Vx, Is.EqualTo(Launch(world) + launch.Vx / 4));
        Assert.That(world.Arrows[0].Vy, Is.EqualTo(launch.Vy / 4));
        Assert.That(world.Actors[0].Vx, Is.GreaterThan(0));
        Assert.That(world.Actors[0].Vy, Is.LessThanOrEqualTo(0));
    }

    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(false, false)]
    public void CatchCounterShotFiresOnFirstActiveTick(bool pressDuringFreeze, bool pending)
    {
        var world = World();
        world.FixtureActors[0].Ammo = 0;
        world.FixtureArrows[0] = pending
            ? new CoopWorld.Arrow { Mode = 3, Owner = 1, PendingTarget = 0, PendingUntil = 2 }
            : new CoopWorld.Arrow { Mode = 1, Owner = 1, X = 77 * S, Y = 171 * S, Vx = -Launch(world) };
        Step(world, Right | Dodge);
        Assert.That(world.Stats.Catches, Is.EqualTo(1));
        Assert.That(world.Actors[0].Ammo, Is.EqualTo(1));
        for (int tick = 0; tick < world.Tuning.Player.CatchStopTicks; tick++)
        {
            Step(world, pressDuringFreeze && tick == 0 ? Right | Shoot : 0);
            Assert.That(world.Stats.Shots, Is.Zero);
        }
        var restored = World();
        restored.Load(world.InitialSnapshot());
        var input = pressDuringFreeze ? Right : Right | Shoot;
        Step(world, input);
        Step(restored, input);
        Assert.That(restored.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
        Assert.That(world.Stats.Shots, Is.EqualTo(1));
        Assert.That(world.Actors[0].Ammo, Is.Zero);
        Assert.That(world.Arrows[0].Vx, Is.EqualTo(Launch(world)));
    }

    [Test]
    public void DryAndStationaryHoldShotsLeaveTheDashActive()
    {
        var dry = World();
        dry.FixtureActors[0].Ammo = 0;
        Step(dry, Dodge);
        for (int i = 0; i < 3; i++)
            Step(dry, 0);
        Step(dry, Shoot);
        Assert.That(dry.Stats.Shots, Is.Zero);
        Assert.That(CoopWorld.IsCatchProtected(dry.Actors[0]), Is.True);

        var held = World();
        for (int i = 0; i <= held.Tuning.Player.DodgeTicks; i++)
            Step(held, Dodge);
        Step(held, Dodge | Shoot);
        Assert.That(held.Stats.Shots, Is.Zero);
        Assert.That(CoopWorld.IsCatchProtected(held.Actors[0]), Is.True);
    }

    [Test]
    public void BufferedShotRetriesWhileTheArrowPoolIsFullAndThenExpires()
    {
        foreach (int wait in new[] { 5, 6 })
        {
            var world = World();
            for (int i = 0; i < CoopWorld.ArrowCapacity; i++)
                world.FixtureArrows[i] = new CoopWorld.Arrow { Mode = 2, X = 250 * S, Y = 179 * S };
            Step(world, Dodge);
            Step(world, 0);
            Step(world, 0);
            Step(world, Shoot);
            Assert.That(CoopWorld.IsCatchProtected(world.Actors[0]), Is.True);
            for (int i = 1; i < wait; i++)
                Step(world, 0);
            world.FixtureArrows[0] = default;
            Step(world, 0);
            Assert.That(world.Stats.Shots, Is.EqualTo(wait == 5 ? 1 : 0));
        }
    }
}
