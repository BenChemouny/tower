using System;
using Steamworks;
using Tower.Session.Netcode;
using Tower.Simulation;

namespace Tower.Session.Steam;

internal sealed class SteamDatagrams : IRollbackTransport
{
    private const int ChannelBase = 17391;
    private readonly int sendChannel, receiveChannel;
    private readonly ulong peerId;
    private SteamNetworkingIdentity identity;
    private readonly IntPtr[] batch = new IntPtr[64];
    private EResult sendResult = EResult.k_EResultOK;

    public SteamDatagrams(ulong peerId, int localSlot, int peerSlot)
    {
        this.peerId = peerId;
        sendChannel = ChannelBase + peerSlot * CoopWorld.PlayerCapacity + localSlot;
        receiveChannel = ChannelBase + localSlot * CoopWorld.PlayerCapacity + peerSlot;
        identity.SetSteamID64(peerId);
    }

    // A transient send failure is equivalent to lost UDP. Steam's failure
    // callback or the GekkoNet timeout handles a failed connection.
    public string Failure => sendResult == EResult.k_EResultInvalidParam ? "INVALID STEAM PACKET" : null;

    public unsafe void Send(byte[] packet, int length)
    {
        fixed (byte* data = packet)
            sendResult = SteamNetworkingMessages.SendMessageToUser(ref identity, (IntPtr)data,
                (uint)length, Constants.k_nSteamNetworkingSend_UnreliableNoNagle, sendChannel);
    }

    public void Receive(Action<IntPtr, int> packet)
    {
        int count = SteamNetworkingMessages.ReceiveMessagesOnChannel(receiveChannel, batch, batch.Length);
        try
        {
            for (int i = 0; i < count; i++)
            {
                var message = SteamNetworkingMessage_t.FromIntPtr(batch[i]);
                if (message.m_identityPeer.GetSteamID64() == peerId)
                    packet(message.m_pData, message.m_cbSize);
            }
        }
        finally
        {
            for (int i = 0; i < count; i++)
                SteamNetworkingMessage_t.Release(batch[i]);
        }
    }

    public string Route()
    {
        var state = SteamNetworkingMessages.GetSessionConnectionInfo(ref identity, out var info, out var stats);
        if (state != ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected)
            return $"STEAM {state.ToString().Replace("k_ESteamNetworkingConnectionState_", "")}";
        return info.m_idPOPRelay != default
            ? $"STEAM RELAY {stats.m_nPing} ms"
            : $"STEAM CONNECTED {stats.m_nPing} ms";
    }

    public void Dispose() => SteamNetworkingMessages.CloseSessionWithUser(ref identity);
}
