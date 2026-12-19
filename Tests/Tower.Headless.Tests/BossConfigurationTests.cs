using System.Text.Json;
using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Headless.Tests;

public sealed class BossConfigurationTests
{
    [Test]
    public void OriginalV63ProfileStillResolvesTheTwoPhasePrototype()
    {
        const string original = "7673A8A631AAA9BF62A87B917A6F6F03DB6DBC51C6CF19B9C31878672464E639";
        Assert.That(ReplayProfiles.HasMatchRules(original), Is.True);
        var settings = GameplayConfiguration.ReplayTuning(original).Boss;
        Assert.That(settings.PhaseTwoPercent, Is.EqualTo(50));
        Assert.That(settings.Hover.Amplitude, Is.EqualTo(32));
        Assert.That(settings.Defense.Interrupt, Is.EqualTo(InterruptRule.Stagger));
    }

    [Test]
    public void CustomRecordingRestoresItsOwnValidatedSettings()
    {
        var original = GameplayConfiguration.Current.Boss;
        var boss = original with { Hand = original.Hand with { Slam = 22 } };
        string id = ReplayProfiles.RecordingId(boss);
        Assert.That(ReplayProfiles.HasMatchRules(id), Is.True);
        Assert.That(GameplayConfiguration.ReplayTuning(id).Boss, Is.EqualTo(boss));
        Assert.That(GameplayConfiguration.Current.Boss, Is.EqualTo(original));
        Assert.Throws<InvalidDataException>(() => GameplayConfiguration.ReplayTuning(new string('0', 64) + id[64..]));
        Assert.Throws<InvalidDataException>(() => GameplayConfiguration.ReplayTuning(id[..^3]));
    }

    [Test]
    public void DefaultsAndRoundTrip()
    {
        var path = Path.GetTempFileName();
        try
        {
            Assert.That(BossConfiguration.Read(), Is.EqualTo(new BossTuning()));
            File.WriteAllText(path, """{"Hand":{"Slam":21,"SlamCurve":"QuadIn"}}""");
            var settings = BossConfiguration.Read(path);
            Assert.That(settings.Hand, Is.EqualTo(new HandSettings { Slam = 21, SlamCurve = Easing.QuadIn }));
            BossConfiguration.Save(settings, path);
            Assert.That(BossConfiguration.Read(path), Is.EqualTo(settings));
            Assert.Throws<InvalidDataException>(() => BossConfiguration.Save(settings with { Solo = null }, path));
            Assert.That(BossConfiguration.Read(path), Is.EqualTo(settings));
            File.WriteAllText(path, """{"Hand":{"SlamMs":5}}""");
            Assert.Throws<JsonException>(() => BossConfiguration.Read(path));
        }
        finally { File.Delete(path); }
    }

    [Test]
    public void InvalidSettingsRejectedAndOnlyModernHashesIncludeBossSettings()
    {
        var b = new BossTuning();
        foreach (var bad in new[] { b with { Hand = new() { Slam = 0 } }, b with { Solo = new() { Targets = 2 } },
            b with { Defense = new() { Width = 15 } }, b with { Hover = new() { Curve = (Easing)314 } },
            b with { Volley = new() { Pulses = -2 } }, b with { Targeting = null }, b with { PhaseTwoPercent = 100 },
            b with { Order = (BossOrder)91 }, b with { SplitPercent = 101 } })
            Assert.Throws<InvalidDataException>(() => BossConfiguration.Validate(bad));

        var t = GameplayConfiguration.Current;
        var changed = t with { Boss = b with { Hand = new() { Slam = 13 } } };
        string Hash(int version, GameplayTuning tuning) => GameplayFingerprint.Hash(new(version, 420, 240, tuning));
        Assert.That(Hash(63, t), Is.Not.EqualTo(Hash(63, changed)));
        Assert.That(Hash(62, t), Is.EqualTo(Hash(62, changed)));
    }
}
