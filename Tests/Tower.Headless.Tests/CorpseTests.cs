using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Headless.Tests;

public sealed class CorpseTests
{
    private const int S = CoopWorld.Scale;
    private static readonly ArenaDefinition arena = new([
        new(ArenaPieceKind.Player1Spawn, 60, 160, 1, 1),
        new(ArenaPieceKind.Player2Spawn, 120, 160, 1, 1),
        new(ArenaPieceKind.SolidBlock, 0, 160, 420, 10),
        new(ArenaPieceKind.SolidBlock, 32, 60, 10, 100)
    ], wavesEnabled: false);

    [TestCase(true, 1)]
    [TestCase(false, 2)]
    public void FlyingEyeFlagControlsCarryAndPiercing(bool enabled, int expectedHits)
    {
        var tuning = GameplayConfiguration.Current with
        { CorpseRules = GameplayConfiguration.Current.CorpseRules with { FlyingEye = enabled } };
        var world = new CoopWorld(tuning, solo: true, arena: arena);
        for (int i = 0; i < 2; i++)
            world.FixtureActors[CoopWorld.FirstFlyer + i] = new CoopWorld.Actor
            {
                Kind = ArenaPieceKind.FlyingEye, Health = 1, X = (100 + 24 * i) * S, Y = 100 * S,
                StaggerUntil = 500, FlyerAttackTick = 500
            };
        world.FixtureArrows[0] = new CoopWorld.Arrow
        { Mode = 1, Owner = 0, X = 90 * S, Y = 95 * S, Vx = 3 * S, Cleared = 1 };
        for (int tick = 0; tick < 16; tick++) world.Step(0, 0, false);
        Assert.That(world.Stats.Hits, Is.EqualTo(expectedHits));
        Assert.That(world.Corpses[0].Phase == CoopWorld.CorpsePhase.Attached, Is.EqualTo(enabled));
    }

    [Test]
    public void CeilingPinFollowsMovingSupportPastLooseBodyLifetime()
    {
        var movingArena = new ArenaDefinition([
            new(ArenaPieceKind.Player1Spawn, 70, 180, 1, 1),
            new(ArenaPieceKind.Player2Spawn, 280, 180, 1, 1),
            new(ArenaPieceKind.SolidBlock, 0, 180, 420, 10),
            new(ArenaPieceKind.HorizontalPlatform, 150, 70, 80, 10, travel: 30)
        ], wavesEnabled: false);
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: movingArena);
        world.FixtureActors[CoopWorld.FirstFlyer] = new CoopWorld.Actor
        {
            Kind = ArenaPieceKind.FlyingEye, X = 200 * S, Y = 110 * S, Health = 1,
            StaggerUntil = 500, FlyerAttackTick = 500
        };
        world.FixtureArrows[0] = new CoopWorld.Arrow
        { Mode = 1, Owner = 0, X = 200 * S, Y = 116 * S, Vy = -3 * S, Cleared = 1 };
        for (int i = 0; i < 20; i++) world.Step(0, 0, false);
        Assert.That(world.Arrows[0].SupportTile, Is.EqualTo(1));
        int offset = world.Corpses[0].X - world.Tiles[0].X;
        for (int i = 0; i <= CoopWorld.CorpseLifetime; i++)
        {
            world.Step(0, 0);
            Assert.That(world.Corpses[0].Phase, Is.EqualTo(CoopWorld.CorpsePhase.Attached));
            Assert.That(world.Corpses[0].X - world.Tiles[0].X, Is.EqualTo(offset));
        }
    }

    [Test]
    public void WrappedCarryPinsThenReleasesOnceAcrossRollback()
    {
        // Allow enough time after pickup to check the final bounce and resting pose.
        var tuning = GameplayConfiguration.Current with
        { CorpseRules = GameplayConfiguration.Current.CorpseRules with { Fade = new() { DelayTicks = 60 } } };
        var world = new CoopWorld(tuning, solo: true, arena: arena);
        int target = CoopWorld.FirstFlyer;
        world.FixtureActors[target] = new CoopWorld.Actor
        {
            Kind = ArenaPieceKind.FlyingEye, Health = 1, X = 416 * S, Y = 100 * S,
            PatrolX = 416 * S, PatrolY = 100 * S, StaggerUntil = 500
        };
        world.FixtureArrows[0] = new CoopWorld.Arrow
        { Mode = 1, Owner = 0, X = 410 * S, Y = 95 * S, Vx = 3 * S, Cleared = 1 };
        for (int tick = 0; tick < 32; tick++) world.Step(0, 0, false);
        Assert.That(world.Arrows[0].Mode, Is.EqualTo(2));
        var pinned = world.Corpses[0];
        Assert.That(pinned.Phase, Is.EqualTo(CoopWorld.CorpsePhase.Attached));
        Assert.That(pinned.X, Is.InRange(0, 32 * S));

        // Reuse the enemy slot before retrieving the arrow.
        world.FixtureActors[target] = new CoopWorld.Actor
        { Kind = ArenaPieceKind.BellEye, Generation = 2, Respawn = int.MaxValue };
        Assert.That(world.UsesCorpse(target), Is.False);
        ref var player = ref world.FixtureActors[0];
        player.X = pinned.X;
        player.Y = pinned.Y + 8 * S;
        player.Ammo = world.Tuning.Player.ArrowInventoryCapacity;
        world.Step(0, 0);
        Assert.That(world.Stats.Pickups, Is.Zero);
        player.Ammo--;
        byte[] before = world.InitialSnapshot();
        byte[] Advance()
        {
            world.Step(0, 0);
            Assert.That(world.Stats.Pickups, Is.EqualTo(1));
            Assert.That(world.Arrows[0].Mode, Is.Zero);
            for (int i = 0; i < 50; i++) world.Step(0, 0);
            var loose = world.Corpses.ToArray().Single(c => c.Phase != CoopWorld.CorpsePhase.None);
            Assert.That(loose.Born, Is.EqualTo(pinned.Born), "Pickup must preserve the defeat tick for fading.");
            Assert.That(loose.Kind, Is.EqualTo(ArenaPieceKind.FlyingEye));
            Assert.That(loose.Phase, Is.EqualTo(CoopWorld.CorpsePhase.Resting));
            Assert.That(loose.Y / S, Is.InRange(151, 152));
            return world.InitialSnapshot();
        }
        var expected = Advance();
        world.Load(before);
        Assert.That(Advance(), Is.EqualTo(expected));
        for (int i = 0; i < CoopWorld.CorpseLifetime; i++) world.Step(0, 0);
        Assert.That(world.Corpses.ToArray().All(c => c.Phase == CoopWorld.CorpsePhase.None), Is.True);
    }
}
