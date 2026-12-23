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
        Assert.That(GameplayConfiguration.LegacyReplayFingerprint,
            Is.EqualTo("95983B572B8E8B4691D2731778456B9FCF2774415CBDFE9A95100B544C1A03FB"));
        Assert.That(GameplayConfiguration.Fingerprint, Is.Not.EqualTo(GameplayConfiguration.LegacyReplayFingerprint));
        Assert.That(Convert.ToHexString(NetworkProfile.Fingerprint),
            Is.EqualTo("99AFABB0E028F4C8AF1E83278377F52718AFC1B73085BFBE75186291D434409B"));
    }

    [TestCase("B66B697AF4300BC715827AAEC5E36ED69D690B90BBEF5A2B4CB8801FA2512241", 13, 4)]
    [TestCase("AA38D8AC9247E1D7DAC09D931F1FD4A07EF3FB05AE4533894C4E31AACF8E7BD2", 14, 6)]
    public void ArrowResizeRetainsThePreviousReplayTuning(string previousFingerprint, int length, int thickness)
    {
        var replay = GameplayConfiguration.ReplayTuning(previousFingerprint);
        var current = GameplayConfiguration.Current;

        Assert.That((current.Arrows.ArrowLengthPixels, current.Arrows.ArrowThicknessPixels), Is.EqualTo((14, 5)));
        Assert.That((replay.Arrows.ArrowLengthPixels, replay.Arrows.ArrowThicknessPixels), Is.EqualTo((length, thickness)));
        Assert.That(GameplayConfiguration.Fingerprint, Is.Not.EqualTo(previousFingerprint));
    }

    [Test]
    public void TuningLoaderPreservesDefaultsAndRejectsUnknownFields()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{}");
            var defaults = ConfigFile.Read(path, ConfigJson.Default.PlayerTuning, new PlayerTuning());
            Assert.That(defaults.DodgeBufferTicks, Is.EqualTo(new PlayerTuning().DodgeBufferTicks));

            File.WriteAllText(path, """{"Unknown":1}""");
            Assert.Throws<JsonException>(() => ConfigFile.Read(path, ConfigJson.Default.PlayerTuning, new PlayerTuning()));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void RespawnDefaultsPreserveOriginalRecordingAndPartialOverrides()
    {
        const string original = "FF80B8D65EF62C26014C312254CAB0DABFB777C0478DD7BA59BDDE0E3FE62849";
        var defaults = new RespawnTuning();
        Assert.That(GameplayConfiguration.ReplayTuning(original).Player.Respawn, Is.EqualTo(defaults));
        Assert.That(ReplayProfiles.HasMatchRules(original), Is.True);
        var old = ConfigFile.DeserializeWithDefaults("{}", ConfigJson.Default.PlayerTuning, new PlayerTuning());
        Assert.That(old.Respawn, Is.EqualTo(defaults));
        var edited = ConfigFile.DeserializeWithDefaults("""{"Respawn":{"ReviveHoldTicks":17,"ReviverProtectionTicks":0}}""",
            ConfigJson.Default.PlayerTuning, new PlayerTuning());
        Assert.That(edited.Respawn, Is.EqualTo(defaults with { ReviveHoldTicks = 17, ReviverProtectionTicks = 0 }));
        var fields = new GameplayFingerprint(CoopWorld.StateVersion, CoopWorld.Width, CoopWorld.Height,
            new GameplayTuning { Player = old });
        Assert.That(GameplayFingerprint.Hash(fields with { Tuning = fields.Tuning with { Player = edited } }),
            Is.Not.EqualTo(GameplayFingerprint.Hash(fields)));
    }

    [Test]
    public void InvalidRespawnSettingsAreRejected()
    {
        var player = GameplayConfiguration.Current.Player;
        var settings = player.Respawn;
        foreach (var invalid in new[] { settings with { DelayTicks = 0 }, settings with { ProtectionTicks = -1 },
            settings with { ReviveStartDistancePixels = 0 }, settings with { ReviveHoldDistancePixels = 15 },
            settings with { ReviveHoldTicks = 0 }, settings with { RevivedProtectionTicks = -1 },
            settings with { ReviverProtectionTicks = -1 } })
            Assert.Throws<InvalidDataException>(() => GameplayConfiguration.ValidatePlayer(player with { Respawn = invalid }));
    }

    [Test]
    public void GeneratedNetworkReaderRequiresProfiles()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("{}", ConfigJson.Default.Configuration));
    }

    [Test]
    public void EnemyTuningPreservesOmittedDefeatDefaultsAndExplicitZero()
    {
        var settings = ConfigFile.DeserializeWithDefaults("""{"Flyer":{},"Flying5":{"DefeatTicks":0}}""",
            ConfigJson.Default.EnemySettings, new GameplayConfiguration.EnemySettings { Flyer = new(), BellEye = new(), Flying5 = new() },
            ["BellEye", "Flying5"]);

        Assert.That(settings.Flyer.DefeatTicks, Is.EqualTo(new FlyingEyeTuning().DefeatTicks));
        Assert.That(settings.Flyer.DefeatTravelPixels, Is.EqualTo(new FlyingEyeTuning().DefeatTravelPixels));
        Assert.That(settings.Flyer.DefeatFallPixels, Is.EqualTo(new FlyingEyeTuning().DefeatFallPixels));
        Assert.That(settings.BellEye, Is.Null);
        Assert.That(settings.Flying5.DefeatTicks, Is.Zero);
        Assert.That(settings.Flying5.DefeatTravelPixels, Is.EqualTo(new BellEyeTuning().DefeatTravelPixels));
        Assert.That(settings.Flying5.DefeatFallPixels, Is.EqualTo(new BellEyeTuning().DefeatFallPixels));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void LegacyLevelNamesSaveWithCanonicalNamesAndKeepTheirFingerprint(bool objectLayout)
    {
        (string Old, string Current)[] names =
        [
            ("Player1", "Player1Spawn"), ("Player2", "Player2Spawn"),
            ("Player3", "Player3Spawn"), ("Player4", "Player4Spawn"),
            ("Archer", "Archer"), ("RedPavise", "ArmorArcher"), ("Flyer", "FlyingEye"), ("Flying5", "BellEye"),
            ("Solid", "SolidBlock"), ("OneWay", "OneWayPlatform"), ("Falling", "FallingPlatform"),
            ("Breakable", "BreakableBlock"), ("MovingX", "HorizontalPlatform"), ("MovingY", "VerticalPlatform"),
            ("JumpPad", "JumpPad"), ("Wings", "Feather"), ("MoonGlass", "Glass"), ("Crusher", "Crusher")
        ];
        var pieces = names.Select((pair, i) => new
        {
            kind = pair.Old, x = 20 + 20 * i, y = i < 4 ? 50 : i < 8 ? 120 : 190,
            width = 1, height = 1, travel = pair.Old is "MovingX" or "MovingY" or "Crusher" ? 10 : 0,
            wave = pair.Old == "RedPavise" ? 1 : 0, flipped = pair.Old == "RedPavise"
        }).ToArray();
        string legacy = objectLayout ? JsonSerializer.Serialize(new { pvP = true, wavesEnabled = true, pieces })
            : JsonSerializer.Serialize(pieces);
        var arena = LevelFiles.Decode(legacy);
        string encoded = LevelFiles.Encode(arena);
        using var saved = JsonDocument.Parse(encoded);
        var array = objectLayout ? saved.RootElement.GetProperty("pieces") : saved.RootElement;
        Assert.That(array.EnumerateArray().Select(p => p.GetProperty("kind").GetString()),
            Is.EqualTo(names.Select(n => n.Current)));
        var loaded = LevelFiles.Decode(encoded);
        Assert.That(loaded.Pieces.ToArray(), Is.EqualTo(arena.Pieces.ToArray()));
        Assert.That(LevelFiles.Fingerprint(loaded), Is.EqualTo(LevelFiles.Fingerprint(arena)));
    }

    [TestCase("pve/world1/world1-1", "DCEBC704CC57C12F1C9E516B9A49037259F034D4AFCABDF234443FB2A907FF7E")]
    [TestCase("pve/world1/world1-2", "3CA9F660EE2572694B63BEDC8327C1901B2E95FCA18CE7CC3FDAAA8E60751C7A")]
    [TestCase("pve/world1/world1-3", "E7648EF85924801E4BD49509071C189F48619AB818BD0FB815D6105929576936")]
    [TestCase("pve/world1/world1-4", "CFA0F93911E117598B437A17CEF3A515134D9AE12C17326345F4A13A3D0D087A")]
    [TestCase("pve/world1/world1-5", "33623A33926D2BD183268A0C0EE3D442331C4EE2C11705574018EEBA09E9887B")]
    [TestCase("../Baseline/E0/high-belfry-v67", "9A82BD2A98B75B20263B211486033C74812B023B63D5993F6DCEE45688E2A5B6")]
    [TestCase("pvp/world1/world1-1", "96FADAF264FE6186FC511D4A7D05B15A7AF69AEA79F374F7BFF2577DA697D944")]
    public void ShippedLevelRoundTripsWithTheReferenceFingerprint(string level, string fingerprint)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Levels", level + ".json");
        var arena = LevelFiles.Decode(File.ReadAllText(path), level.StartsWith("pvp/", StringComparison.Ordinal));
        var roundTrip = LevelFiles.Decode(LevelFiles.Encode(arena));
        Assert.That(Convert.ToHexString(LevelFiles.Fingerprint(arena)), Is.EqualTo(fingerprint));
        Assert.That(Convert.ToHexString(LevelFiles.Fingerprint(roundTrip)), Is.EqualTo(fingerprint));
    }
}
