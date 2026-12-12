using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Session.Netcode;

// The same unreliable datagram wire carries the ready check and the match.
// Keep answering the final agreement while GekkoNet connects so a lost commit
// cannot strand the other peer in the lobby.
internal sealed class ReadyCheck : IRollbackTransport
{
    private enum Kind : byte { Hello, HelloReply, Probe, Echo, End, Report, Commit, Loadout, LeaveLoadout }

    private const uint Magic = 0x34524354;
    private const int FingerprintOffset = 25, LevelOffset = FingerprintOffset + 32, TuningOffset = LevelOffset + 34;
    private const int PacketSize = TuningOffset + 32, Samples = 200, TimeoutMs = 20000, WaitForPeerMs = 45000;
    private readonly IRollbackTransport wire;
    private readonly MatchLoadout loadout;
    private readonly int remotePeer;
    private long nextParty, lastParty;
    private bool playing;
    private long loadoutGraceEnd;
    public bool LoadoutComplete => loadout == null || loadout.Committed;
    public void CancelLoadout()
    {
        if (loadout != null && peer != 0 && !playing)
            SendControl(Kind.LeaveLoadout, peer);
    }

    public void BeginGameplay()
    {
        playing = true;
        loadoutGraceEnd = clock.ElapsedMilliseconds + 15000;
    }
    private readonly byte[] levelFingerprint;
    private readonly (byte Delay, byte Window)? manual;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly ulong nonce;
    private ulong peer;
    private readonly byte[] outgoing = new byte[PacketSize];
    private readonly long[] sentAt = new long[Samples];
    private readonly bool[] seen = new bool[Samples], echoed = new bool[Samples];
    private readonly List<int> rtts = new(Samples);
    private int sent, received;
    private long probeStarted, nextHello, nextProbe, nextStatus, peerEnded = -1, agreedAt = -1;
    private (int Rtt, int Lost)? localReport, peerReport;
    private int pendingCommit = -1;
    private string configurationFailure;
    public int ProfileIndex { get; private set; } = -1;
    public NetworkProfile Profile => NetworkProfile.Get(ProfileIndex);
    public int Rtt { get; private set; }
    public int Lost { get; private set; }
    public bool Ready => agreedAt >= 0 && clock.ElapsedMilliseconds - agreedAt >= 900;
    public string Failure => configurationFailure ?? loadout?.Failure ?? wire.Failure ??
        (!playing && Ready && loadout != null && clock.ElapsedMilliseconds - lastParty > 45000 ? "LOST PEER IN CHARACTER SELECT" : null) ?? (!Ready && Expired(clock.ElapsedMilliseconds)
        ? "READY CHECK TIMED OUT. CHECK THE CONNECTION." : null);

    private bool Expired(long now) => peer == 0 ? now >= WaitForPeerMs : now - probeStarted >= TimeoutMs;

    public string Status => ProfileIndex >= 0
        ? $"{Profile.Name} profile   {Profile.Delay}f delay / {Profile.Window}f rollback   |   {Rtt} ms RTT, {Lost / 2.0:0.#}% loss"
        : peer == 0 ? "READY. WAITING FOR PEER…" : $"MEASURING CONNECTION… {sent}/{Samples}";

    public ReadyCheck(IRollbackTransport wire, ArenaDefinition arena = null, (byte Delay, byte Window)? manual = null, MatchLoadout loadout = null, int remotePeer = -1)
    {
        this.loadout = loadout;
        this.remotePeer = remotePeer;
        this.wire = wire;
        this.manual = manual;
        levelFingerprint = LevelFiles.Fingerprint(arena ?? ArenaDefinition.Default);
        Span<byte> id = stackalloc byte[sizeof(ulong)];
        do
        {
            RandomNumberGenerator.Fill(id);
            nonce = BinaryPrimitives.ReadUInt64LittleEndian(id);
        } while (nonce == 0);
    }

    public Guid MatchToken
    {
        get
        {
            Span<byte> token = stackalloc byte[16];
            BinaryPrimitives.WriteUInt64LittleEndian(token, Math.Min(nonce, peer));
            BinaryPrimitives.WriteUInt64LittleEndian(token[8..], Math.Max(nonce, peer));
            return new Guid(token);
        }
    }

    public void Receive(Action<IntPtr, int> packet)
    {
        wire.Receive((data, size) => Read(data, size, packet));
        long now = clock.ElapsedMilliseconds;
        if (peer != 0 && loadout != null && (!playing || now < loadoutGraceEnd) && now >= nextParty)
        {
            nextParty = now + 80;
            SendControl(Kind.Loadout, peer);
        }
        if (Expired(now))
            return;
        if (now >= nextHello && peer == 0)
        {
            SendControl(Kind.Hello, 0);
            nextHello = now + 100;
        }
        if (peer == 0)
            return;
        if (sent < Samples && now >= nextProbe)
        {
            sentAt[sent] = now;
            SendControl(Kind.Probe, peer, sent++);
            nextProbe = now + 15;
        }
        if (sent != Samples)
            return;

        // Report after all probes could have arrived, allowing delayed echoes
        // and reordering without counting either as lost too early.
        if (localReport == null && peerEnded >= 0 && now - peerEnded >= 750 && rtts.Count >= 10)
        {
            rtts.Sort();
            localReport = (rtts[rtts.Count / 2], Samples - received);
        }
        TryAgree(now);
        if (now >= nextStatus)
        {
            SendControl(Kind.End, peer);
            if (localReport is { } report)
                SendControl(Kind.Report, peer, report.Rtt, report.Lost);
            if (ProfileIndex >= 0)
                SendControl(Kind.Commit, peer, ProfileIndex);
            nextStatus = now + 85;
        }
    }

    private void TryAgree(long now)
    {
        if (ProfileIndex < 0 && localReport is { } local && peerReport is { } remote)
        {
            Rtt = Math.Max(local.Rtt, remote.Rtt);
            Lost = Math.Max(local.Lost, remote.Lost);
            ProfileIndex = NetworkProfile.Select(Rtt, Lost);
        }
        if (agreedAt < 0 && ProfileIndex >= 0 && pendingCommit == ProfileIndex)
            agreedAt = now;
    }

    private unsafe void Read(IntPtr data, int size, Action<IntPtr, int> packet)
    {
        var bytes = new ReadOnlySpan<byte>((void*)data, size);
        if (size < PacketSize || BinaryPrimitives.ReadUInt32LittleEndian(bytes) != Magic ||
            (size != PacketSize && (bytes[4] != (byte)Kind.Loadout || size > PacketSize + 1024)))
        {
            if (Ready)
                packet?.Invoke(data, size);
            return;
        }

        var kind = (Kind)bytes[4];
        ulong source = BinaryPrimitives.ReadUInt64LittleEndian(bytes[5..]);
        ulong target = BinaryPrimitives.ReadUInt64LittleEndian(bytes[13..]);
        int first = BinaryPrimitives.ReadUInt16LittleEndian(bytes[21..]);
        int second = BinaryPrimitives.ReadUInt16LittleEndian(bytes[23..]);
        if (source == 0 || source == nonce || (peer != 0 && source != peer))
            return;

        if (kind == Kind.Hello && target == 0)
        {
            SendControl(Kind.HelloReply, source, loadout == null ? 0 : 2);
            return;
        }
        if (target != nonce)
            return;
        if (kind == Kind.HelloReply && first != (loadout == null ? 0 : 2))
        {
            configurationFailure = "PEERS USE DIFFERENT CHARACTER SELECTION PROTOCOLS";
            return;
        }
        if (!bytes[FingerprintOffset..LevelOffset].SequenceEqual(NetworkProfile.Fingerprint))
        {
            configurationFailure = "PEERS HAVE DIFFERENT NETWORK.JSON PROFILES";
            return;
        }
        if (!bytes.Slice(LevelOffset, 32).SequenceEqual(levelFingerprint))
        {
            configurationFailure = "PEERS SELECTED DIFFERENT LEVELS OR LEVEL FILES";
            return;
        }
        if (!bytes.Slice(TuningOffset, 32).SequenceEqual(GameplayConfiguration.FingerprintBytes))
        {
            configurationFailure = "PEERS HAVE DIFFERENT SIMULATION SETTINGS";
            return;
        }
        if (bytes[LevelOffset + 32] != (manual?.Delay ?? 255) ||
            bytes[LevelOffset + 33] != (manual?.Window ?? 255))
        {
            configurationFailure = "PEERS HAVE DIFFERENT UDP MODE OR MANUAL SETTINGS";
            return;
        }
        // A probe also proves the peer saw our nonce. This lets a side recover
        // if its HelloReply was lost after the other side began probing.
        if (peer == 0 && kind is Kind.HelloReply or Kind.Probe)
        {
            peer = source;
            probeStarted = clock.ElapsedMilliseconds;
        }
        if (source != peer)
            return;

        long now = clock.ElapsedMilliseconds;
        switch (kind)
        {
            case Kind.LeaveLoadout when loadout != null && !playing:
                configurationFailure = "A PLAYER LEFT CHARACTER SELECT";
                break;
            case Kind.Loadout when loadout != null:
                lastParty = now;
                loadout.Receive(remotePeer, bytes[PacketSize..]);
                break;
            case Kind.Probe when first < Samples:
                if (!seen[first])
                {
                    seen[first] = true;
                    received++;
                }
                SendControl(Kind.Echo, peer, first);
                break;
            case Kind.Echo when first < sent && !echoed[first]:
                echoed[first] = true;
                rtts.Add((int)Math.Clamp(now - sentAt[first], 0, ushort.MaxValue));
                break;
            case Kind.End:
                if (peerEnded < 0)
                    peerEnded = now;
                break;
            case Kind.Report when second <= Samples:
                peerReport ??= (first, second);
                break;
            case Kind.Commit when first < NetworkProfile.Count:
                pendingCommit = first;
                break;
        }
    }

    private void SendControl(Kind kind, ulong target, int first = 0, int second = 0)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(outgoing, Magic);
        outgoing[4] = (byte)kind;
        BinaryPrimitives.WriteUInt64LittleEndian(outgoing.AsSpan(5), nonce);
        BinaryPrimitives.WriteUInt64LittleEndian(outgoing.AsSpan(13), target);
        BinaryPrimitives.WriteUInt16LittleEndian(outgoing.AsSpan(21), (ushort)first);
        BinaryPrimitives.WriteUInt16LittleEndian(outgoing.AsSpan(23), (ushort)second);
        NetworkProfile.Fingerprint.CopyTo(outgoing.AsSpan(FingerprintOffset));
        levelFingerprint.CopyTo(outgoing, LevelOffset);
        outgoing[LevelOffset + 32] = manual?.Delay ?? 255;
        outgoing[LevelOffset + 33] = manual?.Window ?? 255;
        GameplayConfiguration.FingerprintBytes.CopyTo(outgoing.AsSpan(TuningOffset));
        if (kind == Kind.Loadout)
        {
            var party = loadout.Snapshot();
            var message = new byte[outgoing.Length + party.Length];
            outgoing.CopyTo(message, 0);
            party.CopyTo(message, outgoing.Length);
            wire.Send(message, message.Length);
        }
        else wire.Send(outgoing, outgoing.Length);
    }

    public void Send(byte[] packet, int length) => wire.Send(packet, length);
    public void Dispose() => wire.Dispose();
}
