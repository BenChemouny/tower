using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class BossEncounterTests
{
    private static ArenaPiece[] Pieces(int link = 7) =>
    [
        new(ArenaPieceKind.Player1Spawn, 180, 210, 1, 1),
        new(ArenaPieceKind.Player2Spawn, 310, 210, 1, 1),
        new(ArenaPieceKind.SolidBlock, 0, 210, 420, 10),
        new(ArenaPieceKind.BellEye, 60, 55, 1, 1) { Boss = BossMode.Hand, BossLink = link },
        new(ArenaPieceKind.VerticalPlatform, 116, 80, 48, 12, travel: 110, flipped: true) { BossLink = link },
        new(ArenaPieceKind.FallingPlatform, 270, 120, 40, 8) { BossLink = link }
    ];

    private static CoopWorld HandWorld()
    {
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: new ArenaDefinition(Pieces()), playRun: true);
        Advance(world, WaveIntroTicks);
        return world;
    }

    [Test]
    public void StableLinksSurviveRoundTripAndReordering()
    {
        var pieces = Pieces();
        var arena = new ArenaDefinition(pieces);
        var encoded = LevelFiles.Encode(arena);
        Assert.That(LevelFiles.Encode(LevelFiles.Decode(encoded)), Is.EqualTo(encoded));
        Assert.That(LevelFiles.Fingerprint(arena), Is.Not.EqualTo(LevelFiles.Fingerprint(new ArenaDefinition(Pieces(8)))));
        Array.Reverse(pieces);
        var reordered = new ArenaDefinition(pieces);
        Assert.That(reordered.HandSlot(7), Is.EqualTo(2));
        Assert.That(reordered.DropSlot(7), Is.EqualTo(1));
        Assert.Throws<ArgumentException>(() => new ArenaDefinition(pieces.Append(pieces[0])));
        Assert.Throws<ArgumentException>(() => new ArenaDefinition(pieces.Where(p => p.Boss != BossMode.Hand)));
    }

    [Test]
    public void HandCarriesPlayerAndEmbeddedArrowAcrossRollback()
    {
        var world = HandWorld();
        ref var player = ref world.FixtureActors[0];
        player.X = 140 * Scale;
        player.Y = world.Tiles[0].Y;
        world.FixtureArrows[0] = new Arrow { Mode = 2, Owner = 0, X = 120 * Scale, Y = player.Y + 3 * Scale,
            SupportTile = 1, SupportOffsetX = 4 * Scale, SupportOffsetY = 3 * Scale };
        var snapshot = world.InitialSnapshot();
        Advance(world, 24);
        Assert.That(player.Y, Is.EqualTo(80 * Scale));
        Assert.That(world.Arrows[0].Y, Is.EqualTo(83 * Scale));
        Assert.That(world.Boss(BellEye).Hand.Step, Is.EqualTo(BossStep.Track));
        var after = world.InitialSnapshot();
        world.Load(snapshot);
        Advance(world, 24);
        Assert.That(world.InitialSnapshot(), Is.EqualTo(after));
    }

    [Test]
    public void ConvergingHandsReserveSeparateSpaceAcrossRestore()
    {
        var arena = new ArenaDefinition([.. Pieces(),
            new(ArenaPieceKind.BellEye, 360, 55, 1, 1) { Boss = BossMode.Hand, BossLink = 8 },
            new(ArenaPieceKind.VerticalPlatform, 210, 80, 48, 12, travel: 110, flipped: true) { BossLink = 8 }
        ]);
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena, playRun: true);
        Advance(world, WaveIntroTicks + 24);
        var before = world.InitialSnapshot();
        for (int i = 0; i < 36; i++)
        {
            Advance(world, 1);
            Assert.That(world.Tiles[0].X + 48 * Scale, Is.LessThanOrEqualTo(world.Tiles[2].X));
        }
        Assert.That(world.Tiles[0].X + 48 * Scale, Is.EqualTo(world.Tiles[2].X));
        var after = world.InitialSnapshot();
        world.Load(before);
        Advance(world, 36);
        Assert.That(world.InitialSnapshot(), Is.EqualTo(after));
    }

    [Test]
    public void HandStopsAtWallAndLandsEarlyOnLedge()
    {
        var arena = new ArenaDefinition([.. Pieces(),
            new(ArenaPieceKind.SolidBlock, 173, 60, 10, 50),
            new(ArenaPieceKind.OneWayPlatform, 165, 135, 30, 4)
        ]);
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena, playRun: true);
        Advance(world, WaveIntroTicks + 60);
        Assert.That(world.Tiles[0].X, Is.EqualTo(125 * Scale));
        Assert.That(world.HandLane(0).Height, Is.EqualTo(43));
        Advance(world, 18 + 11);
        Assert.That(world.Boss(BellEye).Hand.Step, Is.EqualTo(BossStep.Rest));
        Assert.That(world.Tiles[0].Y, Is.EqualTo(123 * Scale));
    }

    [Test]
    public void RestingChakramRidesHandThroughRiseAndTracking()
    {
        var world = HandWorld();
        world.FixtureChakrams[0] = new Chakram
        {
            Mode = ChakramMode.Exhausted, X = world.Tiles[0].X + 12 * Scale,
            Y = world.Tiles[0].Y - world.ChakramRadius * Scale - 1, IgnoreActor = -1, Cleared = 1
        };
        Advance(world, 24);
        var before = world.InitialSnapshot();
        Advance(world, 36);
        Assert.That(world.Chakrams[0].X, Is.EqualTo(world.Tiles[0].X + 12 * Scale));
        Assert.That(world.Chakrams[0].Y, Is.EqualTo(world.Tiles[0].Y - world.ChakramRadius * Scale - 1));
        var after = world.InitialSnapshot();
        world.Load(before);
        Advance(world, 36);
        Assert.That(world.InitialSnapshot(), Is.EqualTo(after));
    }

    [Test]
    public void HandLocksAndSlamsThenReleasesBridge()
    {
        var world = HandWorld();
        Advance(world, 60);
        Assert.That(world.Boss(BellEye).Hand.Step, Is.EqualTo(BossStep.Warning));
        int locked = world.Tiles[0].X;
        Assert.That(locked, Is.EqualTo(156 * Scale));
        world.FixtureActors[0].X = 235 * Scale;
        Advance(world, 18);
        var warning = world.InitialSnapshot();
        Advance(world, 12);
        Assert.That(world.Tiles[0].X, Is.EqualTo(locked));
        Assert.That(world.Boss(BellEye).Hand.Step, Is.EqualTo(BossStep.Rest));
        Assert.That(world.Sounds.HasFlag(WorldSound.CrusherImpact), Is.True);
        var impact = world.InitialSnapshot();
        world.Load(warning);
        Advance(world, 12);
        Assert.That(world.InitialSnapshot(), Is.EqualTo(impact));
        world.FixtureActors[BellEye].Health = 4;
        Advance(world, 2);
        Assert.That(world.Stats.FallenTiles, Is.EqualTo(1));
        Advance(world, 103);
        Assert.That(world.Tiles[0].X, Is.EqualTo(116 * Scale));
    }
}
