using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Session.Steam;
using Tower.Simulation;

namespace Tower.Diagnostics;

internal static partial class CoopDiagnostics
{
    private sealed record PeerSummary(
        [property: JsonPropertyName("slot")] int Slot, byte InputDelay, byte Prediction,
        int? ReadyProfile, int? ReadyRtt, double? ReadyLossPercent,
        [property: JsonPropertyName("tick")] int Tick, uint LastPing, float AveragePing,
        float Jitter, int Wave, bool WavesCleared, uint Rollbacks, uint MaxRollback,
        uint Stalls, double LongestStallMs);

    [JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
    [JsonSerializable(typeof(PeerSummary))]
    [JsonSerializable(typeof(ReplaySummary))]
    private sealed partial class DiagnosticsJson : JsonSerializerContext
    {
    }

    private static void CheckSteamLevelSelection()
    {
        var arena = ArenaDefinition.Default;
        var pve = new LevelFile("world1", "world1-1", arena);
        var pvp = pve with { Arena = new ArenaDefinition(arena.Pieces.ToArray(), pvp: true) };
        var edited = pve with
        {
            Arena = new ArenaDefinition(arena.Pieces.ToArray()
            .Append(new ArenaPiece(ArenaPieceKind.SolidBlock, 40, 200, 10, 10)))
        };
        var guestCopy = pve with { Arena = LevelFiles.Decode(LevelFiles.Encode(arena)) };
        string host = SteamLevelSelection.Encode(pve);
        string lf = LevelFiles.Encode(arena).ReplaceLineEndings("\n");
        string crlf = lf.ReplaceLineEndings("\r\n");
        // Captured from the default layout before the entity rename, using canonical Windows line endings.
        byte[] windowsHash = Convert.FromHexString("6ADA3E5D63199FB71EDEF645FE268EB2005E2A15D417615990AD6BB167878025");
        if (!LevelFiles.Fingerprint(LevelFiles.Decode(lf)).AsSpan().SequenceEqual(windowsHash) ||
            !LevelFiles.Fingerprint(LevelFiles.Decode(crlf)).AsSpan().SequenceEqual(windowsHash))
            throw new InvalidOperationException("The level fingerprint must match the Windows wire format on every platform.");
        if (SteamLevelSelection.Resolve(host, new[] { pvp, guestCopy }, out var matchingError) != guestCopy ||
            matchingError != null ||
            SteamLevelSelection.Resolve(host, new[] { edited }, out var changedError) != null ||
            !changedError.StartsWith("LEVEL FILE DIFFERS:", StringComparison.Ordinal) ||
            SteamLevelSelection.Resolve(host, new[] { pvp }, out var missingError) != null ||
            !missingError.StartsWith("LEVEL MISSING:", StringComparison.Ordinal))
            throw new InvalidOperationException("Steam level selection did not distinguish mode, key, and layout.");
        if (SteamLevelSelection.Resolve("", new[] { guestCopy }, out var waiting) != null ||
            waiting != "WAITING FOR THE HOST TO SELECT A LEVEL")
            throw new InvalidOperationException("An invite must wait until the host advertises a level.");
        Console.WriteLine("Steam guest level selection and missing or different level diagnostics passed.");
        foreach (var level in LevelFiles.List().Where(level => level.Arena != null))
            Console.WriteLine($"Steam level fingerprint: {SteamLevelSelection.Encode(level)}");
    }

    private static void CheckMatchToken(Guid token)
    {
        var wire = new PacketLoop();
        using var framed = new MatchDatagrams(wire, token);
        framed.Send(new byte[] { 13, 27 }, 2);
        byte[] valid = wire.Packet;
        int deliveries = 0;
        void OnPacket(IntPtr data, int size)
        {
            if (size != 2 || System.Runtime.InteropServices.Marshal.ReadByte(data, 1) != 27)
                throw new InvalidOperationException("Match datagram was decoded incorrectly.");
            deliveries++;
        }
        framed.Receive(OnPacket);
        wire.Packet = (byte[])valid.Clone();
        wire.Packet[0] ^= 1;
        framed.Receive(OnPacket);
        wire.Packet = valid[..16];
        framed.Receive(OnPacket);
        if (deliveries != 1)
            throw new InvalidOperationException("Stale or empty match datagram was accepted.");
    }

    private sealed class PacketLoop : IRollbackTransport
    {
        public byte[] Packet;
        public string Failure => null;
        public void Send(byte[] packet, int length) => Packet = packet[..length];
        public unsafe void Receive(Action<IntPtr, int> receiver)
        {
            fixed (byte* data = Packet)
                receiver((IntPtr)data, Packet.Length);
        }
        public void Dispose() { }
    }

    private static void Peer(int slot, ushort port, string remote, int ticks, string output, bool managed, int delayMs, byte inputDelay, byte prediction, bool negotiate, ArenaDefinition arena, int players, bool waveFixture, bool bossFixture)
    {
        if (waveFixture)
            arena = LevelFiles.Decode(LevelFiles.Encode(WaveFixture()));
        ReadyCheck check = null;
        GekkoSession OpenMesh()
        {
            if (players is < 2 or > CoopWorld.PlayerCapacity || slot < 0 || slot >= players)
                throw new ArgumentException("Invalid local mesh roster.");
            var roster = Enumerable.Range(1, players).Select(i => (ulong)i).ToArray();
            var peers = new Dictionary<ulong, IRollbackTransport>();
            try
            {
                for (int peer = 0; peer < players; peer++)
                    if (peer != slot)
                        peers.Add(roster[peer], new LocalUdpDatagrams(checked((ushort)(port + slot * 4 + peer)),
                            $"127.0.0.1:{port + peer * 4 + slot}", delayMs));
                return GekkoSession.ConnectRoster(slot, roster, peers, true, inputDelay, prediction, arena);
            }
            catch
            {
                foreach (var wire in peers.Values)
                    wire.Dispose();
                throw;
            }
        }

        GekkoSession OpenAfterReady()
        {
            ulong peer = (ulong)(2 - slot);
            IRollbackTransport wire = new LocalUdpDatagrams(port, remote, delayMs);
            if (managed)
                wire = new MatchDatagrams(wire, new Guid("14ff1b9b-628a-4731-9c3b-29d2f9570e2b"));
            check = new ReadyCheck(wire, arena);
            try
            {
                var readyClock = Stopwatch.StartNew();
                int polls = 0;
                while (!check.Ready)
                {
                    if (readyClock.Elapsed.TotalSeconds * 60 < polls)
                    {
                        Thread.Sleep(1);
                        continue;
                    }
                    check.Receive(null);
                    if (check.Failure is { } failure)
                        throw new InvalidOperationException(failure);
                    polls++;
                }
            }
            catch
            {
                check.Dispose();
                throw;
            }
            return GekkoSession.ConnectTransport(slot, peer, managed ? check : new MatchDatagrams(check, check.MatchToken),
                true, check.Profile.Delay, check.Profile.Window, arena);
        }

        using var session = players > 2 ? OpenMesh() : negotiate ? OpenAfterReady() : managed
            ? GekkoSession.ConnectTransport(slot, (ulong)(2 - slot),
                new MatchDatagrams(new LocalUdpDatagrams(port, remote, delayMs),
                    new Guid("14ff1b9b-628a-4731-9c3b-29d2f9570e2b")), true, inputDelay, prediction, arena)
            : delayMs > 0
                ? GekkoSession.ConnectTransport(slot, (ulong)(2 - slot),
                    new LocalUdpDatagrams(port, remote, delayMs), true, inputDelay, prediction, arena)
                : GekkoSession.Connect(slot, port, remote, true, inputDelay, prediction, arena);
        var clock = Stopwatch.StartNew();
        int updates = 0;
        double stalledSince = -1, longestStall = 0;
        int confirmedTick = 0;
        bool retryFixture = waveFixture && ticks >= 1200;
        while (session.World.Tick < ticks)
        {
            if (clock.Elapsed.TotalSeconds > ticks / 60.0 + 18)
                throw new TimeoutException($"Slot {slot} stalled at tick {session.World.Tick}.");

            if (clock.Elapsed.TotalSeconds * 60 < updates)
            {
                Thread.Sleep(1);
                continue;
            }
            int before = session.World.Tick;
            // Let the first Flying Eye fire before the script tries to clear the waves.
            int elapsed = session.World.RunTicks;
            CoopInput input = arena?.BossSettings?.Colossus != null ? ColossusInput(before, slot) :
                arena?.BossSettings?.Collector != null ? CollectorInput(session.World, slot) :
                bossFixture ? BellInput(session.World, slot) :
                waveFixture ? session.World.WaveIntroRemaining > 0 || elapsed < 215 ? 0 : slot == 0
                ? CoopInput.Right | (elapsed % 18 < 6 ? CoopInput.Shoot : 0)
                : (elapsed + slot) % 29 == 0 ? CoopInput.Jump : 0
                : Script(slot, before);
            if (retryFixture && slot == 0 && session.World is { WavesCleared: true, RunStartTick: 0 } &&
                confirmedTick >= session.World.RunEndTick + 60)
                input = CoopWorld.RetryRun;
            session.Update(input);
            if (session.Connected)
            {
                int nextConfirmed = session.ConfirmedTick;
                if (nextConfirmed < confirmedTick || nextConfirmed > session.World.Tick ||
                    session.World.Tick - nextConfirmed > session.Prediction + 1)
                    throw new InvalidOperationException($"Invalid confirmation frontier {nextConfirmed} at tick {session.World.Tick}.");
                confirmedTick = nextConfirmed;
            }
            double now = clock.Elapsed.TotalMilliseconds;
            if (session.Connected && session.World.Tick == before)
            {
                if (stalledSince < 0)
                    stalledSince = now;
            }
            else if (stalledSince >= 0)
            {
                longestStall = Math.Max(longestStall, now - stalledSince);
                stalledSince = -1;
            }
            if (session.Failure != null)
                throw new InvalidOperationException(session.Failure);
            updates++;
        }

        if (retryFixture && (session.World.RunStartTick == 0 || !session.World.WavesCleared ||
            session.World.RunEndTick > confirmedTick))
            throw new InvalidOperationException("Expected two confirmed wave clears across a host retry.");
        File.WriteAllBytes(output, session.FinishRecording());
        var s = session.Stats;
        var summary = new PeerSummary(slot, session.InputDelay, session.Prediction, check?.ProfileIndex,
            check?.Rtt, check?.Lost / 2.0, session.World.Tick, s.LastPing, s.AveragePing, s.Jitter,
            session.World.Stats.Wave, session.World.WavesCleared, s.Rollbacks, s.MaxRollback,
            s.Stalls, Math.Round(longestStall, 1));
        Console.WriteLine(JsonSerializer.Serialize(summary, DiagnosticsJson.Default.PeerSummary));
    }

    private static CoopInput CollectorInput(CoopWorld world, int slot)
    {
        if (world.WaveIntroRemaining > 0) return 0;
        var a = world.Actors[slot];
        int dx = (world.Actors[CoopWorld.BellEye].X - a.X) / CoopWorld.Scale;
        foreach (ref readonly var arrow in world.Arrows)
            if (arrow.Mode == 1 && arrow.Owner >= CoopWorld.PlayerCapacity &&
                Math.Abs(arrow.X - a.X) + Math.Abs(arrow.Y - a.Y) < 38 * CoopWorld.Scale)
                return CoopInput.Up | CoopInput.Dodge;
        if (a.Aiming != 0) return CoopInput.Up;
        if (Math.Abs(dx) <= 14 && (world.Tick + 7 * slot) % 15 == 0)
            return CoopInput.Up | CoopInput.Shoot;
        return Math.Abs(dx) < 4 ? 0 : dx > 0 ? CoopInput.Right : CoopInput.Left;
    }

    private static CoopInput ColossusInput(int tick, int slot)
    {
        if (tick is >= 127 and < 135)
            return CoopInput.Up | (slot == 0 ? CoopInput.Right : CoopInput.Left) | (tick < 133 ? CoopInput.Shoot : 0);
        return tick > 300 && (tick + slot * 19) % 90 < 7 ? CoopInput.Jump : 0;
    }

    private static CoopInput BellInput(CoopWorld world, int slot)
    {
        var boss = world.Boss(CoopWorld.BellEye);
        if (slot > 0) return world.Tick % 92 < 6 ? CoopInput.Jump : 0;
        // Shoot through the first opening, take one full swing and strike,
        // then hit the moving eye when it pauses over the platform again.
        int age = world.ActionTick - boss.PhaseStart;
        if (boss.Stage == EncounterStage.Active && (boss.Phase == 1 && age is >= 45 and < 51 ||
            boss.Phase == 2 && age > CoopWorld.SwingCycle(world.Tuning.Boss.Toll) &&
            boss.Motion.Step == BossStep.Warning && boss.Motion.Age(world.ActionTick) < 6))
            return CoopInput.Shoot | CoopInput.Up;
        return 0;
    }

    private static CoopInput Script(int slot, int tick)
    {
        if (tick < 140)
        {
            if (slot == 0 && tick == 55)
                return CoopInput.SpawnArcher;
            if (slot == 1 && tick == 0)
                return CoopInput.Right | CoopInput.Down | CoopInput.Dodge;
            if (slot == 1 && tick == 25)
                return CoopInput.SpawnFlyingEye;
            if (slot == 1 && tick == 125)
                return CoopInput.SpawnBellEye;
            // The first archer starts over the falling platform. Embed a shot before it releases.
            if (slot == 0 && tick < 3)
                return CoopInput.Down | CoopInput.Shoot;
            if (slot == 0 && tick is >= 4 and < 9)
                return CoopInput.Right | (tick == 4 ? CoopInput.Dodge : 0);
            if (slot == 1 && tick is >= 5 and < 16)
                return CoopInput.Right | CoopInput.Shoot;
            if (slot == 0 && tick is >= 9 and < 14)
                return CoopInput.Right | CoopInput.Up | CoopInput.Shoot;
            if (slot == 1 && tick is >= 67 and < 87)
                return CoopInput.Left | CoopInput.Jump;
            return 0;
        }

        int phase = (tick + slot * 27) % 125;
        CoopInput direction = ((tick + slot * 117) / 110) % 2 == 0 ? CoopInput.Right : CoopInput.Left;
        if (phase is >= 21 and < 32 or >= 85 and < 100)
            return direction | CoopInput.Shoot | (phase < 32 ? CoopInput.Up : 0);
        if (phase is >= 2 and < 18 or >= 65 and < 78)
            return direction | CoopInput.Jump;
        if (phase is 46 or 107)
            return direction | CoopInput.Dodge;
        if (phase is 47 or 108)
            return direction | CoopInput.Dodge | (phase == 47 ? CoopInput.DodgeRightTrigger | CoopInput.Jump : CoopInput.DodgeRightShift);
        return phase < 112 ? direction : 0;
    }
}
