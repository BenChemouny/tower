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

    private int udpSlot;
    private int selectedField;
    private string port = "7000";
    private string remote = "127.0.0.1:7001";

    public string Port => port;
    public string Remote => remote;
    public int Field => selectedField;

    public void SelectUdpField(int index) => selectedField = index;

    public void Text(char character)
    {
        if (Session.InReplay || MainMenu || steamMode || Session.Connecting || !char.IsAsciiDigit(character) && (selectedField != 2 || character is not ('.' or ':')))
            return;
        if (selectedField == 1 && port.Length < 5)
            port += character;
        else if (selectedField == 2 && remote.Length < 21)
            remote += character;
    }

    public void ToggleUdpSlot()
    {
        bool defaultPeer = remote == $"127.0.0.1:{7001 - udpSlot}";
        bool defaultPort = port == $"{7000 + udpSlot}";
        udpSlot = 1 - udpSlot;
        if (defaultPeer)
            remote = $"127.0.0.1:{7001 - udpSlot}";
        if (defaultPort)
            port = $"{7000 + udpSlot}";
    }

    public void ConnectUdp() =>
        Session.ConnectUdp(udpSlot, port, remote, SimulatedLatency, ManualUdp, UdpInputDelay, UdpPrediction);

    private void UpdateUdp(HostInput keys)
    {
        if (keys.Pressed(Keys.L))
            CycleLatency();
        if (keys.Pressed(Keys.Up))
            selectedField = (selectedField + 2) % 3;
        if (keys.Pressed(Keys.Down) || keys.Pressed(Keys.Tab))
            selectedField = (selectedField + 1) % 3;
        if (selectedField == 0 && (keys.Pressed(Keys.Left) || keys.Pressed(Keys.Right)))
            ToggleUdpSlot();
        if (keys.Pressed(Keys.Back))
        {
            if (selectedField == 1 && port.Length > 0) port = port[..^1];
            if (selectedField == 2 && remote.Length > 0) remote = remote[..^1];
        }
        if (keys.Pressed(Keys.Delete))
        {
            if (selectedField == 1) port = "";
            if (selectedField == 2) remote = "";
        }
        if (keys.Pressed(Keys.Enter))
            ConnectUdp();
    }
}
