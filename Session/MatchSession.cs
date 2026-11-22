using System;
using System.IO;

namespace Tower;

internal readonly record struct SteamLobbyStatus(bool Online, bool Busy, ulong LobbyId,
    bool IsHost, bool LocalReady, bool PeerReady, string LocalName, string PeerName,
    string SelectedFriendName, string Status, string InitializationDetail, string RelayAvailability)
{
    public bool InLobby => LobbyId != 0;
}

// Owns either the ready-check wire or the running GekkoNet session.
internal sealed class MatchSession(SteamCoopLobby steam, string recordingPath, Action<FeedbackFrame> present)
{
    private readonly CoopFeedback feedback = new();
    private GekkoSession session;
    private ReadyCheck readyCheck;
    private ulong sessionPeer;
    private SteamDatagrams steamWire;
    private string steamRoute;
    private int waitingTicks;
    private (byte Delay, byte Window)? manualSettings;
    public ArenaDefinition Arena { get; set; }


    public int Slot { get; private set; }
    public bool Playing => session is { Connected: true };
    public bool Connecting => readyCheck != null || session != null && !Playing;
    public bool Active => readyCheck != null || session != null;
    public CoopWorld World => session?.World;
    public byte? InputDelay => session?.InputDelay;
    public byte? Prediction => session?.Prediction;
    public GekkoSession.NetworkStatus Stats => session?.Stats ?? default;
    public int Resimulated => session?.LastResimulated ?? 0;
    public (CoopWorld.Actor Before, CoopWorld.Actor After)? RemoteCorrection => session?.RemoteCorrection;
    public string Route => steamWire != null ? steamRoute ?? "STEAM CONNECTING" : null;
    public string Error { get; set; }
    public string ReadyStatus { get; private set; }
    public double FramePacingSeconds => Playing
        ? Math.Clamp((Stats.FramesAhead - 1.5) * .00023, 0, .0018)
        : 0;

    public bool SteamOnline => steam.Online;
    public bool SteamOverlayActive => steam.OverlayActive;
    public bool InSteamLobby => steam.InLobby;
    public SteamLobbyStatus ReadSteamLobby() =>
        new(steam.Online, steam.Busy, steam.LobbyId, steam.IsHost, steam.LocalReady, steam.PeerReady,
            steam.LocalName, steam.PeerName, steam.SelectedFriendName, steam.Status,
            steam.InitializationDetail, steam.RelayAvailability);

    public void QueueSteamInvite(ulong id) => steam.QueueInvite(id);
    public bool IsSteamLobby(ulong id) => steam.LobbyId == id;
    public void JoinSteamLobby(ulong id) => steam.Join(id);
    public void HostSteamLobby() => steam.Host();
    public void InviteThroughSteam() => steam.Invite();
    public void SelectSteamFriend(int direction) => steam.SelectFriend(direction);
    public void InviteSelectedSteamFriend() => steam.InviteSelected();
    public void ToggleSteamReady() => steam.ToggleReady();

    public void Leave()
    {
        if (session != null)
        {
            if (steamWire != null && recordingPath != null && session.World.Tick > 0)
            {
                try
                {
                    byte[] replay = session.FinishRecording();
                    using var file = new FileStream(recordingPath, FileMode.CreateNew, FileAccess.Write);
                    file.Write(replay);
                    Console.WriteLine($"Saved Steam replay to {recordingPath}");
                }
                catch (Exception failure) when (failure is IOException or UnauthorizedAccessException
                                                or InvalidOperationException)
                {
                    Error ??= "COULD NOT SAVE STEAM REPLAY";
                    Console.Error.WriteLine(failure.Message);
                }
            }
            session.Dispose();
        }
        readyCheck?.Dispose();
        readyCheck = null;
        ReadyStatus = null;
        session = null;
        steamWire = null;
        steamRoute = null;
        waitingTicks = 0;
        feedback.Reset();
        if (steam.InLobby || steam.Busy)
            steam.Leave();
    }

    public void ConnectUdp(int slot, string port, string remote, int latency, bool manual, byte delay, byte prediction)
    {
        if (Connecting || Playing)
            return;
        try
        {
            if (!ushort.TryParse(port, out var localPort))
                throw new ArgumentException("Enter a valid local UDP port.");
            Slot = slot;
            manualSettings = manual ? (delay, prediction) : null;
            sessionPeer = (ulong)(2 - slot);
            readyCheck = new ReadyCheck(new LocalUdpDatagrams(localPort, remote, latency), Arena, manualSettings);
            ReadyStatus = readyCheck.Status;
            Error = null;
        }
        catch (DllNotFoundException)
        {
            Error = "GekkoNet library missing. See the README.";
        }
        catch (Exception failure) when (failure is ArgumentException or InvalidOperationException
                                         or BadImageFormatException or EntryPointNotFoundException or System.Net.Sockets.SocketException)
        {
            Error = failure.Message;
        }
    }

    private void UpdateReadyCheck()
    {
        bool useSteam = steamWire != null;
        try
        {
            if (useSteam && (steam.MatchFailure != null || !steam.ReadyAttemptActive))
                throw new InvalidOperationException(steam.MatchFailure ?? "STEAM READY CHECK CANCELED");
            readyCheck.Receive(null);
            ReadyStatus = readyCheck.Ready && manualSettings is { } manual
                ? $"Manual UDP   {manual.Delay}f delay / {manual.Window}f rollback" : readyCheck.Status;
            if (readyCheck.Failure is { } failure)
                throw new InvalidOperationException(failure);
            if (!readyCheck.Ready)
                return;

            var check = readyCheck;
            var profile = check.Profile;
            readyCheck = null;
            IRollbackTransport transport = useSteam ? check : new MatchDatagrams(check, check.MatchToken);
            session = GekkoSession.ConnectTransport(Slot, sessionPeer, transport,
                useSteam && recordingPath != null, manualSettings?.Delay ?? profile.Delay,
                manualSettings?.Window ?? profile.Window, Arena);
            waitingTicks = 0;
        }
        catch (Exception failure) when (failure is InvalidOperationException or ArgumentException or
                                        DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or
                                        System.Net.Sockets.SocketException)
        {
            readyCheck?.Dispose();
            readyCheck = null;
            steamWire = null;
            ReadyStatus = null;
            if (useSteam)
                steam.ResetReadyCheck();
            Error = failure.Message;
        }
    }

    public void StartSteamWhenReady()
    {
        if (Arena == null)
            return;
        manualSettings = null;
        steam.BeginReadyCheck();
        if (!steam.TryStart(out var start, out int slot, out sessionPeer))
            return;

        Slot = slot;
        steamWire = new SteamDatagrams(sessionPeer);
        readyCheck = new ReadyCheck(new MatchDatagrams(steamWire, start.Token), Arena);
        ReadyStatus = readyCheck.Status;
        Error = null;
    }

    public void Update(CoopInput input)
    {
        if (readyCheck != null)
        {
            UpdateReadyCheck();
            return;
        }
        if (session == null)
            return;

        try
        {
            if (steamWire != null && (steam.MatchFailure != null || !steam.InLobby))
            {
                Error = steam.MatchFailure ?? "STEAM LOBBY CLOSED";
                Leave();
                return;
            }
            session.Update(input, onStep: feedback.Record);
            if (session.Connected && session.Failure == null)
                feedback.PlayThrough(session.World.Tick - session.Prediction - 1, present);
            if (steamWire != null && (waitingTicks % 15 == 0 || steamRoute == null))
                steamRoute = steamWire.Route();
            if (session.Failure != null)
            {
                Error = session.Failure;
                Leave();
            }
            else if (++waitingTicks >= 60 * 15 && !session.Connected)
            {
                Error = steamWire == null ? "PEER DID NOT CONNECT. CHECK THE ADDRESSES." :
                    "STEAM PEER DID NOT CONNECT";
                Leave();
            }
        }
        catch (Exception failure) when (failure is InvalidOperationException or System.Net.Sockets.SocketException)
        {
            Error = failure.Message;
            Leave();
        }
    }
}
