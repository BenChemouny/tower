using System.Buffers.Binary;
using System.Security.Cryptography;
using NUnit.Framework;
using Tower.Session.Practice;
using Tower.Session.Configuration;
using Tower.Session.Playback;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed class ShotAssistTests
{
    private const string V52 = "FC2A32A153FD639AEA35524B5168B1E762F5D8F4115C7072928D3488913CF8AF";
    private static GameplayTuning Current => GameplayConfiguration.Current;
    private static readonly ArenaDefinition Arena = new([
        new(ArenaPieceKind.Player1Spawn, 100, 160, 1, 1),
        new(ArenaPieceKind.Player2Spawn, 125, 154, 1, 1),
        new(ArenaPieceKind.Player3Spawn, 137, 160, 1, 1),
        new(ArenaPieceKind.SolidBlock, 0, 160, 420, 10)
    ], pvp: true, wavesEnabled: false);

    private static CoopWorld Room(GameplayTuning tuning, bool spear = false)
    {
        var world = new CoopWorld(tuning, arena: Arena, playerCount: 3, peltastMask: spear ? 1 : 0);
        // Freeze both targets so that the horizontal shot starts at exactly (105,151).
        world.FixtureActors[1].CatchStop = world.FixtureActors[2].CatchStop = 10;
        return world;
    }

    private static void Release(CoopWorld world, ShotAssistMode mode)
    {
        world.Step([Shoot | Right, 0, 0], mode);
        world.Step([Right, 0, 0], mode);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AlignedTargetWinsAtReleaseAndInFlight(bool spear)
    {
        var world = Room(Current, spear);
        Release(world, ShotAssistMode.Both);
        Assert.That(world.Arrows[0].Vy, Is.Zero);
        Assert.That(world.Arrows[0].SeekTarget, Is.EqualTo(3));
        var copy = Room(Current, spear);
        copy.Load(world.InitialSnapshot());
        foreach (var sim in new[] { world, copy })
        {
            sim.FixtureActors[1].Y = 160 * Scale;
            sim.FixtureActors[2].Y = 158 * Scale;
            sim.Step([0, 0, 0]);
            Assert.That(sim.Arrows[0].SeekTarget, Is.EqualTo(3), "A valid lock should stick.");
            sim.FixtureActors[2].Y = 110 * Scale;
            sim.Step([0, 0, 0]);
            Assert.That(sim.Arrows[0].SeekTarget, Is.EqualTo(2));
        }
        Assert.That(copy.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
    }

    [Test]
    public void NearestModeAndV52RetainDistancePriority()
    {
        var nearest = Current with
        {
            Arrows = Current.Arrows with { Targeting = Current.Arrows.Targeting with { PreferAlignedTargets = false } }
        };
        var previous = GameplayConfiguration.ReplayTuning(V52);
        Assert.That(BinaryPrimitives.ReadInt32LittleEndian(Room(previous).InitialSnapshot()), Is.EqualTo(52));
        foreach (var tuning in new[] { nearest, previous })
        {
            var world = Room(tuning);
            Release(world, ShotAssistMode.Both);
            Assert.That(world.Arrows[0].Vy, Is.Negative);
            Assert.That(world.Arrows[0].SeekTarget, Is.EqualTo(2));
        }
    }

    [TestCase("F4A237125F46DFC4C4F27716BB13E8698D60047B08CA5E7D27F1F81601697F4F", 53)]
    [TestCase("FA91D9B6C08E0711CA6F4391E34B015071F23818CFC19FA15A76B3BEB8CD3A0F", 54)]
    public void NarrowAssistRecordingsKeepTheirOriginalTuning(string fingerprint, int version)
    {
        var tuning = GameplayConfiguration.ReplayTuning(fingerprint);
        Assert.That(BinaryPrimitives.ReadInt32LittleEndian(Room(tuning).InitialSnapshot()), Is.EqualTo(version));
        Assert.That(tuning.Arrows.Targeting.LaunchConeDegrees, Is.EqualTo(22.5m));
        Assert.That(tuning.Peltast.Throw.ArrowSeekingRange, Is.EqualTo(60));
        Assert.That(tuning.Peltast.Throw.Targeting.SeekAfterPerfectBlock, Is.False);
    }

    [TestCase(ProjectileKind.Arrow)]
    [TestCase(ProjectileKind.Spear)]
    public void PerfectBlockStartsAlongGuardThenSeeksByDefault(ProjectileKind kind)
    {
        var world = Room(Current, spear: true);
        world.FixtureActors[1].X = 155 * Scale;
        world.FixtureActors[2].X = 280 * Scale;
        world.FixtureArrows[0] = new Arrow
        {
            Kind = kind, OriginalOwner = 1, Owner = 1, Mode = 1, Age = 9,
            X = 114 * Scale, Y = 151 * Scale, Vx = -600, Cleared = 1
        };
        world.Step([Shoot | Right, 0, 0]);
        Assert.That(world.Arrows[0].Owner, Is.Zero);
        Assert.That(world.Arrows[0].Vy, Is.Zero);
        world.Step([Shoot | Right, 0, 0]);
        Assert.That(world.Arrows[0].SeekTarget, Is.EqualTo(2));
        Assert.That(world.Arrows[0].Vy, Is.Negative);
    }

    [Test]
    public void EqualAlignmentPrefersNearerEvenInLaterSlot()
    {
        var world = Room(Current);
        world.FixtureActors[1].Y = 160 * Scale;
        world.FixtureActors[2].X = 120 * Scale;
        Release(world, ShotAssistMode.Both);
        Assert.That(world.Arrows[0].SeekTarget, Is.EqualTo(3));
    }

    [TestCase(false, true, false, 14, 30, true)]
    [TestCase(false, true, false, 14, 31, false)]
    [TestCase(true, true, false, 14, 30, true)]
    [TestCase(true, true, false, 14, 31, false)]
    [TestCase(false, false, true, 20, 16, true)]
    [TestCase(false, false, true, 20, 17, false)]
    [TestCase(true, false, true, 20, 16, true)]
    [TestCase(true, false, true, 20, 17, false)]
    [TestCase(false, false, false, 20, 4, false)]
    public void LaunchAndFlightUseIndependentCones(bool spear, bool launch, bool flight, int dx, int rise, bool corrected)
    {
        var world = Room(Current, spear);
        world.FixtureActors[1].X = (105 + dx) * Scale;
        world.FixtureActors[1].Y = (160 - rise) * Scale;
        world.FixtureActors[2].X = 280 * Scale;
        Release(world, new(launch, flight));
        var arrow = world.Arrows[0];
        Assert.That(arrow.Vy < 0, Is.EqualTo(corrected));
        Assert.That(arrow.SeekTarget > 0, Is.EqualTo(flight && corrected));
        if (flight && corrected)
            Assert.That(arrow.Vy, Is.EqualTo(spear ? -14 : -27));
        if (launch && corrected)
            Assert.That(-arrow.Vy * 1024 / arrow.Vx, Is.EqualTo(spear ? 320 : 2194).Within(4));
    }

    [Test]
    public void CustomConesAndZeroRangesDoNotChangeEnemyAssist()
    {
        var wide = Current with
        {
            Arrows = Current.Arrows with
            {
                Targeting = Current.Arrows.Targeting with { LaunchConeDegrees = 60 },
                ArrowLaunchAssistTurn = 424, ArrowSeekingRange = 0
            }
        };
        var world = Room(wide);
        world.FixtureActors[1].Y = 140 * Scale;
        world.FixtureActors[2].X = 280 * Scale;
        Release(world, ShotAssistMode.Both);
        var arrow = world.Arrows[0];
        Assert.That(arrow.SeekTarget, Is.Zero);
        Assert.That(-arrow.Vy * 1024 / arrow.Vx, Is.EqualTo(424).Within(1), "Cone and turn cap are independent.");
        world.FixtureArrows[0] = new Arrow
        {
            Mode = 1, Owner = GroundEnemy, Cleared = 1, X = 60 * Scale, Y = 131 * Scale, Vx = 3 * Scale
        };
        world.Step([0, 0, 0]);
        Assert.That(world.Arrows[0].SeekTarget, Is.EqualTo(1));
        Assert.That(world.Arrows[0].Vy, Is.EqualTo(27));
    }

    [Test]
    public void OmittedFieldsUseWeaponDefaultsAndInvalidConesAreRejected()
    {
        var spear = ConfigFile.DeserializeWithDefaults("""{"Throw":{}}""", ConfigJson.Default.PeltastTuning, new PeltastTuning());
        Assert.That(spear.Throw.Targeting, Is.EqualTo(Current.Peltast.Throw.Targeting));
        Assert.That(spear.Throw.ArrowSeekTurn, Is.EqualTo(16));
        var targeting = Current.Arrows.Targeting;
        GameplayConfiguration.ValidateAssist(targeting, 0, 0, 0, 0, "test");
        foreach (var bad in new[] { targeting with { LaunchConeDegrees = -1 }, targeting with { SeekConeDegrees = 90.1m }, null })
            Assert.Throws<InvalidDataException>(() => GameplayConfiguration.ValidateAssist(bad, 36, 424, 70, 20, "test"));
    }

    [Test]
    public void PlaygroundForecastAndReplaySeekKeepIndependentToggles()
    {
        var tools = new PlaygroundTools();
        tools.AdjustForecast(1);
        var world = new CoopWorld(Current, solo: true, arena: Arena);
        world.FixtureActors[FirstFlyer] = new Actor
        {
            Kind = ArenaPieceKind.FlyingEye, X = 133 * Scale, Y = 151 * Scale,
            PatrolX = 133 * Scale, PatrolY = 151 * Scale, FlyerAttackTick = 1
        };
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        writer.Write("TOWERSOLO2"u8);
        writer.Write(GameplayConfiguration.Fingerprint);
        writer.Write(LevelFiles.Encode(world.Arena));
        writer.Write(world.InitialSnapshot());
        for (int tick = 1; tick <= 305; tick++)
        {
            var mode = new ShotAssistMode(tick <= 300, tick > 300);
            var input = tick == 1 ? Shoot | Right : 0;
            var forecast = tools.Predict(world, input, mode).InitialSnapshot();
            world.Step(input, 0, mode);
            if (tick == 2) Assert.That(world.Arrows[0].Vy, Is.Negative);
            Assert.That(world.InitialSnapshot(), Is.EqualTo(forecast));
            writer.Write((ushort)input);
            writer.Write(PracticeReplay.EncodeAssist(mode));
            writer.Write(SHA256.HashData(forecast));
        }
        var replay = new PracticeReplay.Playback(bytes.ToArray());
        replay.Seek(305);
        Assert.That(replay.Assist, Is.EqualTo(new ShotAssistMode(false, true)));
        replay.Seek(300);
        Assert.That(replay.Assist, Is.EqualTo(new ShotAssistMode(true, false)));
        replay.Seek(0);
        Assert.That(replay.Assist, Is.EqualTo(new ShotAssistMode(true, false)));
    }
}
