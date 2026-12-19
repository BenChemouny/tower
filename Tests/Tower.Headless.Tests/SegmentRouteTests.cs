using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;
using static Tower.Simulation.ArenaPieceKind;

namespace Tower.Headless.Tests;

public sealed class SegmentRouteTests
{
    private static CoopWorld Trial()
    {
        var arena = new ArenaDefinition([new(Player1Spawn, 389, 214, 1, 1), new(Player2Spawn, 130, 80, 1, 1)],
            wavesEnabled: false);
        var w = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena);
        w.FixtureStartSegmentRoute();
        return w;
    }

    private static void Until(CoopWorld world, int tick)
    {
        while (world.Tick < tick) world.Step(0, 0, false);
    }

    [Test]
    public void RiderAndWeaponCrossBothSeamsAndTheTail()
    {
        var w = Trial();
        w.FixtureArrows[0] = new Arrow
        {
            Mode = 2, Kind = ProjectileKind.Spear, Owner = 0, SupportTile = ArenaDefinition.DynamicCapacity + 1,
            SupportOffsetX = 14 * Scale, SupportOffsetY = 5 * Scale
        };
        Until(w, 28);
        var before = w.InitialSnapshot();
        for (int i = 29; i <= 168; i++)
        {
            Until(w, i);
            var head = w.PartRect(0);
            Assert.That(w.Actors[0].X, Is.EqualTo((head.X + 9) % Width * Scale), $"rider x at {i}");
            Assert.That(w.Actors[0].Y, Is.EqualTo(head.Y * Scale), $"rider y at {i}");
            Assert.That(w.Arrows[0].X, Is.EqualTo((head.X + 14) % Width * Scale), $"weapon x at {i}");
            Assert.That(w.Arrows[0].Y, Is.EqualTo((head.Y + 5) % Height * Scale), $"weapon y at {i}");
        }
        Assert.That(w.Parts[0].Target, Is.EqualTo(1));
        Assert.That(w.PartRect(0), Is.EqualTo(w.PartRect(7)));
        Assert.That(w.Stats.Crushed, Is.Zero);
        var crossing = w.InitialSnapshot();
        w.Load(before);
        Until(w, 168);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(crossing));
    }

    [Test]
    public void ForkIsCommittedOnceAndFollowedAtFixedSpacing()
    {
        var w = Trial();
        Until(w, 39);
        var before = w.InitialSnapshot();
        w.FixtureActors[0].Y = 150 * Scale;
        Until(w, 84);
        var top = w.PartRect(0);
        Assert.That(top.Y, Is.EqualTo(170));
        w.FixtureActors[0].Y = 220 * Scale;
        var after = w.InitialSnapshot();
        Until(w, 252);
        Assert.That(w.PartRect(7), Is.EqualTo(top));
        var end = w.InitialSnapshot();
        w.Load(after);
        Until(w, 252);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(end));
        w.Load(before);
        Until(w, 84);
        Assert.That(w.PartRect(0).Y, Is.EqualTo(18));
    }

    [Test]
    public void TwoProjectileHitsOpenAGapWithoutRenumberingSupports()
    {
        var w = Trial();
        const int slot = 3;
        void Fire(int index)
        {
            var r = w.PartRect(slot);
            w.FixtureArrows[index] = new Arrow { Mode = 1, Owner = 0, Cleared = 1, X = (r.X + 9) * Scale,
                Y = (r.Y - 4) * Scale, Vy = 6 * Scale };
            w.Step(0, 0, false);
        }
        Fire(0);
        Assert.That(w.Arrows[0].SupportTile, Is.EqualTo(ArenaDefinition.DynamicCapacity + slot + 1));
        Assert.That(w.Parts[slot].Health, Is.EqualTo(1));
        var before = w.InitialSnapshot();
        Fire(1);
        Assert.That(w.Parts[slot].Health, Is.Zero);
        Assert.That(w.PartSurfaces[slot].Mode, Is.EqualTo(3));
        Assert.That(w.Arrows[0].SupportTile, Is.Zero);
        Until(w, 168);
        Assert.That(w.PartRect(7), Is.EqualTo(w.PartRect(0)),
            $"tail {w.PartRect(7).X},{w.PartRect(7).Y} ({w.Parts[7].Health}) vs head {w.PartRect(0).X},{w.PartRect(0).Y} ({w.Parts[0].Health})");
        var end = w.InitialSnapshot();
        w.Load(before);
        Fire(1);
        Until(w, 168);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(end));
    }
}
