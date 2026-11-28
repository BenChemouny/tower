using Microsoft.Xna.Framework;
using Tower.App;
using Tower.Session.Netcode;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private void RefreshSteamLobby(CoopLobby flow, SteamLobbyStatus steam)
    {
        bool canJoin = steam.Online && !steam.Busy && !steam.InLobby && !flow.Session.Connecting;
        host.IsEnabled = join.IsEnabled = joinCode.IsEnabled = canJoin;
        invite.IsEnabled = inviteFriend.IsEnabled = friendPrev.IsEnabled = friendNext.IsEnabled =
            steam.IsHost && !flow.Session.Connecting;
        bool followsHost = steam.InLobby && !steam.IsHost;
        steamLevel.Text = flow.Session.SelectedLevel is { } level
            ? $"{level.Mode.ToUpperInvariant()} / {level.Name}"
            : followsHost ? "RECHECK HOST LEVEL" : "SELECT LEVEL";
        steamLevel.IsEnabled = !steam.Busy && !steam.LocalReady && !flow.Session.Connecting &&
            (!followsHost || flow.Session.SelectedLevel == null);
        ready.IsEnabled = steam.InLobby && !flow.Session.Connecting && (flow.Session.SelectedLevel != null || steam.LocalReady);
        ready.Text = steam.LocalReady ? "UNREADY" : "READY";
        ButtonTint(ready, steam.LocalReady ? PixelUiTheme.Ready : PixelUiTheme.Primary);
        steamMembers.Text = steam.InLobby
            ? $"You: {Safe(steam.LocalName, 18)} [{(steam.LocalReady ? "ready" : "waiting")}]    Peers: {Safe(steam.PeerName, 42)}"
            : "No active lobby";
        steamCode.Text = steam.InLobby
            ? $"Lobby ID: {steam.LobbyId}   /   {steam.MemberCount}/4 players   /   Peers {(steam.PeerReady ? "ready" : "waiting")}"
            : "Join with a lobby ID or accept an invite in Steam.";
        steamFriend.Text = steam.IsHost ? $"Friend: {Safe(steam.SelectedFriendName, 20)}" : "";
        steamInitDetail.Text = Safe(steam.InitializationDetail, 75);
        steamStatus.Color = flow.Error == null && flow.Session.Connecting ? Mint : Amber;
        steamStatus.Text = flow.Error ?? flow.ReadyStatus?.Replace("   |   ", "\n") ?? (flow.Session.Connecting ? "Connecting to Steam peers..." : steam.Status);
    }

    private void RefreshUdpLobby(CoopLobby flow)
    {
        udpLevel.Text = flow.Session.SelectedLevel == null ? "SELECT LEVEL" : $"LEVEL {flow.Session.SelectedLevel.Name}";
        udpLevel.IsEnabled = !flow.Session.Connecting;
        udpSlot.Text = $"ARCHER {flow.Slot + 1}";
        udpPort.Text = $"UDP PORT   {flow.Port}{(flow.Field == 1 ? " |" : "")}";
        udpPeer.Text = $"PEER   {flow.Remote}{(flow.Field == 2 ? " |" : "")}";
        udpLatency.Text = flow.SimulatedLatency == 0
            ? "SIMULATED LATENCY   OFF" : $"SIMULATED LATENCY   +{flow.SimulatedLatency} ms OUTBOUND";
        udpDelay.Text = flow.ManualUdp ? $"INPUT DELAY   {flow.UdpInputDelay} TICKS" : "INPUT DELAY   AUTO";
        udpPrediction.Text = flow.ManualUdp ? $"ROLLBACK WINDOW   {flow.UdpPrediction} TICKS" : "ROLLBACK WINDOW   AUTO";
        udpMode.Text = flow.ManualUdp ? "MODE   MANUAL" : "MODE   AUTO PROFILE";
        udpConnect.Text = flow.ManualUdp ? "CONNECT" : flow.Session.Connecting ? "READY LOCKED" : "READY";
        ButtonTint(udpConnect, flow.Session.Connecting ? PixelUiTheme.Ready : PixelUiTheme.Primary);
        ButtonTint(udpSlot, flow.Field == 0 ? PixelUiTheme.Primary : PixelUiTheme.Button);
        ButtonTint(udpPort, flow.Field == 1 ? PixelUiTheme.Primary : PixelUiTheme.Button);
        ButtonTint(udpPeer, flow.Field == 2 ? PixelUiTheme.Primary : PixelUiTheme.Button);
        udpSmoothing.Text = $"CORRECTION SMOOTHING   {(flow.UdpCorrectionSmoothing ? "ON" : "OFF")}   /   F6";
        udpMode.IsEnabled = udpLatency.IsEnabled = !flow.Session.Connecting;
        udpDelay.IsEnabled = udpPrediction.IsEnabled = flow.ManualUdp && !flow.Session.Connecting;
        udpSlot.IsEnabled = udpPort.IsEnabled = udpPeer.IsEnabled = !flow.Session.Connecting;
        udpConnect.IsEnabled = !flow.Session.Connecting && flow.Session.SelectedLevel != null;
        udpStatus.Color = flow.Error == null && flow.Session.Connecting ? Mint : Amber;
        udpStatus.Text = flow.Error ?? flow.ReadyStatus?.Replace("   |   ", "\n") ?? (flow.Session.Connecting ? "Connecting..." : "");
    }
}
