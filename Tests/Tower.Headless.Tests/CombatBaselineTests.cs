using System.Security.Cryptography;
using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Headless.Tests;

public class CombatBaselineTests
{
    [Test]
    public void PreviousColossusHasNoCustodyExtension()
    {
        var replay = new Tower.Session.Playback.PracticeReplay.Playback(File.ReadAllBytes(Path.Combine(
            TestContext.CurrentContext.TestDirectory, "Baseline", "colossus-v65.replay")));
        Assert.That(replay.World.SnapshotSize, Is.EqualTo(24_792));
        replay.Seek(650);
        replay.Seek(26);
        replay.Seek(replay.FrameCount);
    }

    [Test]
    public void RecoveryAndControlAreIndependent()
    {
        var w = new CoopWorld(GameplayConfiguration.Current, chakramMask: 1);
        w.FixtureChakrams[0] = new() { Mode = CoopWorld.ChakramMode.Flying, Controller = 1 };
        var r = w.Weapon(CoopWorld.ArrowCapacity);
        Assert.That((r.Source, r.Controller, r.RecoveryPlayer, r.Possessor), Is.EqualTo((0, 1, 0, -1)));
        w.FixtureArrows[0] = new() { Mode = 2, OriginalOwner = 1, Owner = 0, SupportTile = 3 };
        var a = w.Weapon(0);
        Assert.That((a.Source, a.Controller, a.Support, a.RecoveryPlayer), Is.EqualTo((1, 0, 2, -1)));
    }

    // Pin full pre-possession snapshots, not just the restore round trip.
    [TestCase(0, 0, 1, "5F1DE9025FF4DACDF9F3602267500084ABB4FCF9C50D969751777523254C1154")]
    [TestCase(15, 0, 1, "F4EE80DAD9B512B28E1A2AE881474D0E09248F532C666AC83E2548CC4DBE383B")]
    [TestCase(0, 15, 1, "B333B195A7B2070B710933AF898CFE4AC267039DCBF901B3D1B40C9A1D989F2D")]
    [TestCase(2, 4, 1, "D9515E5EE4A94386EDCFFA413A80BAA820FE13759F27AD3D3FF7699426137989")]
    [TestCase(2, 4, 2, "B15EC7BE2E6B2D02F903ACF216BBF8421F9EA454397671B59D16B8D6D6F038FF")]
    [TestCase(2, 4, 3, "BB3D12FBB0EDC8C684A5E4E349701992181B2CAFACD42D558E21E1087864FD3A")]
    public void FourPlayerTrace(int spear, int ring, int capacity, string expected)
    {
        var t = GameplayConfiguration.Current;
        var tuning = t with
        {
            // The v65 trace predates buffered Chakram throws and refills bows on return.
            LegacyNoChakramDashShots = true,
            LegacyBowRefill = true,
            Peltast = t.Peltast with { InventoryCapacity = capacity },
            Chakram = t.Chakram with { InventoryCapacity = capacity }
        };
        var w = new CoopWorld(tuning, playerCount: 4, peltastMask: spear, chakramMask: ring);
        var prior = new CoopWorld(tuning with { LegacyPartialLaunchClearance = true },
            playerCount: 4, peltastMask: spear, chakramMask: ring);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var input = new CoopInput[4];
        var bytes = new byte[w.SnapshotSize];
        for (int i = 0; i < 480; i++)
        {
            for (int n = 0; n < 4; n++)
            {
                int age = i + n * 17;
                input[n] = (age % 120 < 60 ? Right : Left) | (age % 83 < 12 ? Jump : 0) |
                    (age % 49 < 7 ? Shoot : 0) | (age % 73 == 0 ? Dodge : 0);
            }
            w.Step(input);
            prior.Step(input);
            SaveWithPriorClearance(w, prior, bytes);
            // C1 appends custody and hazard records after the complete v65 payload.
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes, 65);
            sha.AppendData(bytes.AsSpan(0, 24_792));
        }
        Assert.That(w.Stats.Shots, Is.Positive);
        Assert.That(Convert.ToHexString(sha.GetHashAndReset()), Is.EqualTo(expected));
    }

    // v69 also tracks the shaft of stationary and enemy shots. Project only that
    // extra overlap onto the reference format, leaving live gameplay untouched.
    internal static void SaveWithPriorClearance(CoopWorld world, CoopWorld prior, byte[] bytes)
    {
        Span<int> changed = stackalloc int[CoopWorld.ArrowCapacity];
        int count = 0;
        for (int i = 0; i < world.Arrows.Length; i++)
        {
            if (world.Arrows[i].Cleared != 2 || prior.Arrows[i].Cleared != 1) continue;
            changed[count++] = i;
            world.FixtureArrows[i].Cleared = 1;
        }
        world.Save(bytes);
        foreach (int i in changed[..count]) world.FixtureArrows[i].Cleared = 2;
    }
}
