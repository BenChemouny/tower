using System.Runtime.InteropServices;
using NUnit.Framework;
using Tower.Session;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Simulation;
using static Tower.Simulation.ArenaPieceKind;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed class RelayTests
{
    private static ArenaDefinition Room(int players = 4)
    {
        List<ArenaPiece> pieces =
        [
            new(Player1Spawn, 50, 160, 1, 1), new(Player2Spawn, 155, 160, 1, 1),
            new(Player3Spawn, 260, 160, 1, 1), new(Player4Spawn, 365, 160, 1, 1),
            new(SolidBlock, 0, 160, Width, 10)
        ];
        // At four slots each arrow can reach the next player around the wrap.
        // In smaller parties a crusher takes the place of the missing last shot.
        if (players < 4) pieces.Add(new(Crusher, 40, 80, 20, 10, 70));
        return new ArenaDefinition(pieces, pvp: true);
    }

    private static void Hit(CoopWorld w, int slot)
    {
        var actor = w.Actors[slot];
        w.FixtureBullets[slot] = new Bullet
        {
            Owner = FirstFlyer, OriginalOwner = FirstFlyer, Expires = w.ActionTick + 10,
            X = actor.X, Y = actor.Y - 5 * Scale, Vx = Scale, LaunchSpeed = Scale
        };
    }

    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void LocalReplayDrawFinalAndRematch(int count)
    {
        using var session = new SessionController(null, null);
        session.OpenPractice(level: new("test", "relay", Room()), players: count, weaponMask: 0x42, playRun: true, rules: new MatchRules(3, 4));
        var w = session.World;
        int mask = w.WeaponMask;
        for (int round = 1; round <= 4; round++)
        {
            Assert.That(w.Round, Is.EqualTo(round));
            int start = w.Tick;
            for (int t = 0; t < w.RoundIntroTicks; t++) session.Update(CoopInput.Right);
            Assert.That(w.ActionTick, Is.Zero);
            for (int t = 0; t < 110; t++) session.Update(0);
            for (int i = 0; i < count - 1; i++) Hit(w, i);
            session.Update(0);
            var before = w.InitialSnapshot();
            Assert.That(w.Actors[0].Respawn, Is.EqualTo(int.MaxValue));
            for (int i = 0; i < LastShotTicks; i++) session.Update(0);
            Assert.That(w.RoundWinner, Is.EqualTo(count - 1));
            if (round == 1)
            {
                // Overwrite the predicted win with a trade one tick apart.
                w.Load(before);
                Hit(w, count - 1);
                session.Update(0);
                Assert.That(w.RoundWinner, Is.EqualTo(-1));
            }
            Assert.That(w.Phase, Is.EqualTo(RunPhase.RoundOver));
            Assert.That(w.Points[count - 1], Is.EqualTo(round - 1));
            for (int t = 0; t < ResultDelay; t++) session.Update(0, (ulong)ContinueRound << 16);
            Assert.That(session.ResultsReady, Is.True);
            session.ReplayRound();
            session.Update(0);
            int frames = 0;
            while (w.WatchingRound && frames++ < 300)
            {
                var shown = session.RenderWorld;
                Assert.That(shown.Tick, Is.EqualTo(w.ReplayTick));
                if (shown.Tick == w.RunEndTick)
                    Assert.That(shown.RoundWinner, Is.EqualTo(w.RoundWinner));
                session.Update(0);
            }
            Assert.That(frames, Is.EqualTo(ReplayFrames * 2));
            session.RetryRun();
            session.Update(0);
            Assert.That(w.Tick, Is.GreaterThan(start));
        }
        Assert.That(w.Phase, Is.EqualTo(RunPhase.Victory));
        for (int t = 0; t < 100; t++) session.Update(ContinueRound);
        Assert.That(w.Round, Is.EqualTo(4));
        session.RetryRun();
        session.Update(0);
        Assert.That(w.Points.ToArray(), Is.All.Zero);
        Assert.That(w.Round, Is.EqualTo(1));
        Assert.That(w.WeaponMask, Is.EqualTo(mask));
        Assert.That(w.RunStartTick, Is.EqualTo(w.Tick));
        Assert.That(w.Actors[..count].ToArray().All(a => a.Respawn == 0), Is.True);
    }

    [TestCase(3, new[] { 0, 0, 1 }, 0)]
    [TestCase(3, new[] { 1, 1, -1 }, 1)]
    [TestCase(2, new[] { 1, 0, -1, 1 }, 1)]
    [TestCase(5, new[] { 0, 0, 0, 1, 1 }, 0)]
    public void FixedRoundsUseTheLeaderAndExtendOnlyTies(int limit, int[] wins, int leader)
    {
        var tuning = GameplayConfiguration.Current with { Rules = new MatchRules(3, limit) };
        var world = new CoopWorld(tuning, arena: Room(), playerCount: 2, playRun: true);
        foreach (int winner in wins)
        {
            Assert.That(world.Phase, Is.EqualTo(RunPhase.Playing));
            while (world.RunTicks <= world.RoundIntroTicks) world.Step([0, 0]);
            for (int i = 0; i < 2; i++) if (winner != i) Hit(world, i);
            for (int i = 0; i < LastShotTicks + ResultDelay + 2; i++) world.Step([0, 0]);
            Assert.That(world.RoundWinner, Is.EqualTo(winner));
            var checkpoint = world.InitialSnapshot();
            world.Step([ContinueRound, 0]);
            var expected = world.InitialSnapshot();
            world.Load(checkpoint);
            world.Step([ContinueRound, 0]);
            Assert.That(world.InitialSnapshot(), Is.EqualTo(expected));
        }
        Assert.That(world.Phase, Is.EqualTo(RunPhase.Victory));
        Assert.That(world.RoundWinner, Is.EqualTo(leader));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void OvertimeKeepsTiedSeatsAcrossDrawRollbackAndRematch(bool legacy)
    {
        var tuning = GameplayConfiguration.Current with { Rules = new MatchRules(3, 2), LegacyOpenOvertime = legacy };
        var w = new CoopWorld(tuning, arena: Room(), playerCount: 4, playRun: true);
        foreach (int winner in new[] { 1, 3, -1, 3 })
        {
            while (w.RunTicks <= w.RoundIntroTicks) w.Step([0, 0, 0, 0]);
            for (int i = 0; i < 4; i++)
            {
                bool active = legacy || w.Round <= 2 || i is 1 or 3;
                Assert.That(w.IsTangible(i), Is.EqualTo(active));
                if (active && i != winner) Hit(w, i);
            }
            for (int t = 0; t < LastShotTicks + ResultDelay + 2; t++) w.Step([0, 0, 0, 0]);
            Assert.That(w.RoundWinner, Is.EqualTo(winner));
            var before = w.InitialSnapshot();
            w.Step([ContinueRound, 0, 0, 0]);
            var after = w.InitialSnapshot();
            w.Load(before);
            w.Step([ContinueRound, 0, 0, 0]);
            Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
        }
        Assert.That(w.Phase, Is.EqualTo(RunPhase.Victory));
        Assert.That(w.Points.ToArray(), Is.EqualTo(new[] { 0, 1, 0, 2 }));
        for (int t = 0; t <= ResultDelay; t++) w.Step([RetryRun, 0, 0, 0]);
        Assert.That(w.Round, Is.EqualTo(1));
        Assert.That(w.Actors[..4].ToArray().All(a => a.Respawn == 0), Is.True);
    }

    [Test]
    public void LegacyAndPracticeStayUnscored()
    {
        var tuning = GameplayConfiguration.Current;
        var old = new CoopWorld(tuning with { LegacyUnscoredPvP = true }, arena: Room(), playRun: true);
        Assert.That(old.SnapshotSize, Is.EqualTo(18_964));
        Assert.That(old.InRun, Is.False);
        Assert.That(new CoopWorld(tuning, arena: Room()).InRun, Is.False);
    }

    // Same native roster transport as Steam and Direct UDP. Delay each direction
    // by four updates so remote shots and host result inputs force prediction.
    internal sealed class Wire : IRollbackTransport
    {
        public Wire Other;
        public int Clock;
        private readonly Queue<(int Due, byte[] Packet)> queue = new();
        public string Failure => null;
        public void Send(byte[] packet, int size) => Other.queue.Enqueue((Clock + 4, packet[..size]));
        public void Receive(Action<IntPtr, int> receiver)
        {
            while (queue.TryPeek(out var item) && item.Due <= Clock)
            {
                var handle = GCHandle.Alloc(queue.Dequeue().Packet, GCHandleType.Pinned);
                try { receiver(handle.AddrOfPinnedObject(), item.Packet.Length); }
                finally { handle.Free(); }
            }
        }
        public void Dispose() { }
    }

    private static CoopInput Controls(CoopWorld w, int slot, bool replayed)
    {
        if (w.RunEnded)
        {
            if (slot != 0 || w.WatchingRound || w.Tick - w.RunEndTick < 68) return 0;
            if (w.Phase == RunPhase.Victory) return RetryRun;
            return w.Round == 1 && !replayed ? ReplayRound : ContinueRound;
        }
        int t = w.RunTicks - w.RoundIntroTicks;
        if (t < 0) return 0;
        if (w.Round == 1) return t < 10 && (w.PlayerCount == 4 || slot < w.PlayerCount - 1) ? CoopInput.Shoot | CoopInput.Right : 0;
        return slot > 0 && t < 10 ? CoopInput.Shoot | CoopInput.Left : 0;
    }

    [TestCase(2, 2)]
    [TestCase(3, 3)]
    [TestCase(4, 2)]
    [TestCase(4, 3)]
    [TestCase(4, 4)]
    public void NativePeersAgreeThroughDrawReplayAndRematch(int players, int peers)
    {
        if (!NativeLibrary.TryLoad("tower_gekko", typeof(GekkoSession).Assembly, null, out var lib))
            Assert.Ignore("Build the native rollback bridge and put it on the library path.");
        NativeLibrary.Free(lib);
        ulong[] owners = players == peers ? Enumerable.Range(1, peers).Select(i => (ulong)i).ToArray() :
            peers == 2 ? [1, 1, 2, 2] : [1, 1, 2, 3];
        int FirstSlot(int peer) => Array.IndexOf(owners, (ulong)peer + 1);
        var wires = Enumerable.Range(0, peers).Select(_ => new Dictionary<ulong, IRollbackTransport>()).ToArray();
        for (int i = 0; i < peers; i++)
            for (int j = 0; j < i; j++)
            {
                var a = new Wire();
                var b = new Wire { Other = a };
                a.Other = b;
                wires[i][(ulong)j + 1] = a;
                wires[j][(ulong)i + 1] = b;
            }
        var sessions = new List<GekkoSession>();
        var traces = wires.Select(_ => new Dictionary<int, byte[]>()).ToArray();
        var clips = wires.Select(_ => new Dictionary<int, byte[]>()).ToArray();
        bool replayed = false, won = false, rematch = false;
        try
        {
            for (int i = 0; i < peers; i++)
                sessions.Add(GekkoSession.ConnectRoster(FirstSlot(i), owners, wires[i], i == 0, 1, 12, Room(players), rules: new MatchRules(2, 4)));
            for (int clock = 0; clock < 3600; clock++)
            {
                for (int i = 0; i < peers; i++)
                {
                    foreach (Wire wire in wires[i].Values) wire.Clock = clock;
                    var s = sessions[i];
                    var w = s.World;
                    int first = FirstSlot(i);
                    ulong extra = first + 1 < players && owners[first + 1] == owners[first] ? (ulong)Controls(w, first + 1, replayed) << (16 * (first + 1)) : 0;
                    s.Update(Controls(w, first, replayed), additionalInputs: extra,
                        onSave: (f, bytes) => traces[i][f] = bytes.ToArray());
                    Assert.That(s.Failure, Is.Null);
                    if (w.WatchingRound)
                    {
                        replayed = true;
                        var view = s.Clip.Frame(w);
                        Assert.That(view.Tick, Is.EqualTo(w.ReplayTick));
                        clips[i][view.Tick] = view.InitialSnapshot();
                    }
                    if (w.Phase == RunPhase.Victory && s.ConfirmedTick >= w.RunEndTick)
                    {
                        Assert.That(w.Round, Is.EqualTo(4));
                        Assert.That(w.Points.ToArray(), Is.EqualTo(Enumerable.Repeat(0, players - 1).Append(3)));
                        won = true;
                    }
                }
                if (won && sessions.All(s => s.World.Round == 1 && s.World.RunTicks > 40))
                {
                    rematch = true;
                    break;
                }
                if (!sessions.All(s => s.Connected)) Thread.Sleep(1);
            }
            int confirmed = sessions.Min(s => s.ConfirmedTick);
            Assert.That(rematch, Is.True, string.Join(" / ", sessions.Select(s =>
                $"{s.World.Tick} {s.World.Phase} R{s.World.Round} {string.Join(',',s.World.Points.ToArray())}")));
            Assert.That(sessions.Any(s => s.Stats.Rollbacks > 0), Is.True);
            Assert.That(clips.All(c => c.Count > 15), Is.True);
            using var replay = GekkoSession.Replay(sessions[0].FinishRecording());
            int checkedFrames = 0;
            for (int i = 0; i < 4000 && !replay.Finished; i++)
            {
                replay.Update(0, (f, snapshot) =>
                {
                    Assert.That(snapshot.AsSpan().SequenceEqual(traces[0][f]), Is.True, $"recorded frame {f}");
                    checkedFrames++;
                });
                Assert.That(replay.Failure, Is.Null);
            }
            Assert.That(replay.Finished && checkedFrames >= confirmed - 1, Is.True);
            for (int i = 1; i < peers; i++)
            {
                for (int f = 0; f < confirmed; f++)
                    Assert.That(traces[i][f].AsSpan().SequenceEqual(traces[0][f]), Is.True, $"frame {f}");
                foreach (var (tick, snapshot) in clips[i])
                    Assert.That(snapshot.AsSpan().SequenceEqual(traces[0][tick - 1]), Is.True, $"replay tick {tick}");
            }
        }
        finally { foreach (var session in sessions) session.Dispose(); }
    }
}
