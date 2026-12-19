using System.Runtime.InteropServices;
using System.Security.Cryptography;
using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Session.Playback;
using Tower.Session.Practice;
using Tower.Session.Tools;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class BossEncounterTests
{
    [Test]
    public void ColossusSoloClearSeeksThroughArmorAndFinale()
    {
        var replay = new PracticeReplay.Playback(File.ReadAllBytes(Path.Combine(
            TestContext.CurrentContext.TestDirectory, "Baseline", "colossus-v64.replay")));
        replay.Seek(500);
        Assert.That(replay.World.Parts[0].Armor, Is.Not.Zero);
        replay.Seek(2800);
        replay.Seek(135);
        while (replay.Position < replay.FrameCount) replay.Advance();
        Assert.That(replay.World.Phase, Is.EqualTo(RunPhase.Victory));
        Assert.That(replay.World.Results[0].Deaths, Is.Zero);
        Assert.That(replay.World.Parts.Length, Is.Zero);
    }

    [Test]
    public void V63CrusherStillHitsBeforePhysicalCompression()
    {
        var replay = new PracticeReplay.Playback(File.ReadAllBytes(Path.Combine(
            TestContext.CurrentContext.TestDirectory, "Baseline", "crusher-v63.replay")));
        Assert.That(replay.World.SnapshotSize, Is.EqualTo(21_844));
        replay.Seek(240);
        Assert.That(replay.World.Stats.Hits, Is.EqualTo(2));
        Assert.That(replay.World.Stats.Crushed, Is.EqualTo(1));
        replay.Seek(1);
        Assert.That(replay.World.Stats.Hits, Is.EqualTo(1));
    }

    [TestCase("coop-v62.replay", 1200, "CF220EA6A0910A5897417AED73E6189744A7050D7D79A2A0D4D8E1A88AE9C93F")]
    [TestCase("bell-v63.replay", 898, "5D136D3E4F411CB48E3258B2C30D621084A9634995AC779C07166303AAFAA1B2")]
    [TestCase("collector-coop-v66.replay", 1100, "7B055838CA90B710A9B6AE32E0EBE718006E1F954E71841D907377B110DE2AAC")]
    public void HistoricalCoopRecordingStillMatchesEveryConfirmedSnapshot(string file, int total, string digest)
    {
        if (!NativeLibrary.TryLoad("tower_gekko", typeof(GekkoSession).Assembly, null, out var lib))
            Assert.Ignore("Native bridge unavailable.");
        NativeLibrary.Free(lib);
        using var trace = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var replay = GekkoSession.Replay(File.ReadAllBytes(Path.Combine(
            TestContext.CurrentContext.TestDirectory, "Baseline", file)));
        int frames = 0;
        for (int i = 0; !replay.Finished && i < 1500; i++)
            replay.Update(0, (frame, state) =>
            {
                Assert.That(frame, Is.EqualTo(frames++));
                trace.AppendData(state);
            });
        Assert.That(replay.Finished, Is.True);
        Assert.That(frames, Is.EqualTo(total));
        Assert.That(Convert.ToHexString(trace.GetHashAndReset()),
            Is.EqualTo(digest));
    }

    [Test]
    public void CustomizedBossSoloReplaySeeksThroughSlam()
    {
        var tuning = GameplayConfiguration.Current with { Boss = new BossTuning { Hand = new() { Slam = 21 } } };
        var template = BossLevelEditorTests.Prototype().Arena;
        var world = new CoopWorld(tuning, arena: new ArenaDefinition(template.Pieces.ToArray()), solo: true);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("TOWERSOLO2"u8);
        writer.Write(ReplayProfiles.RecordingId(tuning.Boss));
        writer.Write(LevelFiles.Encode(world.Arena));
        writer.Write(world.InitialSnapshot());
        for (int i = 0; i < 660; i++)
        {
            var command = i % 75 == 0 ? CoopInput.Jump : 0;
            world.Step(command, 0);
            writer.Write((ushort)command);
            writer.Write(PracticeReplay.EncodeAssist(ShotAssistMode.Both));
            writer.Write(SHA256.HashData(world.InitialSnapshot()));
        }
        var playback = new PracticeReplay.Playback(stream.ToArray());
        playback.Seek(659);
        playback.Seek(203);
        Assert.That(playback.World.Boss(BellEye).Hand.Step, Is.EqualTo(BossStep.Slam));
        Assert.That(playback.World.Tuning.Boss.Hand.Slam, Is.EqualTo(21));
        playback.Seek(660);
        Assert.That(playback.World.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
    }

    [Test]
    public void LastHitCancelsSimultaneousGift()
    {
        var t = GameplayConfiguration.Current;
        var player = t.Player with { Respawn = t.Player.Respawn with { ReviveHoldTicks = 1, DelayTicks = 1, ProtectionTicks = 0 } };
        var w = Room(2, t with { Rules = new MatchRules(1, 3), Player = player });
        w.FixtureActors[BellEye].StaggerUntil = 10000;
        Advance(w, WaveIntroTicks);
        w.HitPracticePartner();
        Advance(w, 2);
        w.HitPracticePartner();
        Advance(w, 100);
        var body = w.Corpses.ToArray().Single(b => b.Target == 1 && w.IsReturnBody(b));
        w.FixtureActors[0].X = body.X - 6 * Scale;
        Assert.That(w.CanReach(0, body), Is.True);
        var before = w.InitialSnapshot();
        w.Step(Give, 0);
        Assert.That(w.Revives(0), Is.EqualTo(1));
        w.Load(before);
        w.FixtureActors[BellEye].Health = 1;
        ShootEye(w);
        w.Step(Give, 0);
        Assert.That(w.Phase, Is.EqualTo(RunPhase.Victory));
        Assert.That(w.Revives(0), Is.Zero);
    }

    [Test]
    public void FinalSlamAndDefeatRetryRestoreTerrainAndChannels()
    {
        var w = HandWorld();
        w.FixtureActors[BellEye].Health = 2;
        Advance(w, 37);
        Assert.That(w.Boss(BellEye).Phase, Is.EqualTo(2));
        Assert.That(w.Stats.FallenTiles, Is.EqualTo(1));
        w.FixtureActors[BellEye].Health = 1;
        ShootEye(w);
        Advance(w, 1);
        Assert.That(w.Boss(BellEye).Stage, Is.EqualTo(EncounterStage.Finishing));
        var final = w.InitialSnapshot();
        Advance(w, w.Tuning.Boss.FinaleTicks);
        Assert.That(w.Phase, Is.EqualTo(RunPhase.Victory));
        var expected = w.InitialSnapshot();
        w.Load(final);
        Advance(w, w.Tuning.Boss.FinaleTicks);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(expected));
        int tick = w.Tick;
        w.Step(RetryRun, 0);
        Assert.That(w.Tick, Is.EqualTo(tick + 1));
        Assert.That(w.Tiles[1].Mode, Is.Zero);
        Assert.That(w.Tiles[0].Y, Is.EqualTo(190 * Scale));
        Assert.That(w.Boss(BellEye).Hand.Step, Is.EqualTo(BossStep.Idle));
    }

    [Test]
    public void AllWorkbenchKnobsRoundTripAtBothBounds()
    {
        var initial = new BossDraft(GameplayConfiguration.Current.Boss) { Players = 3 };
        foreach (var (_, rows) in BossParameter.Pages.Concat(BossParameter.PrototypePages))
            foreach (var field in rows)
                foreach (int sign in new[] { -1, 1 })
                {
                    var draft = initial;
                    for (int i = 0; i < (field.Labels?.Length ?? 1801); i++)
                        draft = field.Adjust(draft, sign);
                    BossConfiguration.Validate(draft.Settings);
                    Assert.That(field.Write(draft, field.Read(initial)), Is.EqualTo(initial), field.Name);
                }
    }
}
