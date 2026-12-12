using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Tower.Session.Configuration;
using Tower.Session.Playback;
using Tower.Simulation;
using static Tower.Session.Netcode.GekkoNative;

namespace Tower.Session.Netcode;

internal sealed class GekkoSession : IDisposable
{
    private readonly byte[] snapshot;
    internal const int MaxPacket = 16384;
    private readonly byte[] outgoing;
    private readonly IRollbackTransport transport;
    private readonly IReadOnlyDictionary<ulong, IRollbackTransport> mesh;
    private IntPtr handle;
    public CoopWorld World { get; }
    public GekkoNetworkStatus Stats { get; private set; }
    public bool Connected { get; private set; }
    public bool Finished { get; private set; }
    public string Failure { get; private set; }
    public int LastResimulated { get; private set; }

    public byte InputDelay { get; }
    public byte Prediction { get; }
    // Gekko frame zero produces world tick one. Read after processing the event batch.
    public int ConfirmedTick => Stats.ConfirmedFrame + 1;
    public (CoopWorld.Actor Before, CoopWorld.Actor After)? RemoteCorrection { get; private set; }
    private const byte MinimumInputDelay = 2;
    public const byte DefaultLocalDelay = 4, DefaultPrediction = 14;

    public static GekkoSession Connect(int slot, ushort port, string remote, bool recording = false, byte delay = DefaultLocalDelay, byte prediction = DefaultPrediction, ArenaDefinition arena = null)
    {
        if (slot is < 0 or > 1 || port == 0 ||
            !IPEndPoint.TryParse(remote, out var endpoint) || endpoint.AddressFamily != AddressFamily.InterNetwork ||
            endpoint.Port == 0)
            throw new ArgumentException("Use a valid local port and remote IPv4:port.");
        ValidateSettings(delay, prediction);
        IntPtr handle = tower_open(slot, port, endpoint.ToString(), (uint)CoopWorld.StateSize,
            delay, prediction, recording ? 1 : 0);
        return new GekkoSession(handle, slot: slot, delay: delay, prediction: prediction, arena: arena);
    }

    public static GekkoSession ConnectTransport(int slot, ulong peer, IRollbackTransport transport,
        bool recording = false, byte delay = MinimumInputDelay, byte prediction = DefaultPrediction, ArenaDefinition arena = null)
    {
        try
        {
            if (slot is < 0 or > 1 || peer == 0)
                throw new ArgumentException("Invalid peer or player slot.");
            ValidateSettings(delay, prediction);
            return new GekkoSession(tower_open_transport(slot, peer, (uint)CoopWorld.StateSize,
                delay, prediction, recording ? 1 : 0), transport, slot, delay, prediction, arena);
        }
        catch
        {
            transport.Dispose();
            throw;
        }
    }

    public static GekkoSession ConnectRoster(int slot, ulong[] roster,
        IReadOnlyDictionary<ulong, IRollbackTransport> peers, bool recording, byte delay, byte prediction,
        ArenaDefinition arena, int weaponMask = 0)
    {
        ValidateSettings(delay, prediction);
        if (roster.Length is < 2 or > CoopWorld.PlayerCapacity || slot < 0 || slot >= roster.Length ||
            roster.Contains(0UL) || peers.Count != roster.Distinct().Count() - 1 ||
            roster.Where(id => id != roster[slot]).Any(id => !peers.ContainsKey(id)))
            throw new ArgumentException("Invalid rollback roster.");
        return new GekkoSession(tower_open_roster(slot, roster, roster.Length, (uint)CoopWorld.StateSize,
            delay, prediction, recording ? 1 : 0), slot: slot, delay: delay, prediction: prediction,
            arena: arena, playerCount: roster.Length, mesh: peers, weaponMask: weaponMask);
    }

    public static bool SupportsSettings(byte delay, byte prediction) =>
        delay <= 6 && prediction is >= 6 and <= 18 && prediction % 2 == 0;

    private static void ValidateSettings(byte delay, byte prediction)
    {
        if (!SupportsSettings(delay, prediction))
            throw new ArgumentException("Input delay must be 0–6 ticks and rollback window must be an even value from 6–18 ticks.");
    }

    public static GekkoSession Replay(byte[] recording)
    {
        var (arena, playerCount, data, tuning, weaponMask) = GekkoReplay.Decode(recording);
        return new GekkoSession(tower_replay(data, checked((uint)data.Length)), arena: arena, playerCount: playerCount, tuning: tuning, weaponMask: weaponMask);
    }

    private readonly int remoteSlot, localSlot;

    private GekkoSession(IntPtr handle, IRollbackTransport transport = null, int slot = 0,
        byte delay = DefaultLocalDelay, byte prediction = DefaultPrediction, ArenaDefinition arena = null,
        int playerCount = 2, IReadOnlyDictionary<ulong, IRollbackTransport> mesh = null, GameplayTuning tuning = null, int weaponMask = 0)
    {
        if (handle == IntPtr.Zero)
            throw new InvalidOperationException("GekkoNet could not start the session.");
        try
        {
            World = new CoopWorld(tuning ?? GameplayConfiguration.Current, arena: arena, playerCount: playerCount, peltastMask: weaponMask & 15, chakramMask: weaponMask >> 4);
        }
        catch
        {
            tower_close(handle);
            throw;
        }
        snapshot = new byte[World.SnapshotSize];
        this.handle = handle;
        this.transport = transport;
        this.mesh = mesh;
        localSlot = slot;
        remoteSlot = slot == 0 ? 1 : 0;
        InputDelay = delay;
        Prediction = prediction;
        if (transport != null || mesh != null)
            outgoing = new byte[MaxPacket];
    }

    public void Update(CoopInput input, Action<int, byte[]> onSave = null, Action<FeedbackFrame> onStep = null, ulong additionalInputs = 0, bool pollOnly = false)
    {
        ObjectDisposedException.ThrowIf(handle == IntPtr.Zero, this);
        if (Failure != null || Finished)
            return;
        RemoteCorrection = null;
        int previousTick = World.Tick;
        var previousRemote = World.Actors[remoteSlot];
        transport?.Receive((data, size) => tower_push_packet(handle, data, size));
        if (mesh != null)
            foreach (var (peer, wire) in mesh)
                wire.Receive((data, size) => tower_push_peer_packet(handle, peer, data, size));
        int count = pollOnly ? tower_poll(handle) : additionalInputs == 0 ? tower_tick(handle, (ushort)input) :
            tower_tick_party(handle, additionalInputs | ((ulong)(ushort)input << (16 * localSlot)));
        if (count < 0)
            throw new InvalidOperationException("GekkoNet could not process packets.");
        if (transport != null)
        {
            int length;
            while ((length = tower_pop_packet(handle, outgoing, outgoing.Length)) > 0)
                transport.Send(outgoing, length);
            if (length < 0)
                throw new InvalidOperationException("GekkoNet packet exceeds the transport buffer.");
        }
        if (mesh != null)
        {
            int length;
            while ((length = tower_pop_peer_packet(handle, out ulong peer, outgoing, outgoing.Length)) > 0)
                mesh[peer].Send(outgoing, length);
            if (length < 0)
                throw new InvalidOperationException("GekkoNet packet exceeds the transport buffer.");
        }
        Span<CoopInput> inputs = stackalloc CoopInput[World.PlayerCount];
        LastResimulated = 0;
        for (int i = 0; i < count; i++)
        {
            tower_event(handle, i, out var e);
            switch (e.Type)
            {
                case GekkoEventKind.Advance:
                    if (e.Size != World.PlayerCount * 2 || World.Tick != e.Frame)
                        throw new InvalidOperationException($"Invalid advance {e.Frame} at world tick {World.Tick}.");
                    for (int slot = 0; slot < inputs.Length; slot++)
                        inputs[slot] = ReadInput(e.Data, slot * 2);
                    World.Step(inputs);
                    if (onStep != null)
                        onStep(FeedbackFrame.Capture(World));
                    LastResimulated += e.Rollback;
                    // Compare the same tick before and after resimulation, excluding ordinary movement.
                    if (World.PlayerCount == 2 && e.Rollback != 0 && World.Tick == previousTick)
                        RemoteCorrection = (previousRemote, World.Actors[remoteSlot]);
                    break;
                case GekkoEventKind.Save:
                    if (World.Tick != e.Frame + 1)
                        throw new InvalidOperationException($"Cannot save frame {e.Frame} at tick {World.Tick}.");
                    World.Save(snapshot);
                    uint hash = 2166136261;
                    foreach (byte value in snapshot)
                        hash = unchecked((hash ^ value) * 16777619);
                    Marshal.Copy(snapshot, 0, e.Data, snapshot.Length);
                    Marshal.WriteInt32(e.Length, snapshot.Length);
                    Marshal.WriteInt32(e.Checksum, unchecked((int)hash));
                    onSave?.Invoke(e.Frame, snapshot);
                    break;
                case GekkoEventKind.Load:
                    // Before the first advance the initial state is reconstructible.
                    if (e.Frame == -1 && e.Size != snapshot.Length)
                        World.Load(new CoopWorld(World.Tuning, arena: World.Arena, playerCount: World.PlayerCount, peltastMask: World.WeaponMask & 15, chakramMask: World.WeaponMask >> 4).InitialSnapshot());
                    else
                    {
                        if (e.Size != snapshot.Length)
                            throw new InvalidOperationException("GekkoNet returned an invalid snapshot length.");
                        Marshal.Copy(e.Data, snapshot, 0, snapshot.Length);
                        World.Load(snapshot);
                    }
                    if (World.Tick != e.Frame + 1)
                        throw new InvalidOperationException($"Loaded the wrong tick for frame {e.Frame}.");
                    break;
            }
        }

        tower_status_v2(handle, out var status);
        Stats = status;
        Connected |= (status.Flags & 1) != 0;
        Finished |= (status.Flags & 8) != 0;
        if ((status.Flags & 4) != 0)
            Failure = $"DESYNC AT FRAME {status.DesyncFrame}";
        else if ((status.Flags & 2) != 0)
            Failure = "PEER DISCONNECTED";
        else if ((transport?.Failure ?? mesh?.Values.Select(wire => wire.Failure).FirstOrDefault(f => f != null)) is { } failure)
            Failure = failure;
    }

    private static CoopInput ReadInput(IntPtr data, int offset) =>
        (CoopInput)(Marshal.ReadByte(data, offset) | Marshal.ReadByte(data, offset + 1) << 8);

    public byte[] FinishRecording()
    {
        IntPtr data = tower_recording(handle, out uint size);
        if (data == IntPtr.Zero || size == 0)
            throw new InvalidOperationException("No confirmed recording.");
        byte[] recording = new byte[size];
        Marshal.Copy(data, recording, 0, recording.Length);
        return GekkoReplay.Encode(World.Arena, World.PlayerCount, recording, World.WeaponMask);
    }

    public void Dispose()
    {
        if (handle == IntPtr.Zero)
            return;
        tower_close(handle);
        handle = IntPtr.Zero;
        transport?.Dispose();
        if (mesh != null)
            foreach (var wire in mesh.Values)
                wire.Dispose();
    }
}
