using System.Buffers.Binary;
using System.Security.Cryptography;
using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Headless.Tests;

public sealed class SnapshotCompatibilityTests
{
    // Each digest covers all 360 consecutive four-player snapshots from aeb6523.
    // Comparing two worlds alone would miss a change shared by both paths.
    [TestCase(42, 12_520, "95983B572B8E8B4691D2731778456B9FCF2774415CBDFE9A95100B544C1A03FB",
        "68F10720DAE31C96EDA37414EF98528CD9E49782CB270C6DCFAFE4F27DD19BCD")]
    [TestCase(43, 17_448, "86A660B0FD94913537790BCA0D217ABF1BB2BC142D1B7A9A2E9866289761DC9E",
        "AE226476F745B55024A4D0F0C1B70A6053F69E6CB189CEB0831733082F6F9DA0")]
    [TestCase(44, 17_672, "AECCAD5FB23D6B3D816DF48F69B94A12671B345D2BB450567045D0D7E56EADFB",
        "5B1CDFABFA16D3380297BF81CC78805740BFA61238664F7F2995CAF4175FFD47")]
    [TestCase(45, 18_856, "72734482AC3EB24827875D92E1E1871B7CB3B8408D59DB9A8B5785FADF285ECB",
        "C3A8B2AF4EE2A49E6DD405037C3D53109A483CCD7E5A1C5B61F6FDB2412BC94A")]
    [TestCase(46, 18_904, "E1B86A7FA09BB62B1F531DDE29ECDC37F74CCCAADBC824AB07E5C297B605EE08",
        "9E195727ACB0875C1D76DC6EECC7EF0338CDF1A65BF1A9BEB89152275AC3D63B")]
    [TestCase(47, 18_904, "110CDE0221027F41C47D54EB94EA611FA37F1C51813673C9B07F642DBBA5F912",
        "00266DEB875E519F87945358A8FA51D34B5C07D5593A66E03D5E1B4E638B301B")]
    public void RestoringOverPredictedTicksMatchesReference(int version, int size, string fingerprint, string digest)
    {
        var tuning = GameplayConfiguration.ReplayTuning(fingerprint);
        var live = new CoopWorld(tuning, playerCount: 4, peltastMask: version >= 43 ? 2 : 0, chakramMask: version >= 44 ? 4 : 0);
        var rollback = new CoopWorld(tuning, playerCount: 4);
        var expected = live.InitialSnapshot();
        var actual = new byte[size];
        Assert.That(expected.Length, Is.EqualTo(size));
        Assert.That(BinaryPrimitives.ReadInt32LittleEndian(expected), Is.EqualTo(version));

        using var trace = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int frame = 0; frame < 360; frame++)
        {
            if (frame % 47 == 0)
            {
                for (int i = 0; i < 8; i++)
                    Step(rollback, frame + i);
                rollback.Load(expected);
            }
            Step(live, frame);
            Step(rollback, frame);
            live.Save(expected);
            rollback.Save(actual);
            Assert.That(actual.AsSpan().SequenceEqual(expected), Is.True, $"Frame {frame}");
            trace.AppendData(expected);
        }
        Assert.That(Convert.ToHexString(trace.GetHashAndReset()), Is.EqualTo(digest));
    }

    private static void Step(CoopWorld world, int frame)
    {
        ReadOnlySpan<CoopInput> pattern =
        [
            Right, Right | Jump, Right, Right | Shoot, Right, Right | Down, Right | Down,
            Left, Left | Up, Left | ShootAlt, Left, Dodge, 0, Left | Dodge, Right, Jump, 0
        ];
        Span<CoopInput> inputs = stackalloc CoopInput[4];
        for (int slot = 0; slot < inputs.Length; slot++)
            inputs[slot] = pattern[(frame / 4 + slot * 3) % pattern.Length];
        if (frame == 3)
        {
            inputs[0] |= SpawnArcher;
            inputs[1] |= SpawnFlyingEye;
            inputs[2] |= SpawnBellEye;
        }
        world.Step(inputs, seeking: frame % 70 < 35);
    }
}
