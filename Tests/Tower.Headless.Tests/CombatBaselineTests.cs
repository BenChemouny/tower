using System.Security.Cryptography;
using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Headless.Tests;

public class CombatBaselineTests
{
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
        var w = new CoopWorld(t with
        {
            Peltast = t.Peltast with { InventoryCapacity = capacity },
            Chakram = t.Chakram with { InventoryCapacity = capacity }
        }, playerCount: 4, peltastMask: spear, chakramMask: ring);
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
            w.Save(bytes);
            sha.AppendData(bytes);
        }
        Assert.That(w.Stats.Shots, Is.Positive);
        Assert.That(Convert.ToHexString(sha.GetHashAndReset()), Is.EqualTo(expected));
    }
}
