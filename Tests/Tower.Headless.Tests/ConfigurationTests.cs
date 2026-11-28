using System.Text.Json;
using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Headless.Tests;

public sealed class ConfigurationTests
{
    [Test]
    public void ShippedTuningAndNetworkFingerprintsMatchTheReferenceBuild()
    {
        Assert.That(GameplayConfiguration.Fingerprint,
            Is.EqualTo("95983B572B8E8B4691D2731778456B9FCF2774415CBDFE9A95100B544C1A03FB"));
        Assert.That(Convert.ToHexString(NetworkProfile.Fingerprint),
            Is.EqualTo("99AFABB0E028F4C8AF1E83278377F52718AFC1B73085BFBE75186291D434409B"));
    }

    [Test]
    public void TuningLoaderPreservesDefaultsAndRejectsUnknownFields()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{}");
            var defaults = ConfigFile.Read<PlayerTuning>(path);
            Assert.That(defaults.DodgeBufferTicks, Is.EqualTo(new PlayerTuning().DodgeBufferTicks));

            File.WriteAllText(path, """{"Unknown":1}""");
            Assert.Throws<JsonException>(() => ConfigFile.Read<PlayerTuning>(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void GeneratedNetworkReaderRequiresProfiles()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("{}", ConfigJson.Default.Configuration));
    }

    [TestCase("pve/world1/world1-1", "29CAC3051B5B4E99573EAF90D586B54CB2B5D194C33AFCE02B3DF9EFE400107C")]
    [TestCase("pve/world1/world1-2", "D4B3C5FE4C60098D05BC0D1EA5969A304EC1732609AAAE758B7DE2BD13DDB121")]
    [TestCase("pvp/world1/world1-1", "D687269DA843D65A17C5A968AEF327B5CB81B0DBD4CD7C2F28495A145FCC902C")]
    public void ShippedLevelRoundTripsWithTheReferenceFingerprint(string level, string fingerprint)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Levels", level + ".json");
        var arena = LevelFiles.Decode(File.ReadAllText(path), level.StartsWith("pvp/", StringComparison.Ordinal));
        var roundTrip = LevelFiles.Decode(LevelFiles.Encode(arena));
        Assert.That(Convert.ToHexString(LevelFiles.Fingerprint(arena)), Is.EqualTo(fingerprint));
        Assert.That(Convert.ToHexString(LevelFiles.Fingerprint(roundTrip)), Is.EqualTo(fingerprint));
    }
}
