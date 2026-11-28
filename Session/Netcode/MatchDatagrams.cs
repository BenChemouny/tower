using System;

namespace Tower.Session.Netcode;

// Steam can keep a connection alive between matches. The start token keeps
// late datagrams from a previous match out of a new rollback session.
internal sealed class MatchDatagrams(IRollbackTransport wire, Guid match) : IRollbackTransport
{
    private const int HeaderSize = 16;
    private readonly byte[] outgoing = new byte[HeaderSize + GekkoSession.MaxPacket];

    public string Failure => wire.Failure;

    public void Send(byte[] packet, int length)
    {
        match.TryWriteBytes(outgoing);
        packet.AsSpan(0, length).CopyTo(outgoing.AsSpan(HeaderSize));
        wire.Send(outgoing, HeaderSize + length);
    }

    public unsafe void Receive(Action<IntPtr, int> packet) =>
        wire.Receive((data, size) =>
        {
            if (size > HeaderSize && size <= outgoing.Length &&
                new Guid(new ReadOnlySpan<byte>((void*)data, HeaderSize)) == match)
                packet(data + HeaderSize, size - HeaderSize);
        });

    public void Dispose() => wire.Dispose();
}
