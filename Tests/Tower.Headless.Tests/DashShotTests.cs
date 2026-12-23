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

    [TestCase(Shoot, 0, 70)]
    [TestCase(ShootAlt, 1, 70)]
    [TestCase(Shoot | ShootAlt, 2, 396)]
    public void BufferedChakramLeavesTheMovingThrowerOnceAcrossRollback(CoopInput buttons, int press, int x)
    {
        var tuning = GameplayConfiguration.Current;
        var world = new CoopWorld(tuning with { Chakram = tuning.Chakram with { InventoryCapacity = 2 } },
            solo: true, arena: arena, chakramMask: 1);
        world.FixtureActors[0].X = x * S;
        for (int i = 0; i < 3; i++)
        {
            Step(world, Right | (i == 0 ? Dodge : 0) | (i == press ? buttons : 0));
            Assert.That(world.Stats.Shots, Is.Zero);
        }
        var before = world.Actors[0];
        var buffered = world.InitialSnapshot();
        void ThrowAndRun()
        {
            Step(world, Right);
            Assert.That(world.Sounds.HasFlag(WorldSound.ChakramRelease), Is.True);
            Assert.That(world.Actors[0].Dash, Is.Zero);
            Assert.That(world.Actors[0].Vx, Is.EqualTo(before.Vx));
            Assert.That(world.Actors[0].Cooldown, Is.EqualTo(tuning.Player.DodgeCooldownTicks));
            Assert.That(world.Chakrams[0].Vx, Is.EqualTo(tuning.Chakram.FlightSpeedPixelsPerSecond * S / 60));
            for (int i = 0; i < 26; i++) Step(world, Right);
            Assert.That((world.Stats.Shots, world.Stats.Catches, world.HeldChakrams(0)), Is.EqualTo((1, 0, 1)));
            Assert.That(world.Chakrams[0].Mode, Is.EqualTo(CoopWorld.ChakramMode.Flying));
            Assert.That(world.Chakrams[0].Cleared, Is.EqualTo(1));
            Assert.That(world.Arrows[0].Mode, Is.Zero);
        }
        ThrowAndRun();
        var end = world.InitialSnapshot();
        world.Load(buffered);
        ThrowAndRun();
        Assert.That(world.InitialSnapshot(), Is.EqualTo(end));
    }

    [TestCase(Shoot)]
    [TestCase(ShootAlt)]
    public void ChakramCanReleaseAnAimHeldBeforeTheDash(CoopInput button)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena, chakramMask: 1);
        Step(world, Left | button);
        Step(world, Right | Dodge | button);
        Step(world, button);
        Step(world, button);
        Step(world, 0);
        Assert.That(world.Stats.Shots, Is.EqualTo(1));
        Assert.That(world.Chakrams[0].Vx, Is.Negative);
        Assert.That(world.Actors[0].Vx, Is.Positive);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ChakramFiresOnPressDuringSlideOrAfterHyperJump(bool jump)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena, chakramMask: 1);
        Step(world, Right | Down | Dodge);
        if (jump) Step(world, Right | Jump);
        else for (int i = 0; i < 4; i++) Step(world, Right);
        Step(world, Up | Shoot);
        Assert.That(world.Stats.Shots, Is.EqualTo(1));
        Assert.That(world.Chakrams[0].Vy, Is.Negative);
        Assert.That(world.Actors[0].Vx, Is.Positive);
    }

    [Test]
    public void PointBlankFloorBounceCanReturnBeforeDashThrowClears()
    {
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena, chakramMask: 1);
        Step(world, Right | Dodge);
        Step(world, Down | Shoot);
        Step(world, 0);
        Step(world, 0);
        Assert.That(world.Chakrams[0].Cleared, Is.Zero);
        Step(world, 0);
        Assert.That(world.Sounds.HasFlag(WorldSound.ChakramRicochet), Is.True);
        Assert.That(world.Stats.Catches, Is.EqualTo(1));
        Assert.That(world.HeldChakrams(0), Is.EqualTo(1));
    }

    [Test]
    public void EmptyDashWaitsForAChakramCatchBeforeCounterThrowing()
    {
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena, chakramMask: 1);
        world.FixtureChakrams[0] = new()
        {
            Mode = CoopWorld.ChakramMode.Flying, Energy = 4, Cleared = 1, X = 110 * S, Y = 171 * S, Vx = -4 * S
        };
        Step(world, Right | Dodge);
        Step(world, Right);
        Step(world, Right);
        Step(world, Up | ShootAlt);
        Assert.That(world.Actors[0].Dash, Is.Positive);
        Assert.That(world.Stats.Shots, Is.Zero);
        Assert.That(world.Stats.Catches, Is.EqualTo(1));
        Step(world, Right);
        Assert.That(world.Actors[0].Dash, Is.Zero);
        Assert.That(world.Stats.Shots, Is.EqualTo(1));
        Assert.That(world.Chakrams[0].Vy, Is.Negative);
    }

    [Test]
    public void V69PlaybackStillIgnoresChakramDashTaps()
    {
        var old = GameplayConfiguration.ReplayTuning("F3B3ABEAB91D04839BBCDD09A5DFD77F1760D1D48A161BE4EE5EB58C24B354D7");
        var world = new CoopWorld(old, solo: true, arena: arena, chakramMask: 1);
        Step(world, Right | Dodge);
        Step(world, Right | ShootAlt);
        for (int i = 0; i < 28; i++) Step(world, Right);
        Assert.That(world.Stats.Shots, Is.Zero);
        Assert.That(world.HeldChakrams(0), Is.EqualTo(1));
    }

    [TestCase(Right, Right, 0)]
    [TestCase(Left, Left, 1)]
    [TestCase(Up, Up, 2)]
    [TestCase(Right | Up, Right | Up, 3)]
    [TestCase(Down, Up, 7)] // Stand up from a slide under the departing arrow.
    public void OutgoingDashShotNeverRegistersALaunchHit(CoopInput dash, CoopInput aim, int press)
    {
        var world = World();
        for (int tick = 0; tick <= press + 20; tick++)
        {
            Step(world, (tick == 0 ? dash | Dodge : 0) | (tick == press ? aim | Shoot : 0));
            Assert.That(world.Arrows[0].Mode, Is.Not.EqualTo(3), $"Pending self-hit on tick {tick + 1}");
        }
        Assert.That((world.Stats.Shots, world.Stats.Hits, world.Arrows[0].Mode), Is.EqualTo((1, 0, 1)));
    }

    [TestCase(70, false)]
    [TestCase(396, false)] // The tip wraps before the shooter.
    [TestCase(70, true)]
    public void DashShotClearsShooterAcrossRollback(int startX, bool spear)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena, peltastMask: spear ? 1 : 0);
        world.FixtureActors[0].X = startX * S;
        Step(world, Right | ShootAlt);
        Step(world, Right | Dodge | ShootAlt);
        for (int i = 0; i < 3; i++) Step(world, Right);
        Assert.That(world.Stats.Shots, Is.EqualTo(1));
        Assert.That(world.IsSpear(world.Arrows[0]), Is.EqualTo(spear));
        var restored = World();
        restored.Load(world.InitialSnapshot());
        for (int i = 0; i < 20; i++)
        {
            Step(world, Right);
            Step(restored, Right);
        }
        Assert.That(world.Stats.Hits, Is.Zero);
        Assert.That(world.Arrows[0].Cleared, Is.EqualTo(1));
        Assert.That(restored.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
    }

    [Test]
    public void FastFallingIntoASeparatedArrowStillHurts()
    {
        var room = new ArenaDefinition([
            new(ArenaPieceKind.Player1Spawn, 70, 180, 1, 1),
            new(ArenaPieceKind.Player2Spawn, 250, 180, 1, 1)
        ], wavesEnabled: false);
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: room);
        Step(world, Right | Down | Dodge);
        for (int i = 0; i < 6; i++) Step(world, Down);
        Step(world, Down | Shoot);
        for (int i = 0; i < 10; i++) Step(world, Down);
        Assert.That(world.Arrows[0].Cleared, Is.EqualTo(1));
        Assert.That(world.Stats.Hits, Is.Zero);
        for (int i = 0; i < 12; i++) Step(world, Down);
        Assert.That(world.Stats.Hits, Is.EqualTo(1));
    }

    [Test]
    public void DashShotCanHitAnotherPlayerWhileLeavingTheBow()
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: arena, playerCount: 2);
        world.FixtureActors[1].X = 100 * S;
        Step(world, Right | Dodge | Shoot);
        for (int i = 0; i < 4; i++) Step(world, Right);
        Assert.That((world.Arrows[0].Mode, world.Arrows[0].PendingTarget), Is.EqualTo((3, 1)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ImmediateClashCanSendADashShotBackIntoItsShooter(bool spear)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena, peltastMask: spear ? 1 : 0);
        Step(world, Right | Dodge | Shoot);
        for (int i = 0; i < 3; i++) Step(world, Right);
        var shot = world.Arrows[0];
        world.FixtureArrows[1] = new CoopWorld.Arrow
        {
            Mode = 1, Owner = 1, Kind = shot.Kind, Cleared = 1, X = shot.X + 3 * S, Y = shot.Y, Vx = -Launch(world)
        };
        var restored = World();
        restored.Load(world.InitialSnapshot());
        Step(world, Right);
        Step(restored, Right);
        Assert.That(world.Stats.Tinks, Is.EqualTo(1));
        Assert.That((world.Arrows[0].Mode, world.Arrows[0].PendingTarget), Is.EqualTo((3, 0)));
        for (int tick = 0; tick < world.Tuning.Player.HitGraceTicks; tick++)
        {
            Step(world, Right);
            Step(restored, Right);
        }
        Assert.That(world.Actors[0].Respawn, Is.Positive);
        Assert.That(world.InitialSnapshot(), Is.EqualTo(restored.InitialSnapshot()));
    }

    [Test]
    public void V60PlaybackPreservesTheOriginalDashShotSelfHit()
    {
        var old = GameplayConfiguration.ReplayTuning("565B973711AE4CFA22AC77E4F8CDBFBF6111000A7658160D83BAB47F0EB9ECFE");
        var world = new CoopWorld(old, solo: true, arena: arena);
        Step(world, Right | Dodge | Shoot);
        for (int i = 0; i < 7; i++) Step(world, Right);
        Assert.That(world.Stats.Hits, Is.EqualTo(1));
    }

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
