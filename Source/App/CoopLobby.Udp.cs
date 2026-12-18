using System;
using Microsoft.Xna.Framework.Input;
using Tower.Input;
using Tower.Session.Netcode;

namespace Tower.App;

internal sealed partial class CoopLobby
{
    private static ReadOnlySpan<int> LatencyOptions => [0, 30, 60, 100, 150, 200];
    private int latencyIndex;
    public int SimulatedLatency => LatencyOptions[latencyIndex];
    public void CycleLatency() => latencyIndex = (latencyIndex + 1) % LatencyOptions.Length;

    public bool ManualUdp { get; private set; }
    public void ToggleManualUdp() => ManualUdp = !ManualUdp;

    public byte UdpInputDelay { get; private set; } = GekkoSession.DefaultLocalDelay;
    public byte UdpPrediction { get; private set; } = GekkoSession.DefaultPrediction;
    public void CycleInputDelay() => UdpInputDelay = UdpInputDelay == 6 ? (byte)0 : (byte)(UdpInputDelay + 1);
    public void CyclePrediction() => UdpPrediction = UdpPrediction == 18 ? (byte)6 : (byte)(UdpPrediction + 2);
    public byte InputDelay => Match.InputDelay ?? UdpInputDelay;
    public byte Prediction => Match.Prediction ?? UdpPrediction;

    public void ConnectUdp(int slot, string port, string peer) =>
        Session.ConnectUdp(slot, port, peer, SimulatedLatency, ManualUdp, UdpInputDelay, UdpPrediction);

    private void UpdateUdp(HostInput keys)
    {
        if (keys.Pressed(Keys.L))
            CycleLatency();
    }
}
