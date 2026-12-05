using System.Linq;
using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Headless.Tests;

public sealed class EnemyArcherTests
{
    [Test]
    public void BothArchersSpawnAndReleaseArrowsAfterRestore()
    {
        var arena = new ArenaDefinition([
            new(ArenaPieceKind.Player1Spawn, 210, 174, 1, 1),
            new(ArenaPieceKind.Player2Spawn, 225, 174, 1, 1),
            new(ArenaPieceKind.OneWayPlatform, 160, 174, 100, 5),
            new(ArenaPieceKind.SolidBlock, 0, 204, CoopWorld.Width, 36),
            new(ArenaPieceKind.Archer, 112, 204, 1, 1),
            new(ArenaPieceKind.ArmorArcher, 304, 204, 1, 1, flipped: true)]);
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena);
        for (int tick = 0; tick < CoopWorld.WaveIntroTicks + 80; tick++)
            world.Step(0, 0, seeking: false);
        var restored = new CoopWorld(world.Tuning, solo: true, arena: arena);
        restored.Load(world.InitialSnapshot());
        var releases = new System.Collections.Generic.HashSet<ArenaPieceKind>();
        for (int tick = 0; tick < world.Tuning.Enemies.Archer.ShotIntervalTicks; tick++)
        {
            world.Step(0, 0, seeking: false);
            restored.Step(0, 0, seeking: false);
            foreach (var release in world.Impacts.Where(hit => hit.Kind == ImpactKind.ArcherRelease))
            {
                releases.Add(release.TargetPose.Kind);
                Assert.That(world.Sounds.HasFlag(WorldSound.Bow), Is.True);
            }
        }
        Assert.That(releases, Is.EquivalentTo(new[] { ArenaPieceKind.Archer, ArenaPieceKind.ArmorArcher }));
        Assert.That(restored.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
    }

    [TestCase(ArenaPieceKind.ArmorArcher, 1, true, true)]
    [TestCase(ArenaPieceKind.ArmorArcher, -1, true, true)]
    [TestCase(ArenaPieceKind.ArmorArcher, 1, false, false)]
    [TestCase(ArenaPieceKind.ArmorArcher, -1, false, false)]
    [TestCase(ArenaPieceKind.Archer, 1, true, false)]
    public void IncomingArrowChecksTheBackAtContact(ArenaPieceKind kind, int facing, bool fromBehind, bool blocked)
    {
        const int scale = CoopWorld.Scale;
        var arena = new ArenaDefinition([
            new(ArenaPieceKind.Player1Spawn, 200 + facing * 70, 180, 1, 1),
            new(ArenaPieceKind.Player2Spawn, 350, 180, 1, 1),
            new(ArenaPieceKind.SolidBlock, 0, 180, CoopWorld.Width, 10)]);
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena);
        for (int i = 0; i < 35; i++)
            world.Step(0, 0);
        int id = CoopWorld.GroundEnemy;
        world.FixtureActors[id] = new CoopWorld.Actor
        {
            X = 200 * scale, Y = 180 * scale, Facing = facing, Health = 1, Kind = kind,
            Ammo = world.Tuning.Player.ArrowInventoryCapacity, Generation = 1
        };
        int direction = fromBehind ? facing : -facing;
        world.FixtureArrows[0] = new CoopWorld.Arrow
        {
            Mode = 1, Owner = 0, Cleared = 1, X = (200 - 6 * direction) * scale,
            Y = 171 * scale, Vx = 6 * direction * scale
        };
        var restored = new CoopWorld(world.Tuning, solo: true, arena: arena);
        restored.Load(world.InitialSnapshot());
        bool shield = false;
        for (int i = 0; i <= world.Tuning.Player.HitGraceTicks + 1; i++)
        {
            world.Step(0, 0, seeking: false);
            restored.Step(0, 0, seeking: false);
            shield |= world.Impacts.Any(hit => hit.Kind == ImpactKind.Shield && hit.Target == id);
            Assert.That(restored.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
        }
        Assert.That(shield, Is.EqualTo(blocked));
        Assert.That(world.Actors[id].Respawn == 0, Is.EqualTo(blocked));
        if (blocked)
            Assert.That(world.Arrows[0].Vx * direction, Is.LessThan(0));
    }
}
