using System;
using System.Runtime.InteropServices;

namespace Tower.Session.Netcode;

internal enum GekkoEventKind
{
    Advance = 0,
    Save = 1,
    Load = 2
}

[StructLayout(LayoutKind.Sequential)]
internal struct GekkoGameEvent
{
    public GekkoEventKind Type;
    public int Frame;
    public uint Size;
    public int Rollback;
    public IntPtr Data, Length, Checksum;
}

[StructLayout(LayoutKind.Sequential)]
internal struct GekkoNetworkStatus
{
    public int Flags, DesyncFrame;
    public uint LastPing, Rollbacks, MaxRollback, Stalls;
    public float AveragePing, Jitter, FramesAhead;
    public int ConfirmedFrame;
}

internal static class GekkoNative
{
    private const string Library = "tower_gekko";

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr tower_open_roster(int slot, [In] ulong[] roster, int players, uint snapshotCapacity,
        byte delay, byte prediction, int recording);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int tower_push_peer_packet(IntPtr session, ulong peer, IntPtr data, int length);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int tower_pop_peer_packet(IntPtr session, out ulong peer, byte[] data, int capacity);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr tower_open_transport(int slot, ulong peer, uint snapshotCapacity,
        byte delay, byte prediction, int recording);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int tower_push_packet(IntPtr session, IntPtr data, int length);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int tower_pop_packet(IntPtr session, byte[] data, int capacity);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr tower_open(int slot, ushort port, [MarshalAs(UnmanagedType.LPUTF8Str)] string endpoint,
        uint snapshotCapacity, byte delay, byte prediction, int recording);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr tower_replay(byte[] data, uint length);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void tower_close(IntPtr session);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int tower_poll(IntPtr session);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int tower_tick_party(IntPtr session, ulong inputs);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int tower_tick(IntPtr session, ushort input);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void tower_event(IntPtr session, int index, out GekkoGameEvent result);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void tower_status_v2(IntPtr session, out GekkoNetworkStatus result);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr tower_recording(IntPtr session, out uint length);
}
