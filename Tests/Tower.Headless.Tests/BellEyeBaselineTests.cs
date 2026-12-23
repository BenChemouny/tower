using System.Diagnostics;
using System.Security.Cryptography;
using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Playback;
using Tower.Simulation;
using static Tower.Simulation.ArenaPieceKind;
using static Tower.Simulation.CoopInput;

namespace Tower.Headless.Tests;

public sealed class BellEyeBaselineTests
{
    private const string V62 = "76A5886DD8904E866F1E8FF1089B259E0C504129385082F46BCB6F9867194C1E";

    private static CoopWorld Room(GameplayTuning tuning, int players, bool seam) =>
        new(tuning, playerCount: players, arena: new ArenaDefinition([
            new(Player1Spawn, seam ? 408 : 210, 190, 1, 1), new(Player2Spawn, 68, 190, 1, 1),
            new(Player3Spawn, 142, 190, 1, 1), new(Player4Spawn, 300, 190, 1, 1),
            new(SolidBlock, 0, 190, 420, 10), new(ArenaPieceKind.BellEye, seam ? 14 : 210, 104, 1, 1)
        ]));

    private static CoopInput Input(int frame, bool seam) => seam
        ? frame % 120 < 60 ? Right : Left
        : frame % 100 < 12 ? Up | Shoot : 0;

    [TestCase(1, false, "8F9B5E28E3A6E5D3607839CB22C02F978F7C89C570A6577ABDF54EE89A7D6C16")]
    [TestCase(4, true, "CFD23A05F6824603E1560A0C488F38910D5A7E613EEB30818EC0604C8353594A")]
    public void ReferenceTrace(int players, bool seam, string expected)
    {
        var world = Room(GameplayConfiguration.ReplayTuning(V62), players, seam);
        using var trace = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var state = world.InitialSnapshot();
        for (int frame = 0; frame < 720; frame++)
        {
            world.Step([Input(frame, seam), 0, Up | Shoot, 0]);
            world.Save(state);
            trace.AppendData(state);
        }
        Assert.That(Convert.ToHexString(trace.GetHashAndReset()), Is.EqualTo(expected));
    }

    [TestCase(1, false)]
    [TestCase(4, true)]
    public void DedicatedStatePreservesEveryClassicFrame(int players, bool seam)
    {
        var classic = Room(GameplayConfiguration.ReplayTuning(V62), players, seam);
        // Keep the v62 quiver refill so post-respawn inputs produce the same shots.
        var current = Room(GameplayConfiguration.Current with { LegacyBowRefill = true }, players, seam);
        const int id = CoopWorld.BellEye;
        var old = classic.InitialSnapshot();
        var projected = current.InitialSnapshot();
        for (int frame = 0; frame < 720; frame++)
        {
            CoopInput[] input = [Input(frame, seam), 0, Up | Shoot, 0];
            classic.Step(input);
            current.Step(input);
            var state = current.Boss(id);
            ref var actor = ref current.FixtureActors[id];
            var saved = actor;
            Assert.That((actor.CatchVx, actor.CatchVy, actor.DodgeDirX, actor.DodgeDirY, actor.LedgeGraceTicks),
                Is.EqualTo((0, 0, 0, 0, 0)));
            if (actor.Respawn == 0)
            {
                actor.FlyerAttackTick = state.Classic.AttackTick;
                actor.FlyerTarget = state.Classic.Target;
            }
            actor.BellEyeRecoveryStart = state.RecoveryStart;
            actor.BellEyePreviousMuzzleX = state.Classic.PreviousMuzzleX;
            actor.BellEyePreviousMuzzleY = state.Classic.PreviousMuzzleY;
            actor.BellEyeTargetDx = state.Classic.TargetDx;
            actor.BellEyeTargetDy = state.Classic.TargetDy;
            CombatBaselineTests.SaveWithPriorClearance(current, classic, projected);
            actor = saved;
            classic.Save(old);
            Assert.That(projected.AsSpan(4, old.Length - 4).SequenceEqual(old.AsSpan(4)), Is.True, $"Frame {frame}");
            Assert.That(current.Sounds, Is.EqualTo(classic.Sounds));
        }
    }

    [Test]
    public void RecordingSurvivesSeeks()
    {
        var replay = new PracticeReplay.Playback(File.ReadAllBytes(Path.Combine(
            TestContext.CurrentContext.TestDirectory, "Baseline", "solo-v62.replay")));
        replay.Seek(720);
        Assert.That(replay.Position, Is.EqualTo(720));
        Assert.That(replay.World.Actors[CoopWorld.BellEye].Health, Is.EqualTo(2));
        replay.Seek(319);
        replay.Seek(119);
        replay.Seek(720);
    }

    [Test, Explicit("Local benchmark, use a Release build without a debugger.")]
    public void Measure()
    {
        var world = Room(GameplayConfiguration.Current, 4, true);
        for (int i = 0; i < 144; i++) world.Step([Right, 0, 0, 0]);
        var before = world.InitialSnapshot();
        var after = world.InitialSnapshot();
        void Step() => world.Step([Left, Jump, Up | Shoot, Right]);
        void Replay()
        {
            world.Load(before);
            for (int i = 0; i < 12; i++) Step();
        }

        Benchmark("Step", Step);
        Benchmark("Save", () => world.Save(after));
        Benchmark("Load", () => world.Load(before));
        Benchmark("Restore and replay 12", Replay);
        static void Benchmark(string label, Action action)
        {
            for (int i = 0; i < 2000; i++) action();
            double[] samples = new double[7];
            for (int i = 0; i < samples.Length; i++)
            {
                long start = Stopwatch.GetTimestamp();
                for (int j = 0; j < 4000; j++) action();
                samples[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds / 4000;
            }
            Array.Sort(samples);
            TestContext.Progress.WriteLine($"{label} median {samples[3]:F3} us");
        }
    }
}
