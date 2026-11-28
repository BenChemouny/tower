using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Tower.Session.Netcode;

// IPv4 wire for Direct UDP and loopback latency simulation.
internal sealed class LocalUdpDatagrams : IRollbackTransport
{
    private readonly Socket socket;
    private readonly byte[] inbound = new byte[GekkoSession.MaxPacket + 16];

    private readonly Queue<(long Due, byte[] Packet)> pending = new();
    private readonly long delayTicks;
    private const int MaxQueuedPackets = 512;

    public LocalUdpDatagrams(ushort port, string endpoint, int delayMs = 0)
    {
        if (!IPEndPoint.TryParse(endpoint, out var remote) || port == 0 || remote.Port == 0 ||
            remote.AddressFamily != AddressFamily.InterNetwork ||
            delayMs is < 0 or > 500 || (delayMs != 0 && !IPAddress.IsLoopback(remote.Address)))
            throw new ArgumentException("Use valid IPv4 ports. Simulated latency requires loopback and 0–500 ms.");
        delayTicks = Stopwatch.Frequency * delayMs / 1000;
        socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            socket.Bind(new IPEndPoint(IPAddress.IsLoopback(remote.Address) ? IPAddress.Loopback : IPAddress.Any, port));
            socket.Connect(remote);
            socket.Blocking = false;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public string Failure => null;

    public void Send(byte[] packet, int length)
    {
        if (delayTicks != 0)
        {
            // GekkoNet reuses its send buffer. Keep our own copy until the packet is due.
            if (pending.Count < MaxQueuedPackets)
                pending.Enqueue((Stopwatch.GetTimestamp() + delayTicks, packet[..length]));
            return;
        }
        SendNow(packet, length);
    }

    private void SendNow(byte[] packet, int length)
    {
        try
        {
            socket.Send(packet.AsSpan(0, length));
        }
        catch (SocketException e) when (e.SocketErrorCode is SocketError.WouldBlock or SocketError.ConnectionRefused or SocketError.ConnectionReset)
        {
            // Match datagram semantics: a blocked send is a dropped packet.
        }
    }

    public unsafe void Receive(Action<IntPtr, int> packet)
    {
        long now = Stopwatch.GetTimestamp();
        while (pending.TryPeek(out var scheduled) && scheduled.Due <= now)
        {
            pending.Dequeue();
            SendNow(scheduled.Packet, scheduled.Packet.Length);
        }
        for (int i = 0; i < 64; i++)
        {
            int length;
            try
            {
                length = socket.Receive(inbound);
            }
            catch (SocketException e) when (e.SocketErrorCode is SocketError.WouldBlock or SocketError.ConnectionRefused or SocketError.ConnectionReset)
            {
                return;
            }
            fixed (byte* data = inbound)
                packet((IntPtr)data, length);
        }
    }

    public void Dispose()
    {
        pending.Clear();
        socket.Dispose();
    }
}
