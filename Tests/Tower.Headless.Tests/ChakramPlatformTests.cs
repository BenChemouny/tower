using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.ArenaPieceKind;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed class ChakramPlatformTests
{
    private static CoopWorld Create(ArenaPieceKind kind, bool flipped = false, GameplayTuning tuning = null)
    {
        var arena = new ArenaDefinition([
            new(Player1Spawn, 30, 212, 1, 1), new(Player2Spawn, 310, 212, 1, 1),
            new(SolidBlock, 0, 212, 420, 28),
            new(kind, 120, 130, 70, 10, travel: ArenaDefinition.IsMoving(kind) ? 60 : 0, flipped: flipped)
        ], wavesEnabled: false);
        return new CoopWorld(tuning ?? GameplayConfiguration.Current, solo: true, arena: arena, chakramMask: 1);
    }

    private static void Drop(CoopWorld world, int gap)
    {
        var tile = world.Tiles[0];
        world.FixtureChakrams[0] = new Chakram
        {
            Mode = ChakramMode.Exhausted, X = tile.X + 35 * Scale,
            Y = tile.Y - world.ChakramRadius * Scale - gap, IgnoreActor = -1, Cleared = 1
        };
    }

    [TestCase(HorizontalPlatform, false)]
    [TestCase(HorizontalPlatform, true)]
    [TestCase(VerticalPlatform, false)]
    [TestCase(VerticalPlatform, true)]
    public void LandingAndReversalReproduceAcrossRollback(ArenaPieceKind kind, bool flipped)
    {
        var world = Create(kind, flipped);
        Drop(world, 9 * Scale);
        var before = world.InitialSnapshot();
        for (int i = 0; i < 24; i++) world.Step(0, 0);
        var landed = world.InitialSnapshot();
        int offsetX = world.Chakrams[0].X - world.Tiles[0].X;
        var restored = Create(kind, flipped);
        restored.Load(landed);
        for (int tick = 0; tick < 250; tick++)
        {
            world.Step(0, 0);
            restored.Step(0, 0);
            var ring = world.Chakrams[0];
            var tile = world.Tiles[0];
            Assert.That((ring.X, ring.Y, ring.Vx, ring.Vy),
                Is.EqualTo((tile.X + offsetX, tile.Y - world.ChakramRadius * Scale - 1, 0, 0)));
            Assert.That(restored.Chakrams[0], Is.EqualTo(ring));
        }
        Assert.That(restored.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
        // Roll the same instance back past first contact to clear the future support.
        restored.Load(before);
        for (int i = 0; i < 24; i++) restored.Step(0, 0);
        Assert.That(restored.InitialSnapshot(), Is.EqualTo(landed));
    }

    [Test]
    public void RisingPlatformInterceptsRingBetweenProjectileSteps()
    {
        var world = Create(VerticalPlatform, true);
        Drop(world, Scale / 2);
        for (int i = 0; i < 60; i++) world.Step(0, 0);
        Assert.That(world.Chakrams[0].Y, Is.EqualTo(world.Tiles[0].Y - world.ChakramRadius * Scale - 1));
    }

    [Test]
    public void MissingSupportReleasesRingAndRollbackRestoresAttachment()
    {
        var world = Create(BreakableBlock);
        Drop(world, 1);
        world.Step(0, 0);
        var saved = world.InitialSnapshot();
        int y = world.Chakrams[0].Y;
        world.FixtureTiles[0].Mode = 3;
        world.Step(0, 0);
        Assert.That(world.Chakrams[0].Y, Is.GreaterThan(y));
        world.Load(saved);
        world.Step(0, 0);
        Assert.That(world.Chakrams[0].Y, Is.EqualTo(y));
    }

    [Test]
    public void FallingPlatformCarriesRingUntilItBreaksThenGravityResumes()
    {
        var world = Create(FallingPlatform);
        Drop(world, 1);
        world.Step(0, 0);
        world.FixtureTiles[0].Mode = 2;
        for (int i = 0; i < 60 && world.Tiles[0].Mode != 3; i++)
        {
            world.Step(0, 0);
            if (world.Tiles[0].Mode != 3)
                Assert.That(world.Chakrams[0].Y, Is.EqualTo(world.Tiles[0].Y - world.ChakramRadius * Scale - 1));
        }
        Assert.That(world.Tiles[0].Mode, Is.EqualTo(3));
        Assert.That(world.Chakrams[0].Vy, Is.Positive);
    }

    [Test]
    public void FlyingRingStillBouncesOffThePlatform()
    {
        var world = Create(VerticalPlatform, true);
        Drop(world, 1);
        ref var ring = ref world.FixtureChakrams[0];
        ring.Mode = ChakramMode.Flying;
        ring.Vy = 4 * Scale;
        ring.Energy = 3;
        world.Step(0, 0);
        Assert.That(ring.Energy, Is.EqualTo(2));
        Assert.That(ring.Vy, Is.Negative);
    }

    [Test]
    public void CarriedRingCanBeRecoveredAndReused()
    {
        var world = Create(HorizontalPlatform);
        Drop(world, 1);
        for (int i = 0; i < 20; i++) world.Step(0, 0);
        world.FixtureActors[0].X = world.Chakrams[0].X;
        world.FixtureActors[0].Y = world.Tiles[0].Y;
        world.Step(0, 0);
        Assert.That(world.Chakrams[0].Mode, Is.EqualTo(ChakramMode.Held));
        Assert.That(world.Stats.Catches, Is.EqualTo(1));
        Drop(world, 40 * Scale);
        world.Step(0, 0);
        Assert.That(world.Chakrams[0].Vy, Is.Positive);
    }

    [Test]
    public void OwnerColorRecordingKeepsV45LayoutAndOldMotion()
    {
        var tuning = GameplayConfiguration.ReplayTuning("72734482AC3EB24827875D92E1E1871B7CB3B8408D59DB9A8B5785FADF285ECB");
        var world = Create(HorizontalPlatform, tuning: tuning);
        Drop(world, 1);
        int x = world.Chakrams[0].X;
        Assert.That(world.SnapshotSize, Is.EqualTo(18_856));
        for (int i = 0; i < 20; i++) world.Step(0, 0);
        Assert.That(world.Chakrams[0].X, Is.EqualTo(x));
    }
}
