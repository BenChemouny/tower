using System;
using System.Linq;
using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Session.Playback;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Headless.Tests;

public class ChakramTests
{
    private static ArenaDefinition Arena(params ArenaPiece[] extra) => new(new ArenaPiece[] {
        new(ArenaPieceKind.Player1Spawn,115,180,1,1), new(ArenaPieceKind.Player2Spawn,190,180,1,1),
        new(ArenaPieceKind.SolidBlock,0,180,420,22)
    }.Concat(extra), wavesEnabled: false);

    [TestCase(Shoot, false)]
    [TestCase(ShootAlt, false)]
    [TestCase(ShootAlt, true)]
    [TestCase(Shoot | ShootAlt, false)]
    public void UnderneathBellEyeBouncesOnceAndOnlyHurtsWhenExposed(CoopInput button, bool armored)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: Arena(), chakramMask: 1);
        ref var boss = ref world.FixtureActors[CoopWorld.BellEye];
        boss = new()
        {
            Kind = ArenaPieceKind.BellEye, Health = 3, Facing = 1,
            X = 115 * CoopWorld.Scale, Y = 125 * CoopWorld.Scale,
            PatrolX = 115 * CoopWorld.Scale, PatrolY = 125 * CoopWorld.Scale,
            StaggerUntil = 200, FlyerAttackTick = 200,
            BellEyeRecoveryStart = armored ? 1 - world.Tuning.Enemies.BellEye.EyeClosingTicks : 0
        };
        world.Step(button | Up, 0);
        Assert.That(world.Actors[0].Aiming, Is.EqualTo((int)button));
        world.Step(0, 0);
        for (int tick = 0; tick < 18 && world.Chakrams[0].Energy == 6; tick++) world.Step(0, 0);
        var ring = world.Chakrams[0];
        Assert.That(world.Stats.Shots, Is.EqualTo(1));
        Assert.That(ring.Vy, Is.Positive);
        Assert.That(ring.Energy, Is.EqualTo(5));
        Assert.That(boss.Health, Is.EqualTo(armored ? 3 : 2));
        Assert.That(ring.Controller, Is.EqualTo(0));
        world.Step(0, 0);
        Assert.That(world.Chakrams[0].Energy, Is.EqualTo(5));
    }

    [Test]
    public void FourPlayerRedirectsPreserveControlAcrossRollback()
    {
        var arena = Arena(new(ArenaPieceKind.Player3Spawn, 250, 180, 1, 1),
            new(ArenaPieceKind.Player4Spawn, 310, 180, 1, 1));
        var world = new CoopWorld(GameplayConfiguration.Current, playerCount: 4, arena: arena, chakramMask: 1);
        world.Step([ShootAlt | Right, 0, 0, 0]);
        for (int i = 0; i < 5; i++) world.Step([0, 0, 0, 0]);
        foreach (int player in new[] { 1, 2, 3, 1 })
        {
            var ring = world.Chakrams[0];
            world.FixtureArrows[0] = new()
            {
                Mode = 1, Owner = player, Cleared = 1, X = ring.X, Y = ring.Y, Vx = 4 * CoopWorld.Scale
            };
            world.Step([0, 0, 0, 0], false);
            Assert.That(world.Chakrams[0].Controller, Is.Zero);
        }
        var restored = new CoopWorld(world.Tuning, playerCount: 4, arena: arena);
        restored.Load(world.InitialSnapshot());
        Assert.That(restored.Chakrams[0].Energy, Is.EqualTo(world.Tuning.Chakram.Ricochets - 4));
        Assert.That(restored.Chakrams[0].AimStart, Is.Zero);
        Assert.That(restored.Chakrams[0].Controller, Is.Zero);
    }

    [Test]
    public void ArrowRedirectChangesDirectionWithoutStealingControl()
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: Arena(), chakramMask: 1);
        world.Step(Shoot | Right, 0);
        world.Step(0, 0);
        for (int i = 0; i < 4; i++) world.Step(0, 0);
        var ring = world.Chakrams[0];
        world.FixtureArrows[0] = new()
        {
            Mode = 1, Owner = 1, OwnerGeneration = world.Actors[1].Generation, Cleared = 1,
            X = ring.X, Y = ring.Y, Vy = -4 * CoopWorld.Scale
        };
        world.Step(0, 0, false);
        ring = world.Chakrams[0];
        Assert.That((ring.Controller, ring.Energy), Is.EqualTo((0, world.Tuning.Chakram.Ricochets - 1)));
        Assert.That(ring.Vy, Is.Negative);
        Assert.That(world.Arrows[0].Ricochet, Is.EqualTo(2));
    }

    [Test]
    public void SimultaneousCornerContactCostsOneRicochet()
    {
        // A diagonal throw from (115,171) reaches the wall and ceiling in the same substep.
        var pieces = new ArenaPiece[] {
            new(ArenaPieceKind.SolidBlock, 146, 100, 10, 80),
            new(ArenaPieceKind.SolidBlock, 65, 130, 95, 10)
        };
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: Arena(pieces), chakramMask: 1);
        world.Step(Shoot | Right | Up, 0);
        world.Step(0, 0);
        for (int i = 0; i < 20 && world.Chakrams[0].Energy == 6; i++) world.Step(0, 0);
        var ring = world.Chakrams[0];
        Assert.That(ring.Energy, Is.EqualTo(5));
        Assert.That(ring.Vx, Is.Negative);
        Assert.That(ring.Vy, Is.Positive);
        world.Step(0, 0);
        Assert.That(world.Chakrams[0].Energy, Is.EqualTo(5));
    }

    [TestCase(0, 2)]
    [TestCase(3, 4)]
    [TestCase(5, 6)]
    [TestCase(8, 8)]
    [TestCase(12, 3)]
    [TestCase(-12, 5)]
    public void ConfiguredSpeedRadiusAndSpinDetermineFirstWallContact(int degrees, int radius)
    {
        var settings = new ChakramTuning
        {
            FlightSpeedPixelsPerSecond = 180, CollisionRadiusPixels = radius,
            Ricochets = 3, SpinAngleDegrees = degrees
        };
        var arena = Arena(new ArenaPiece(ArenaPieceKind.SolidBlock, 155, 60, 10, 120));
        var world = new CoopWorld(GameplayConfiguration.Current with { Chakram = settings },
            solo: true, arena: arena, chakramMask: 1);
        world.Step(Shoot | Right, 0);
        world.Step(0, 0);
        Assert.That((world.Chakrams[0].Energy, world.Chakrams[0].Vx), Is.EqualTo((3, 3 * CoopWorld.Scale)));
        for (int i = 0; i < 20 && world.Chakrams[0].Energy == 3; i++) world.Step(0, 0);
        var ring = world.Chakrams[0];
        Assert.That(ring.Energy, Is.EqualTo(2));
        Assert.That(ring.X / (double)CoopWorld.Scale, Is.InRange(154.0 - radius, 155.0 - radius));
        Assert.That(Math.Atan2(-ring.Vy, -ring.Vx) * 180 / Math.PI, Is.EqualTo(degrees).Within(.12));
        world.Step(0, 0);
        Assert.That(world.Chakrams[0].Energy, Is.EqualTo(2), "Leaving the wall costs no additional energy.");
    }

    [Test]
    public void SingleRicochetExhaustsAndCatchRefillsToConfiguredBudget()
    {
        var arena = Arena(new ArenaPiece(ArenaPieceKind.SolidBlock, 155, 60, 10, 120));
        var tuning = GameplayConfiguration.Current with { Chakram = new() { Ricochets = 1 } };
        var world = new CoopWorld(tuning, solo: true, arena: arena, chakramMask: 1);
        world.Step(Shoot | Right, 0);
        world.Step(0, 0);
        for (int i = 0; i < 15 && world.Chakrams[0].Mode == CoopWorld.ChakramMode.Flying; i++) world.Step(0, 0);
        Assert.That(world.Chakrams[0].Mode, Is.EqualTo(CoopWorld.ChakramMode.Exhausted));
        world.FixtureActors[0].X = world.Chakrams[0].X;
        world.Step(0, 0);
        Assert.That((world.Chakrams[0].Mode, world.Chakrams[0].Energy), Is.EqualTo((CoopWorld.ChakramMode.Held, 1)));
    }

    [Test]
    public void DeployedChakramPreventsDuplicateThrowsAndBowPickupAcrossRespawn()
    {
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: Arena(), chakramMask: 1);
        Assert.That(world.Actors[0].Ammo, Is.Zero);
        world.Step(Shoot | Right, 0);
        world.Step(0, 0);
        world.FixtureArrows[0] = new() { Mode = 2, Rest = 12, Owner = 0, X = world.Actors[0].X,
            Y = world.Actors[0].Y - 4 * CoopWorld.Scale };
        world.Step(ShootAlt, 0);
        world.Step(0, 0);
        Assert.That((world.Stats.Shots, world.Actors[0].Ammo, world.Arrows[0].Mode), Is.EqualTo((1, 0, 2)));
        world.FixtureActors[0].Respawn = world.ActionTick + 1;
        world.Step(0, 0);
        Assert.That((world.Actors[0].Respawn, world.Actors[0].Ammo, world.Chakrams[0].Mode),
            Is.EqualTo((0, 0, CoopWorld.ChakramMode.Flying)));
    }

    [Test]
    public void PartialConfigurationPreservesOriginalSpinAndMissingFieldDefaults()
    {
        var partial = ConfigFile.DeserializeWithDefaults("""{"Ricochets":9}""",
            ConfigJson.Default.ChakramTuning, new ChakramTuning());
        Assert.That((partial.FlightSpeedPixelsPerSecond, partial.CollisionRadiusPixels, partial.Ricochets),
            Is.EqualTo((240, 4, 9)));
        Assert.That(partial.CompileSpin(), Is.EqualTo((0, 50_000)));
    }

    [Test]
    public void LegacyPairedBowReplayOwnArrowRedirectsBetweenTwoDefeatsAndOneCatchWithIdenticalResimulation()
    {
        var world = new CoopWorld(GameplayConfiguration.ReplayTuning("5F69EF731AEEB6A5FB4797CEF52BD1D094F2E6F9056295EAE2F993D23C7F66DD"), solo: true, arena: Arena(), chakramMask: 1);
        for (int j = 0; j < 2; j++)
        {
            int x = (185 + 55 * j) * CoopWorld.Scale;
            world.FixtureActors[4 + j] = new()
            {
                Kind = ArenaPieceKind.Archer,
                Facing = -1,
                Health = 1,
                StaggerUntil = 1000,
                X = x,
                Y = 180 * CoopWorld.Scale,
                PatrolX = x
            };
        }
        var copy = new CoopWorld(world.Tuning, solo: true, arena: world.Arena);
        int kills = 0, redirects = 0, catches = 0;
        for (int i = 0; i < 130; i++)
        {
            var input = i < 22 ? Shoot | Right : i >= 30 && i < 41 ? ShootAlt | Right : 0;
            world.Step(input, 0, false);
            if (i == 41) copy.Load(world.InitialSnapshot());
            if (i > 41)
            {
                copy.Step(input, 0, false);
                Assert.That(copy.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
            }
            kills += world.Impacts.Count(hit => hit.Kind == ImpactKind.Defeat && hit.Source == 0);
            if (world.Impacts.Any(hit => hit.Kind == ImpactKind.ChakramRicochet) &&
                world.Chakrams[0].Vx > 0 && world.Arrows[0].Ricochet == 2) redirects++;
            if (world.Sounds.HasFlag(WorldSound.Catch)) catches++;
        }
        Assert.That((kills, redirects, catches), Is.EqualTo((2, 1, 1)));
        Assert.That(world.Chakrams[0].Mode, Is.EqualTo(CoopWorld.ChakramMode.Held));
        world.Step(Shoot | Up, 0);
        world.Step(0, 0);
        Assert.That(world.Chakrams[0].Energy, Is.EqualTo(world.Tuning.Chakram.Ricochets));
        Assert.That(world.Chakrams[0].Vy, Is.LessThan(0));
    }

    [TestCase(115, 204)]
    [TestCase(115, 209)]
    [TestCase(375, 44)]
    public void SpearReflectsRingOnceAndKeepsItsTrajectory(int left, int right)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: Arena(), peltastMask: 2, chakramMask: 1);
        var legacy = new CoopWorld(GameplayConfiguration.ReplayTuning(
            "B4ABDD3E1E90E30CD60BB8E7C8E2E8DD18AB4A7329AE458C9E3C87DAFDA78A54"),
            arena: world.Arena, peltastMask: 2, chakramMask: 1);
        foreach (var sim in new[] { world, legacy })
        {
            sim.FixtureActors[0].X = left * CoopWorld.Scale;
            sim.FixtureActors[1].X = right * CoopWorld.Scale;
            sim.Step(Shoot | Right, Shoot | Left, false);
        }
        var restored = new CoopWorld(world.Tuning, arena: world.Arena);
        for (int i = 0; i < 17; i++)
        {
            if (i == 8) restored.Load(world.InitialSnapshot());
            world.Step(0, 0, false);
            legacy.Step(0, 0, false);
            var spear = world.Arrows[0];
            // The old stationary launch recorded only tip clearance.
            if (spear.Cleared == 2) spear.Cleared = 1;
            Assert.That(spear, Is.EqualTo(legacy.Arrows[0]));
            if (i >= 8)
            {
                restored.Step(0, 0, false);
                Assert.That(restored.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
            }
        }
        Assert.That(legacy.Chakrams[0].Vx, Is.Positive);
        var ring = world.Chakrams[0];
        Assert.That(ring.Vx, Is.Negative);
        Assert.That((ring.Controller, ring.Energy, world.Stats.Tinks), Is.EqualTo((0, 5, 1)));
    }

    [TestCase(1)]
    [TestCase(2)]
    public void PointBlankBounceReturnsActiveOrExhaustedRingAtFullEnergy(int energy)
    {
        var tuning = GameplayConfiguration.Current with { Chakram = new() { Ricochets = energy } };
        var world = new CoopWorld(tuning, solo: true, arena: Arena(
            new ArenaPiece(ArenaPieceKind.SolidBlock, 122, 100, 10, 80)), chakramMask: 1);
        world.Step(Shoot | Right, 0);
        world.Step(0, 0);
        Assert.That(world.Stats.Catches, Is.EqualTo(1));
        Assert.That(world.Stats.Hits, Is.Zero);
        Assert.That(world.IsTangible(0), Is.True);
        Assert.That(world.Chakrams[0].Mode, Is.EqualTo(CoopWorld.ChakramMode.Held));
        Assert.That(world.Chakrams[0].Energy, Is.EqualTo(energy));
    }

    [TestCase("6ADE9DF7F6EBF85A7C6E1F55B0B4198C9F5E40CB7283B50228FFE0F82F433DF7", 0, 0)] // v49
    [TestCase("FF80B8D65EF62C26014C312254CAB0DABFB777C0478DD7BA59BDDE0E3FE62849", 2, 0)] // v58
    [TestCase(null, 1, 1)]
    public void TeammateHitAndThrowerReturnFollowRecordedRulesAcrossRollback(string fingerprint, int hits, int catches)
    {
        var tuning = fingerprint == null ? GameplayConfiguration.Current : GameplayConfiguration.ReplayTuning(fingerprint);
        var world = new CoopWorld(tuning, arena: Arena(), chakramMask: 1);
        world.Step(Shoot | Right, 0);
        world.Step(0, 0);
        Assert.That(world.Stats.Hits, Is.Zero);
        Assert.That(world.Chakrams[0].Mode, Is.EqualTo(CoopWorld.ChakramMode.Flying), "Launch overlap cannot catch the ring.");
        var before = world.InitialSnapshot();
        byte[] Advance()
        {
            for (int tick = 0; tick < 45; tick++) world.Step(0, 0);
            Assert.That(world.Stats.Hits, Is.EqualTo(hits));
            Assert.That(world.IsTangible(1), Is.EqualTo(hits == 0));
            Assert.That(world.IsTangible(0), Is.EqualTo(hits < 2));
            Assert.That(world.Stats.Catches, Is.EqualTo(catches));
            return world.InitialSnapshot();
        }
        var after = Advance();
        world.Load(before);
        Assert.That(Advance(), Is.EqualTo(after));
    }

    [Test]
    public void PerfectBlockProtectsTheBlockerWithoutGivingThePeltastARing()
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: Arena(
            new ArenaPiece(ArenaPieceKind.SolidBlock, 140, 100, 10, 80)), chakramMask: 1, peltastMask: 2);
        world.FixtureActors[1].Ammo = 0;
        world.FixtureChakrams[0] = new()
        {
            Mode = CoopWorld.ChakramMode.Flying, X = 176 * CoopWorld.Scale, Y = 171 * CoopWorld.Scale,
            Vx = 4 * CoopWorld.Scale, Cleared = 1, Energy = 2, IgnoreActor = -1
        };
        world.Step(0, Shoot | Left);
        Assert.That(world.Sounds.HasFlag(WorldSound.PerfectBlock), Is.True);
        Assert.That(world.Chakrams[0].Energy, Is.EqualTo(6));
        world.FixtureActors[1].Shield = 1;
        for (int i = 0; i < 20; i++) world.Step(0, 0);
        Assert.That(world.IsTangible(1), Is.True);
        Assert.That(world.Actors[1].Shield, Is.EqualTo(1));
        Assert.That(world.Actors[1].Ammo, Is.Zero);
        Assert.That(world.Stats.Hits, Is.Zero);
        Assert.That(world.Stats.Catches, Is.Zero);
        var ring = world.Chakrams[0];
        Assert.That(ring.X, Is.GreaterThan(world.Actors[1].X));
        Assert.That(ring.Energy, Is.EqualTo(5), "Only the wall spends energy.");
        Assert.That(ring.Controller, Is.EqualTo(1));
    }

    [Test]
    public void WrapSpendsNoEnergyAndPerfectBlockGetsCreditForHittingTheThrower()
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: Arena(), peltastMask: 2, chakramMask: 1);
        world.FixtureActors[0].X = 410 * CoopWorld.Scale;
        world.FixtureActors[1].X = 48 * CoopWorld.Scale;
        world.Step(Shoot | Right, 0);
        for (int i = 0; i < 5; i++) world.Step(0, 0);
        Assert.That(world.Chakrams[0].X / CoopWorld.Scale, Is.LessThan(20));
        Assert.That(world.Chakrams[0].Energy, Is.EqualTo(world.Tuning.Chakram.Ricochets));
        bool reflected = false, defeated = false;
        for (int i = 0; i < 50; i++)
        {
            world.Step(0, i < 3 ? 0 : Shoot | Left);
            reflected |= world.Chakrams[0].Controller == 1 &&
                world.Impacts.Any(hit => hit.Kind == ImpactKind.PerfectBlock && hit.Target == 1);
            defeated |= world.Impacts.Any(hit => hit.Kind == ImpactKind.Defeat && hit.Target == 0 && hit.Source == 1);
        }
        Assert.That(reflected && defeated, Is.True);
    }

    [Test]
    public void SixTerrainContactsExhaustTheSingleRingThenTheOwnerCanCollectIt()
    {
        var arena = Arena(new(ArenaPieceKind.SolidBlock, 70, 0, 10, 180), new(ArenaPieceKind.SolidBlock, 155, 0, 10, 180));
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena, chakramMask: 1);
        world.Step(Shoot | Right, 0);
        world.Step(0, 0);
        world.FixtureActors[0].X = 220 * CoopWorld.Scale;
        int bounces = 0;
        for (int i = 0; i < 400; i++)
        {
            world.Step(i % 2 == 0 ? Shoot : 0, 0);
            Assert.That(world.Sounds.HasFlag(WorldSound.Tink), Is.False);
            if (!world.Sounds.HasFlag(WorldSound.ChakramRicochet)) continue;
            var impact = world.Impacts.Single(hit => hit.Kind == ImpactKind.ChakramRicochet);
            Assert.That((impact.SpinBefore, impact.SpinCapacity), Is.EqualTo((6 - bounces, 6)));
            bounces++;
        }
        Assert.That(bounces, Is.EqualTo(6));
        var ring = world.Chakrams[0];
        Assert.That((ring.Mode, ring.Energy, ring.Vx, ring.Vy), Is.EqualTo((CoopWorld.ChakramMode.Exhausted, 0, 0, 0)));
        world.FixtureActors[0].X = ring.X;
        world.Step(0, 0);
        Assert.That(world.Chakrams[0].Mode, Is.EqualTo(CoopWorld.ChakramMode.Held));
    }

    [Test]
    public void TwoPeerRosterAndReplayRetainMixedEquipment()
    {
        var host = new MatchLoadout(0, 2);
        var guest = new MatchLoadout(1, 2);
        host.Choose(0, new(3, 2, LoadoutStage.Ready));
        host.Choose(2, new(1, 1, LoadoutStage.Ready));
        guest.Choose(0, new(0, 0, LoadoutStage.Ready));
        guest.Choose(3, new(2, 2, LoadoutStage.Ready));
        host.Receive(1, guest.Snapshot());
        guest.Receive(0, host.Snapshot());
        Assert.That(host.WeaponMask, Is.EqualTo(0x92));
        Assert.That(guest.WeaponMask, Is.EqualTo(host.WeaponMask));
        var decoded = GekkoReplay.Decode(GekkoReplay.Encode(Arena(), 4, [1, 2, 3], host.WeaponMask));
        Assert.That(decoded.WeaponMask, Is.EqualTo(host.WeaponMask));
        Assert.That(decoded.Data, Is.EqualTo(new byte[] { 1, 2, 3 }));
    }
}
