using NUnit.Framework;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class ColossusTests
{
    private static void Stroke(CoopWorld w, int dx, int dy, PartStep step, int duration = 12)
    {
        ref var p = ref w.FixtureParts[1];
        var tile = w.PartSurfaces[1];
        p.Step = step;
        p.Start = w.ActionTick;
        p.Duration = duration;
        p.FromX = tile.X;
        p.FromY = tile.Y;
        p.ToX = tile.X + dx * Scale;
        p.ToY = tile.Y + dy * Scale;
    }

    [Test]
    public void DashIntoASweepingHandIsSolidAndSafe()
    {
        var w = Guardian();
        w.FixtureActors[0].X = 104 * Scale;
        w.FixtureActors[0].Y = 125 * Scale;
        Stroke(w, 48, 0, PartStep.Sweep);
        w.Step(CoopInput.Dodge | CoopInput.Left, 0);
        for (int i = 0; i < 5; i++)
        {
            Assert.That(w.Actors[0].X - w.ActorWidth * Scale / 2, Is.GreaterThanOrEqualTo(
                w.PartSurfaces[1].X + w.Parts[1].Width * Scale));
            w.Step(CoopInput.Left, 0);
        }
        Assert.That(w.Stats.Hits, Is.Zero);
        Assert.That(w.IsTangible(0), Is.True);
    }

    [Test]
    public void OneTickSweepPinsAgainstStoneEvenWithAShield()
    {
        var level = Session.Tools.LevelEditor.NewBossLevel("world1", "world1-5", BossMode.Colossus);
        var w = new CoopWorld(Session.Configuration.GameplayConfiguration.Current, solo: true, arena: level.Arena);
        Advance(w, WaveIntroTicks);
        w.FixtureTiles[ArenaDefinition.DynamicCapacity + 1].Y = 168 * Scale;
        w.FixtureActors[0].Shield = 1;
        Stroke(w, 324, 0, PartStep.Sweep, duration: 1);
        w.Step(0, 0);
        Assert.That(w.Stats.Crushed, Is.EqualTo(1));
        Assert.That(w.PartRect(1).Right, Is.EqualTo(400));
    }

    [Test]
    public void LedgeHangAndHopFollowTheSlammingHandAcrossRestore()
    {
        var w = Guardian();
        ref var player = ref w.FixtureActors[0];
        player.X = w.PartSurfaces[1].X - w.ActorWidth * Scale / 2;
        player.Y = w.PartSurfaces[1].Y + 4 * Scale;
        Stroke(w, 0, 62, PartStep.Slam);
        for (int i = 0; i < 3; i++)
        {
            w.Step(CoopInput.Right, 0);
            Assert.That(player.Ledge, Is.EqualTo(1));
            Assert.That(player.Y, Is.EqualTo(w.PartSurfaces[1].Y + w.Tuning.Player.LedgeHangDepthPixels * Scale));
        }
        w.Step(CoopInput.Right | CoopInput.Jump, 0);
        Assert.That(player.LedgeJumpSupport, Is.EqualTo(ArenaDefinition.DynamicCapacity + 2));
        var state = w.InitialSnapshot();
        Advance(w, 5);
        var after = w.InitialSnapshot();
        w.Load(state);
        Advance(w, 5);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
        Assert.That(w.Stats.Hits, Is.Zero);
    }

    [Test]
    public void ExhaustedChakramRidesAndDropsWhenItsSupportRetires()
    {
        var w = Guardian();
        var hand = w.PartSurfaces[1];
        w.FixtureChakrams[0] = new Chakram { Mode = ChakramMode.Exhausted, X = hand.X + 20 * Scale,
            Y = hand.Y - w.ChakramRadius * Scale - 1, IgnoreActor = -1, Cleared = 1 };
        Stroke(w, 0, -24, PartStep.Lift);
        Advance(w, 5);
        var state = w.InitialSnapshot();
        Stroke(w, 42, 0, PartStep.Sweep);
        Advance(w, 6);
        Assert.That(w.Chakrams[0].X, Is.EqualTo(w.PartSurfaces[1].X + 20 * Scale));
        Assert.That(w.Chakrams[0].Y, Is.EqualTo(w.PartSurfaces[1].Y - w.ChakramRadius * Scale - 1));
        var after = w.InitialSnapshot();
        w.Load(state);
        Stroke(w, 42, 0, PartStep.Sweep);
        Advance(w, 6);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
        w.FixtureActors[BellEye].Health = 1;
        ShootHead(w, 0, 1);
        w.Step(0, 0, false);
        Assert.That(w.Parts.Length, Is.Zero);
        Assert.That(w.Chakrams[0].Vy, Is.Positive);
    }

    [Test]
    public void RepeatedSpearHitsNeverBreakEitherFist()
    {
        var w = Guardian();
        int hp = w.Actors[BellEye].Health;
        for (int tick = 0; tick < 8; tick++)
        {
            int slot = 1 + tick % 2;
            var hand = w.PartSurfaces[slot];
            w.FixtureArrows[0] = new Arrow { Mode = 1, Kind = ProjectileKind.Spear, Cleared = 1,
                X = hand.X + 20 * Scale, Y = hand.Y - 3 * Scale, Vy = 6 * Scale };
            w.Step(0, 0, false);
            Assert.That(w.Arrows[0].SupportTile, Is.EqualTo(ArenaDefinition.DynamicCapacity + slot + 1));
            Assert.That(w.PartSurfaces[slot].Mode, Is.Zero);
        }
        Assert.That(w.Actors[BellEye].Health, Is.EqualTo(hp));
        Assert.That(w.Parts[0].Armor, Is.Zero);
    }

    [Test]
    public void FistCarriesTwoRidersAndEmbeddedWeapon()
    {
        var w = Guardian(players: 2);
        for (int slot = 0; slot < 2; slot++)
        {
            w.FixtureActors[slot].X = (62 + 20 * slot) * Scale;
            w.FixtureActors[slot].Y = 110 * Scale;
        }
        w.FixtureArrows[0] = new Arrow { Mode = 2, Owner = 0, SupportTile = ArenaDefinition.DynamicCapacity + 2,
            SupportOffsetX = 9 * Scale, SupportOffsetY = 8 * Scale };
        Stroke(w, 0, 58, PartStep.Slam);
        Advance(w, 6);
        var before = w.InitialSnapshot();
        Advance(w, 6);
        Assert.That(w.Actors[0].Y, Is.EqualTo(168 * Scale));
        Assert.That(w.Actors[1].Y, Is.EqualTo(168 * Scale));
        Assert.That(w.Arrows[0].Y, Is.EqualTo(176 * Scale));
        Assert.That(w.Stats.Hits, Is.Zero);
        var expected = w.InitialSnapshot();
        w.Load(before);
        Advance(w, 6);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(expected));
    }

    [TestCase(80, 0)]
    [TestCase(250, 1)]
    public void SweepPushesUntilThereIsNoSpace(int travel, int crushed)
    {
        var w = Guardian();
        w.FixtureActors[0].X = 112 * Scale;
        w.FixtureActors[0].Y = 126 * Scale;
        w.FixtureTiles[ArenaDefinition.DynamicCapacity + 2].X = 240 * Scale;
        Stroke(w, travel, 0, PartStep.Sweep, 6);
        Advance(w, 6);
        Assert.That(w.Stats.Crushed, Is.EqualTo(crushed));
        Assert.That(w.Stats.Hits, Is.EqualTo(crushed));
        Assert.That(w.Actors[0].X, Is.GreaterThan(154 * Scale));
    }
}
