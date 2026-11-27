using System;
using System.Net;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Tower;

internal sealed class GekkoSession : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct GameEvent
    {
        public int Type, Frame;
        public uint Size;
        public int Rollback;
        public IntPtr Data, Length, Checksum;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NetworkStatus
    {
        public int Flags, DesyncFrame;
        public uint LastPing, Rollbacks, MaxRollback, Stalls;
        public float AveragePing, Jitter, FramesAhead;
    }

    private const string Library = "tower_gekko";
    private readonly byte[] snapshot = new byte[CoopWorld.StateSize];
    internal const int MaxPacket = 16384;
    private readonly byte[] outgoing;
    private readonly IRollbackTransport transport;
    private readonly IReadOnlyDictionary<ulong, IRollbackTransport> mesh;
    private IntPtr handle;
    public CoopWorld World { get; }
    public NetworkStatus Stats { get; private set; }
    public bool Connected { get; private set; }
    public bool Finished { get; private set; }
    public string Failure { get; private set; }
    public int LastResimulated { get; private set; }

    public byte InputDelay { get; }
    public byte Prediction { get; }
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
        ArenaDefinition arena)
    {
        ValidateSettings(delay, prediction);
        if (roster.Length is < 2 or > CoopWorld.PlayerCapacity || slot < 0 || slot >= roster.Length ||
            roster.Contains(0UL) || roster.Distinct().Count() != roster.Length || peers.Count != roster.Length - 1 ||
            roster.Where((_, i) => i != slot).Any(id => !peers.ContainsKey(id)))
            throw new ArgumentException("Invalid rollback roster.");
        return new GekkoSession(tower_open_roster(slot, roster, roster.Length, (uint)CoopWorld.StateSize,
            delay, prediction, recording ? 1 : 0), slot: slot, delay: delay, prediction: prediction,
            arena: arena, playerCount: roster.Length, mesh: peers);
    }

    public static bool SupportsSettings(byte delay, byte prediction) =>
        delay <= 6 && prediction is >= 6 and <= 18 && prediction % 2 == 0;

    private static void ValidateSettings(byte delay, byte prediction)
    {
        if (!SupportsSettings(delay, prediction))
            throw new ArgumentException("Input delay must be 0–6 ticks and rollback window must be an even value from 6–18 ticks.");
    }

    private static ReadOnlySpan<byte> RecordingMagic => "TOWERCOOP2"u8;

    public static GekkoSession Replay(byte[] recording)
    {
        ArenaDefinition arena = null;
        int playerCount = 2;
        if (recording.AsSpan().StartsWith("TOWERCOOP1"u8))
            throw new InvalidDataException("This replay requires the previous build.");
        if (recording.AsSpan().StartsWith(RecordingMagic))
        {
            using var reader = new BinaryReader(new MemoryStream(recording));
            reader.BaseStream.Position = RecordingMagic.Length;
            if (reader.ReadString() != GameplayConfiguration.Fingerprint)
                throw new InvalidDataException("This replay requires matching simulation settings in Config.");
            playerCount = reader.ReadByte();
            if (playerCount is < 2 or > CoopWorld.PlayerCapacity)
                throw new InvalidDataException("Invalid replay roster size.");
            arena = LevelFiles.Decode(reader.ReadString());
            recording = reader.ReadBytes(checked((int)(reader.BaseStream.Length - reader.BaseStream.Position)));
        }
        return new GekkoSession(tower_replay(recording, checked((uint)recording.Length)), arena: arena, playerCount: playerCount);
    }

    private readonly int remoteSlot;

    private GekkoSession(IntPtr handle, IRollbackTransport transport = null, int slot = 0,
        byte delay = DefaultLocalDelay, byte prediction = DefaultPrediction, ArenaDefinition arena = null,
        int playerCount = 2, IReadOnlyDictionary<ulong, IRollbackTransport> mesh = null)
    {
        if (handle == IntPtr.Zero)
            throw new InvalidOperationException("GekkoNet could not start the session.");
        try
        {
            World = new CoopWorld(GameplayConfiguration.Current, arena: arena, playerCount: playerCount);
        }
        catch
        {
            tower_close(handle);
            throw;
        }
        this.handle = handle;
        this.transport = transport;
        this.mesh = mesh;
        remoteSlot = slot == 0 ? 1 : 0;
        InputDelay = delay;
        Prediction = prediction;
        if (transport != null || mesh != null)
            outgoing = new byte[MaxPacket];
    }

    public void Update(CoopInput input, Action<int, byte[]> onSave = null, Action<FeedbackFrame> onStep = null)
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
        int count = tower_tick(handle, (ushort)input);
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
                case 0:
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
                case 1:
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
                case 2:
                    // Before the first advance the initial state is reconstructible.
                    if (e.Frame == -1 && e.Size != snapshot.Length)
                        World.Load(new CoopWorld(World.Tuning, arena: World.Arena, playerCount: World.PlayerCount).InitialSnapshot());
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

        tower_status(handle, out var status);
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
        using var result = new MemoryStream();
        using var writer = new BinaryWriter(result);
        writer.Write(RecordingMagic);
        writer.Write(GameplayConfiguration.Fingerprint);
        writer.Write((byte)World.PlayerCount);
        writer.Write(LevelFiles.Encode(World.Arena));
        writer.Write(recording);
        return result.ToArray();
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

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr tower_open_roster(int slot, [In] ulong[] roster, int players, uint snapshotCapacity,
        byte delay, byte prediction, int recording);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int tower_push_peer_packet(IntPtr session, ulong peer, IntPtr data, int length);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int tower_pop_peer_packet(IntPtr session, out ulong peer, byte[] data, int capacity);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr tower_open_transport(int slot, ulong peer, uint snapshotCapacity,
        byte delay, byte prediction, int recording);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int tower_push_packet(IntPtr session, IntPtr data, int length);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int tower_pop_packet(IntPtr session, byte[] data, int capacity);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr tower_open(int slot, ushort port, [MarshalAs(UnmanagedType.LPUTF8Str)] string endpoint,
        uint snapshotCapacity, byte delay, byte prediction, int recording);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr tower_replay(byte[] data, uint length);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern void tower_close(IntPtr session);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern int tower_tick(IntPtr session, ushort input);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern void tower_event(IntPtr session, int index, out GameEvent result);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern void tower_status(IntPtr session, out NetworkStatus result);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr tower_recording(IntPtr session, out uint length);
}
