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

    [TestCase(47, false)]
    [TestCase(48, false)]
    [TestCase(49, false)]
    [TestCase(49, true)]
    public void SelfHitSpearReturnsAfterRespawnInAnOpenLane(int version, bool dodge)
    {
        const string v47 = "110CDE0221027F41C47D54EB94EA611FA37F1C51813673C9B07F642DBBA5F912";
        const string v48 = "58CF8C617F66166905E04B44B0E3774F735B74F121CF9241B34A95AF7F14AFAC";
        var tuning = version switch
        {
            47 => GameplayConfiguration.ReplayTuning(v47),
            48 => GameplayConfiguration.ReplayTuning(v48),
            _ => GameplayConfiguration.Current
        };
        var open = new ArenaDefinition([
            new(ArenaPieceKind.Player1Spawn, 60, 160, 1, 1),
            new(ArenaPieceKind.Player2Spawn, 80, 160, 1, 1),
            new(ArenaPieceKind.SolidBlock, 0, 160, 100, 10)
        ], wavesEnabled: false);
        var world = new CoopWorld(tuning, solo: true, arena: open, peltastMask: 1);
        ref var player = ref world.FixtureActors[0];
        player.X = 200 * S;
        player.Ammo = 0;
        world.FixtureArrows[0] = new CoopWorld.Arrow
        {
            Mode = 1, Kind = CoopWorld.ProjectileKind.Spear, Owner = 0, Age = 30,
            X = player.X, Y = player.Y - 10 * S, Vy = 4 * S, Cleared = 1
        };
        for (int tick = 0; tick < 130; tick++) world.Step(0, 0, false);
        Assert.That(world.Stats.Respawns, Is.EqualTo(1));
        Assert.That(world.Stats.Wraps, Is.GreaterThanOrEqualTo(2));
        Assert.That(player.Ammo, Is.Zero);
        player.X = world.Arrows[0].X;
        player.Y = world.Arrows[0].Y + 8 * S;
        world.Step(dodge ? CoopInput.Dodge | CoopInput.Right : 0, 0, false);
        for (int i = 0; i < tuning.Player.HitGraceTicks; i++) world.Step(0, 0, false);
        Assert.That(world.Stats.Hits, Is.EqualTo(version == 49 && !dodge ? 2 : 1));
        Assert.That(world.Stats.Catches, Is.EqualTo(dodge ? 1 : 0));
        Assert.That(world.Stats.Pickups, Is.EqualTo(version == 48 ? 1 : 0));
        Assert.That(player.Ammo, Is.EqualTo(version == 48 || dodge ? 1 : 0));
        Assert.That(world.Arrows[0].Mode, Is.EqualTo(player.Ammo == 0 ? 1 : 0));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReflectedArrowCanHitOrBeCaughtAcrossFadeAndRollback(bool lateCatch)
    {
        var tuning = GameplayConfiguration.Current with
        { CorpseRules = GameplayConfiguration.Current.CorpseRules with { Fade = new() { DelayTicks = 6, DurationTicks = 3 } } };
        var world = new CoopWorld(tuning, arena: arena, peltastMask: 2);
        world.FixtureActors[CoopWorld.FirstFlyer] = new CoopWorld.Actor
        {
            Kind = ArenaPieceKind.FlyingEye, Health = 1, X = 200 * S, Y = 105 * S,
            StaggerUntil = 500, FlyerAttackTick = 500
        };
        world.FixtureArrows[0] = new CoopWorld.Arrow
        {
            Mode = 1, Kind = CoopWorld.ProjectileKind.Arrow, OriginalOwner = CoopWorld.GroundEnemy,
            Owner = 1, X = 200 * S, Y = 100 * S, Vy = 3 * S, Cleared = 1
        };
        for (int tick = 0; tick < 8; tick++) world.Step(0, 0, false);
        Assert.That(world.Corpses[0].Phase, Is.EqualTo(CoopWorld.CorpsePhase.Attached));
        ref var player = ref world.FixtureActors[0];
        player.Ammo = 0;
        player.X = world.Arrows[0].X;
        player.Y = world.Arrows[0].Y + 8 * S;
        world.Step(0, 0, false);
        Assert.That(player.Ammo, Is.Zero);
        Assert.That(world.Arrows[0].Mode, Is.EqualTo(3));
        var before = world.InitialSnapshot();
        byte[] Advance()
        {
            world.Step(lateCatch ? CoopInput.Dodge | CoopInput.Left : 0, 0, false);
            for (int i = 1; i < tuning.Player.HitGraceTicks; i++) world.Step(0, 0, false);
            Assert.That(world.Stats.Pickups, Is.Zero);
            Assert.That(world.Stats.Catches, Is.EqualTo(lateCatch ? 1 : 0));
            Assert.That(world.Stats.Hits, Is.EqualTo(lateCatch ? 1 : 2));
            Assert.That(world.Corpses[0].Phase, Is.EqualTo(lateCatch ? CoopWorld.CorpsePhase.None : CoopWorld.CorpsePhase.Attached));
            return world.InitialSnapshot();
        }
        var after = Advance();
        world.Load(before);
        Assert.That(Advance(), Is.EqualTo(after));
    }

    [TestCase(30, true)]
    [TestCase(70, false)]
    public void OnlyVisiblePinsExtendPickupRangeAndLossOfSupportAllowsRecovery(int ticks, bool visible)
    {
        var breakable = new ArenaDefinition([
            new(ArenaPieceKind.Player1Spawn, 60, 160, 1, 1),
            new(ArenaPieceKind.Player2Spawn, 80, 160, 1, 1),
            new(ArenaPieceKind.SolidBlock, 0, 160, 100, 10),
            new(ArenaPieceKind.BreakableBlock, 180, 130, 50, 10)
        ], wavesEnabled: false);
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: breakable);
        world.FixtureActors[CoopWorld.FirstFlyer] = new CoopWorld.Actor
        {
            Kind = ArenaPieceKind.FlyingEye, Health = 1, X = 205 * S, Y = 105 * S,
            StaggerUntil = 500, FlyerAttackTick = 500
        };
        world.FixtureArrows[0] = new CoopWorld.Arrow
        { Mode = 1, Owner = 0, X = 200 * S, Y = 100 * S, Vy = 3 * S, Cleared = 1 };
        for (int tick = 0; tick < ticks; tick++) world.Step(0, 0, false);
        Assert.That(world.Arrows[0].SupportTile, Is.EqualTo(1));
        ref var player = ref world.FixtureActors[0];
        player.Ammo = 0;
        player.X = 212 * S; // Within reach of the body only.
        player.Y = 130 * S;
        world.Step(0, 0, false);
        Assert.That(player.Ammo, Is.EqualTo(visible ? 1 : 0));
        if (visible) return;

        world.FixtureTiles[0].Mode = 3;
        world.Step(0, 0, false);
        Assert.That(world.Arrows[0].Mode, Is.EqualTo(1));
        player.X = world.Arrows[0].X;
        world.Step(0, 0, false);
        Assert.That(player.Ammo, Is.EqualTo(1));
        Assert.That(world.Stats.Pickups, Is.EqualTo(1));
        Assert.That(world.Arrows[0].Mode, Is.Zero);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void FlyingEyeCarryDoesNotPreventASecondHit(bool enabled)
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
        Assert.That(world.Stats.Hits, Is.EqualTo(2));
        if (enabled)
        {
            Assert.That(world.Corpses[0].Target, Is.EqualTo(CoopWorld.FirstFlyer + 1));
            Assert.That(world.Corpses.ToArray().Count(c => c.Phase != CoopWorld.CorpsePhase.None), Is.EqualTo(2));
        }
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
