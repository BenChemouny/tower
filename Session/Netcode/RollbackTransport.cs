using System;

namespace Tower.Session.Netcode;

// A datagram transport stays outside the deterministic simulation and its snapshots.
internal interface IRollbackTransport : IDisposable
{
    void Receive(Action<IntPtr, int> packet);
    void Send(byte[] packet, int length);
    string Failure { get; }
}
