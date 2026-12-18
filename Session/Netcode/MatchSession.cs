using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Tower.Session.Configuration;
using Tower.Session.Steam;
using Tower.Simulation;

namespace Tower.Session.Netcode;

internal readonly record struct SteamLobbyStatus(bool Online, bool Busy, ulong LobbyId,
    bool IsHost, bool LocalReady, SteamCoopLobby.Member[] Members,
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
    private sealed record SteamLink(SteamDatagrams Wire, ReadyCheck Check);
    private Dictionary<ulong, SteamLink> steamLinks;
    private SteamStart steamStart;
    private bool reportedProfile;
    private long profileDeadline;
    private bool SteamChecking => steamLinks != null && session == null;
    private string steamRoute;
    private int waitingTicks;
    private (byte Delay, byte Window)? manualSettings;

    public MatchLoadout Loadout { get; private set; }
    public bool SelectingLoadout => Active && !Playing && Loadout is { AllPeersPresent: true };

    private void BeginLoadout(int slot, int count)
    {
        Loadout = new MatchLoadout(slot, count);
    }

    public int Slot { get; private set; }
    public bool ReadyForEntrance => session != null && Loadout is { Committed: true };
    public bool Playing => session is { Connected: true };
    public bool Connecting => SteamChecking || readyCheck != null || session != null && !Playing;
    public bool Active => SteamChecking || readyCheck != null || session != null;
    public CoopWorld World => session?.World;
    public CoopWorld RenderWorld => session?.Clip.Frame(World);
    public bool ResultConfirmed => World is { RunEnded: true } && session.ConfirmedTick >= World.RunEndTick;
    public byte? InputDelay => session?.InputDelay;
    public byte? Prediction => session?.Prediction;
    public GekkoNetworkStatus Stats => session?.Stats ?? default;
    public int Resimulated => session?.LastResimulated ?? 0;
    public (CoopWorld.Actor Before, CoopWorld.Actor After)? RemoteCorrection => session?.RemoteCorrection;
    public string Route => steamLinks != null ? steamRoute ?? "STEAM CONNECTING" : null;
    public string Error { get; set; }
    public string ReadyStatus { get; private set; }
    public double FramePacingSeconds => Playing
        ? Math.Clamp((Stats.FramesAhead - 1.5) * .00023, 0, .0018)
        : 0;

    public bool SteamOnline => steam.Online;
    public bool SteamOverlayActive => steam.OverlayActive;
    public void OpenSteamFriends() => steam.OpenFriends();
    public SteamLobbyStatus ReadSteamLobby() =>
        new(steam.Online, steam.Busy, steam.LobbyId, steam.IsHost, steam.LocalReady, steam.Members,
            steam.SelectedFriendName, steam.Status,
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
            if (steamLinks != null && recordingPath != null && session.World.Tick > 0)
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
        else
            DisposeSteamChecks();
        readyCheck?.CancelLoadout();
        readyCheck?.Dispose();
        readyCheck = null;
        Loadout = null;
        ReadyStatus = null;
        session = null;
        steamLinks = null;
        steamRoute = null;
        waitingTicks = 0;
        feedback.Reset();
        if (steam is { InLobby: true } or { Busy: true })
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
            BeginLoadout(slot, 2);
            readyCheck = new ReadyCheck(new LocalUdpDatagrams(localPort, remote, latency), null, manualSettings,
                Loadout, 1 - slot);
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
        try
        {
            readyCheck.Receive(null);
            ReadyStatus = readyCheck.Ready && manualSettings is { } manual
                ? $"Manual UDP   {manual.Delay}f delay / {manual.Window}f rollback" : readyCheck.Status;
            if (readyCheck.Failure is { } failure)
                throw new InvalidOperationException(failure);
            if (!readyCheck.Ready || !readyCheck.LoadoutComplete)
                return;

            var check = readyCheck;
            var profile = check.Profile;
            check.BeginGameplay();
            readyCheck = null;
            Slot = Loadout.Actor(Loadout.Peer, 0);
            session = GekkoSession.ConnectRoster(Slot, ActorOwners([1, 2]),
                new Dictionary<ulong, IRollbackTransport> { [sessionPeer] = new MatchDatagrams(check, check.MatchToken) },
                false, manualSettings?.Delay ?? profile.Delay, manualSettings?.Window ?? profile.Window, Loadout.Level.Arena, Loadout.WeaponMask, Loadout.Rules);
            waitingTicks = 0;
        }
        catch (Exception failure) when (IsConnectionError(failure))
        {
            readyCheck?.Dispose();
            readyCheck = null;
            ReadyStatus = null;
            Error = failure.Message;
        }
    }

    private static bool IsConnectionError(Exception failure) =>
        failure is InvalidOperationException or ArgumentException or DllNotFoundException or EntryPointNotFoundException
            or BadImageFormatException or System.Net.Sockets.SocketException;

    public void StartSteamWhenReady()
    {
        if (Active) return;
        steam.BeginReadyCheck();
        if (!steam.TryStart(out steamStart, out int slot))
            return;

        Slot = slot;
        BeginLoadout(slot, steamStart.Roster.Length);
        steamLinks = new Dictionary<ulong, SteamLink>();
        for (int i = 0; i < steamStart.Roster.Length; i++)
        {
            if (i == slot)
                continue;
            ulong peer = steamStart.Roster[i];
            var wire = new SteamDatagrams(peer, slot, i);
            steamLinks.Add(peer, new SteamLink(wire, new ReadyCheck(new MatchDatagrams(wire, steamStart.Token), null, loadout: Loadout, remotePeer: i)));
        }
        reportedProfile = false;
        ReadyStatus = "MEASURING PEER CONNECTIONS…";
        Error = null;
    }

    private void UpdateSteamCheck()
    {
        try
        {
            if (steam.MatchFailure != null || !steam.ReadyAttemptActive)
                throw new InvalidOperationException(steam.MatchFailure ?? "STEAM READY CHECK CANCELED");
            if (reportedProfile && Stopwatch.GetTimestamp() >= profileDeadline)
                throw new InvalidOperationException("STEAM GROUP READY CHECK TIMED OUT.");

            int ready = 0, worst = -1;
            foreach (var link in steamLinks.Values)
            {
                link.Check.Receive(null);
                if (link.Check.Failure is { } failure)
                    throw new InvalidOperationException(failure);
                if (link.Check.Ready && link.Check.LoadoutComplete)
                {
                    ready++;
                    worst = Math.Max(worst, link.Check.ProfileIndex);
                }
            }
            ReadyStatus = $"CONNECTION CHECKS {ready}/{steamLinks.Count}";
            if (ready != steamLinks.Count)
                return;
            if (!reportedProfile)
            {
                steam.ReportProbe(steamStart, worst);
                reportedProfile = true;
                profileDeadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 45;
            }
            ReadyStatus = "AGREEING ON GROUP ROLLBACK SETTINGS…";
            int index = steam.AgreedProfile(steamStart);
            if (index < 0)
                return;
            var profile = NetworkProfile.Get(index);
            foreach (var link in steamLinks.Values)
                link.Check.BeginGameplay();
            Slot = Loadout.Actor(Loadout.Peer, 0);
            session = GekkoSession.ConnectRoster(Slot, ActorOwners(steamStart.Roster),
                steamLinks.ToDictionary(link => link.Key, link => (IRollbackTransport)link.Value.Check),
                recordingPath != null, profile.Delay, profile.Window, Loadout.Level.Arena, Loadout.WeaponMask, Loadout.Rules);
            ReadyStatus = $"{profile.Name} profile   {profile.Delay}f delay / {profile.Window}f rollback";
            waitingTicks = 0;
        }
        catch (Exception failure) when (IsConnectionError(failure))
        {
            DisposeSteamChecks();
            steam.ResetReadyCheck();
            ReadyStatus = null;
            Error = failure is EntryPointNotFoundException ? "REBUILD THE TOWER GEKKONET LIBRARY" : failure.Message;
        }
    }

    private void DisposeSteamChecks()
    {
        if (steamLinks == null)
            return;
        foreach (var link in steamLinks.Values)
        {
            link.Check.CancelLoadout();
            link.Check.Dispose();
        }
        steamLinks = null;
    }

    private ulong[] ActorOwners(ulong[] peers)
    {
        var owners = new ulong[Loadout.Count];
        for (int peer = 0; peer < peers.Length; peer++)
            for (int pad = 0; pad < 4; pad++)
                if (Loadout.Actor(peer, pad) is >= 0 and var actor) owners[actor] = peers[peer];
        return owners;
    }

    public void Update(CoopInput input, ulong additionalInputs = 0)
    {
        if (SteamChecking)
        {
            UpdateSteamCheck();
            return;
        }
        if (readyCheck != null)
        {
            UpdateReadyCheck();
            return;
        }
        if (session == null)
            return;

        try
        {
            if (steamLinks != null && (steam.MatchFailure != null || !steam.InLobby))
            {
                Error = steam.MatchFailure ?? "STEAM LOBBY CLOSED";
                Leave();
                return;
            }
            session.Update(input, onStep: feedback.Record, additionalInputs: additionalInputs, pollOnly: !Loadout.CanConnect);
            if (session.Connected && session.Failure == null)
                feedback.Present(session.World.Tick, session.ConfirmedTick, Slot, present, Loadout.LocalActorMask);
            if (steamLinks != null && (waitingTicks % 15 == 0 || steamRoute == null))
                steamRoute = steamLinks.Count == 1 ? steamLinks.Values.First().Wire.Route() :
                    $"STEAM {steamLinks.Count} PEERS / {Stats.AveragePing:0} ms MAX AVG";
            if (session.Failure != null)
            {
                Error = session.Failure;
                Leave();
            }
            else if (++waitingTicks >= 60 * 15 && !session.Connected)
            {
                Error = steamLinks == null ? "PEER DID NOT CONNECT. CHECK THE ADDRESSES." :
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
