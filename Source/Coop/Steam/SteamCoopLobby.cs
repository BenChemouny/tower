using System;
using Steamworks;

namespace Tower;

// Steam owns discovery and membership. A locked start record gives GekkoNet
// the same slot ordering and packet token on both clients.
internal sealed class SteamCoopLobby : IDisposable
{
    // Bump when the simulation, map, snapshot schema or input mapping changes.
    private static readonly string Protocol =
        $"tower-coop-17:{CoopWorld.StateSize}:{GameplayConfiguration.Fingerprint}:{Convert.ToHexString(NetworkProfile.Fingerprint)}";
    private const string ProtocolKey = "tower_protocol";
    private const string EpochKey = "tower_epoch";
    private const string ReadyKey = "tower_ready";
    private const string StartKey = "tower_start";

    private CallResult<LobbyCreated_t> created;
    private CallResult<LobbyEnter_t> entered;
    private Callback<GameLobbyJoinRequested_t> invite;
    private Callback<GameOverlayActivated_t> overlay;
    private Callback<SteamNetworkingMessagesSessionRequest_t> sessionRequest;
    private Callback<SteamNetworkingMessagesSessionFailed_t> sessionFailed;
    private ulong queuedInvite, joinTarget, local, owner, guest, allowedPeer;
    private Guid openedMatch, rejectedStart;
    private CSteamID selectedFriend;
    private bool pending, canceled, steamInitialized;
    private CSteamID lobby;

    public bool Available { get; private set; }
    public bool Online { get; private set; }
    public bool OverlayActive { get; private set; }
    public ulong LobbyId => lobby.m_SteamID;
    public bool InLobby => LobbyId != 0;
    public bool Busy => pending;
    public bool IsHost => InLobby && local == owner;
    public bool LocalReady => MemberReady(local);
    public bool PeerReady => MemberReady(Peer);
    private ulong Peer => local == owner ? guest : owner;
    public string LocalName { get; private set; } = "";
    public string SelectedFriendName => selectedFriend == default ? "" : SteamFriends.GetFriendPersonaName(selectedFriend);
    public string PeerName => Peer == 0 ? "" : SteamFriends.GetFriendPersonaName(new CSteamID(Peer));
    public string Status { get; private set; } = "";
    public string MatchFailure { get; private set; }
    public string InitializationDetail { get; private set; } = "";
    public string RelayAvailability { get; private set; } = "";
    public bool RelayOnly { get; private set; }

    public unsafe SteamCoopLobby(bool relayOnly)
    {
        try
        {
            var result = SteamNative.Initialize(out string details);
            if (result != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
            {
                Status = "STEAM INITIALIZATION FAILED";
                InitializationDetail = string.IsNullOrWhiteSpace(details) ? result.ToString() : details.Trim();
                Console.Error.WriteLine($"Steam initialization: {result}: {details}");
                return;
            }

            steamInitialized = true;
            if (relayOnly)
            {
                int iceDisabled = Constants.k_nSteamNetworkingConfig_P2P_Transport_ICE_Enable_Disable;
                RelayOnly = SteamNetworkingUtils.SetConfigValue(
                    ESteamNetworkingConfigValue.k_ESteamNetworkingConfig_P2P_Transport_ICE_Enable,
                    ESteamNetworkingConfigScope.k_ESteamNetworkingConfig_Global, IntPtr.Zero,
                    ESteamNetworkingConfigDataType.k_ESteamNetworkingConfig_Int32, (IntPtr)(&iceDisabled));
                if (!RelayOnly)
                {
                    Status = "STEAM COULD NOT ENABLE RELAY-ONLY MODE";
                    return;
                }
            }
            SteamNetworkingUtils.InitRelayNetworkAccess();
            local = SteamUser.GetSteamID().m_SteamID;
            LocalName = SteamFriends.GetPersonaName();
            created = CallResult<LobbyCreated_t>.Create();
            entered = CallResult<LobbyEnter_t>.Create();
            invite = Callback<GameLobbyJoinRequested_t>.Create(e => queuedInvite = e.m_steamIDLobby.m_SteamID);
            overlay = Callback<GameOverlayActivated_t>.Create(e => OverlayActive = e.m_bActive != 0);
            sessionRequest = Callback<SteamNetworkingMessagesSessionRequest_t>.Create(OnSessionRequest);
            sessionFailed = Callback<SteamNetworkingMessagesSessionFailed_t>.Create(OnSessionFailed);
            Available = true;
            RefreshLogin();
        }
        catch (Exception e) when (e is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            Status = e is EntryPointNotFoundException
                ? "STEAM API VERSION MISMATCH - RE-EXTRACT THE BUILD"
                : $"CANNOT LOAD {SteamNative.FileName} - RE-EXTRACT THE BUILD";
            Console.Error.WriteLine(e.Message);
        }
    }

    public void Pump()
    {
        if (!Available)
            return;
        SteamAPI.RunCallbacks();
        RefreshLogin();
        RelayAvailability = SteamNetworkingUtils.GetRelayNetworkStatus(out _).ToString()
            .Replace("k_ESteamNetworkingAvailability_", "");
        if (!InLobby)
            return;
        if (!Online)
        {
            Leave("STEAM WENT OFFLINE");
            return;
        }

        ulong currentOwner = SteamMatchmaking.GetLobbyOwner(lobby).m_SteamID;
        if (currentOwner != owner)
        {
            Leave("HOST LEFT THE STEAM LOBBY");
            return;
        }

        ulong previousGuest = guest;
        guest = 0;
        int members = SteamMatchmaking.GetNumLobbyMembers(lobby);
        for (int i = 0; i < members; i++)
        {
            ulong member = SteamMatchmaking.GetLobbyMemberByIndex(lobby, i).m_SteamID;
            if (member != owner)
            {
                guest = member;
                break;
            }
        }

        if (openedMatch != Guid.Empty && (guest == 0 || guest != previousGuest))
            Leave("PEER LEFT THE STEAM LOBBY");
        else if (previousGuest != 0 && previousGuest != guest && IsHost)
            SteamMatchmaking.SetLobbyMemberData(lobby, ReadyKey, "");
    }

    private void RefreshLogin()
    {
        bool wasOnline = Online;
        if (SteamUser.BLoggedOn())
        {
            ulong current = SteamUser.GetSteamID().m_SteamID;
            if (current != local)
            {
                if (InLobby)
                    Leave("STEAM ACCOUNT CHANGED");
                local = current;
                LocalName = SteamFriends.GetPersonaName();
            }
            Online = local != 0;
        }
        else
            Online = false;
        if (!InLobby && !pending)
        {
            if (!Online)
                Status = "STEAM OFFLINE - SIGN INTO THE STEAM CLIENT";
            else if (!wasOnline)
                Status = "READY TO HOST OR ACCEPT A STEAM INVITE";
        }
    }

    public void QueueInvite(ulong id) => queuedInvite = id;

    public ulong TakeInvite()
    {
        // Acknowledge the outstanding create/join call before launching another.
        if (pending || !Online)
            return 0;
        ulong id = queuedInvite;
        queuedInvite = 0;
        return id;
    }

    public void Host()
    {
        if (!Online || Busy || InLobby)
            return;
        pending = true;
        canceled = false;
        Status = "CREATING FRIENDS-ONLY LOBBY";
        var call = SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, 2);
        if (call == SteamAPICall_t.Invalid)
        {
            pending = false;
            Status = "STEAM COULD NOT REQUEST A LOBBY";
            return;
        }
        created.Set(call, OnCreated);
    }

    private void OnCreated(LobbyCreated_t result, bool failed)
    {
        pending = false;
        if (failed || result.m_eResult != EResult.k_EResultOK)
        {
            if (!canceled)
                Status = $"STEAM CREATE FAILED: {result.m_eResult}";
            return;
        }
        var id = new CSteamID(result.m_ulSteamIDLobby);
        if (canceled)
        {
            SteamMatchmaking.LeaveLobby(id);
            return;
        }

        lobby = id;
        owner = local;
        if (!SteamMatchmaking.SetLobbyData(lobby, ProtocolKey, Protocol) ||
            !SteamMatchmaking.SetLobbyData(lobby, EpochKey, Guid.NewGuid().ToString("N")))
        {
            Leave("COULD NOT SET LOBBY VERSION");
            return;
        }
        Status = "INVITE A FRIEND, THEN BOTH READY UP";
    }

    public void Join(ulong id)
    {
        if (!Online || Busy || id == 0 || lobby.m_SteamID == id)
            return;
        Leave();
        pending = true;
        canceled = false;
        joinTarget = id;
        Status = "JOINING STEAM INVITE";
        var call = SteamMatchmaking.JoinLobby(new CSteamID(id));
        if (call == SteamAPICall_t.Invalid)
        {
            pending = false;
            Status = "STEAM COULD NOT REQUEST TO JOIN";
            return;
        }
        entered.Set(call, OnEntered);
    }

    private void OnEntered(LobbyEnter_t result, bool failed)
    {
        pending = false;
        if (failed || result.m_EChatRoomEnterResponse !=
            (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess || result.m_ulSteamIDLobby != joinTarget)
        {
            if (!canceled)
                Status = $"STEAM JOIN FAILED: {(EChatRoomEnterResponse)result.m_EChatRoomEnterResponse}";
            return;
        }
        var id = new CSteamID(result.m_ulSteamIDLobby);
        if (canceled)
        {
            SteamMatchmaking.LeaveLobby(id);
            return;
        }

        lobby = id;
        owner = SteamMatchmaking.GetLobbyOwner(lobby).m_SteamID;
        if (LobbyValue(ProtocolKey) != Protocol || Epoch().Length == 0)
        {
            Leave("INCOMPATIBLE TOWER LOBBY / BUILD");
            return;
        }
        if (LobbyValue(StartKey).Length != 0)
        {
            Leave("THIS MATCH HAS ALREADY STARTED");
            return;
        }
        SteamMatchmaking.SetLobbyMemberData(lobby, ReadyKey, "");
        Status = "PRESS R WHEN READY";
    }

    public void Invite()
    {
        if (!IsHost || openedMatch != Guid.Empty)
            return;
        if (SteamUtils.IsOverlayEnabled())
            SteamFriends.ActivateGameOverlayInviteDialog(lobby);
        else
            Status = "OVERLAY UNAVAILABLE. USE LEFT/RIGHT AND J TO INVITE";
    }

    public void SelectFriend(int direction)
    {
        if (!IsHost || openedMatch != Guid.Empty)
            return;
        const EFriendFlags flags = EFriendFlags.k_EFriendFlagImmediate;
        int count = SteamFriends.GetFriendCount(flags);
        if (count <= 0)
            return;
        int index = direction > 0 ? -1 : 0;
        for (int i = 0; i < count; i++)
            if (SteamFriends.GetFriendByIndex(i, flags) == selectedFriend)
            {
                index = i;
                break;
            }

        for (int i = 0; i < count; i++)
        {
            index = (index + direction + count) % count;
            var friend = SteamFriends.GetFriendByIndex(index, flags);
            if (friend.m_SteamID == guest ||
                SteamFriends.GetFriendPersonaState(friend) == EPersonaState.k_EPersonaStateOffline)
                continue;
            selectedFriend = friend;
            return;
        }
        selectedFriend = default;
        Status = "NO OTHER STEAM FRIENDS ONLINE";
    }

    public void InviteSelected()
    {
        if (!IsHost || openedMatch != Guid.Empty)
            return;
        if (selectedFriend == default)
            SelectFriend(1);
        if (selectedFriend != default)
            Status = SteamMatchmaking.InviteUserToLobby(lobby, selectedFriend)
                ? "INVITE SENT" : "STEAM COULD NOT SEND THE INVITE";
    }

    public void ToggleReady()
    {
        if (InLobby && openedMatch == Guid.Empty && LobbyValue(StartKey).Length == 0)
            SteamMatchmaking.SetLobbyMemberData(lobby, ReadyKey, LocalReady ? "" : ReadyValue(Epoch()));
    }

    public void BeginReadyCheck()
    {
        if (!IsHost || openedMatch != Guid.Empty || guest == 0 || !LocalReady || !PeerReady ||
            LobbyValue(StartKey).Length != 0)
            return;
        var start = new SteamStart(Guid.NewGuid(), owner, guest);
        if (!SteamMatchmaking.SetLobbyJoinable(lobby, false) ||
            !SteamMatchmaking.SetLobbyData(lobby, StartKey, start.ToString()))
        {
            SteamMatchmaking.SetLobbyJoinable(lobby, true);
            Status = "STEAM COULD NOT START THE MATCH";
        }
    }

    public bool TryStart(out SteamStart start, out int slot, out ulong peer)
    {
        start = default;
        slot = local == owner ? 0 : 1;
        peer = Peer;
        if (!InLobby || openedMatch != Guid.Empty || guest == 0 ||
            !SteamStart.TryParse(LobbyValue(StartKey), out start) || start.Token == rejectedStart ||
            !start.Matches(owner, guest) || (local != owner && local != guest))
            return false;

        openedMatch = start.Token;
        allowedPeer = peer;
        MatchFailure = null;
        // The other peer can send before the Start metadata reaches this
        // client. Accept a request already queued for the now authorized ID.
        SteamNetworkingIdentity identity = default;
        identity.SetSteamID64(peer);
        SteamNetworkingMessages.AcceptSessionWithUser(ref identity);
        return true;
    }

    public bool ReadyAttemptActive =>
        InLobby && SteamStart.TryParse(LobbyValue(StartKey), out var start) && start.Token == openedMatch;

    public void ResetReadyCheck()
    {
        if (!InLobby)
            return;
        rejectedStart = openedMatch;
        openedMatch = Guid.Empty;
        allowedPeer = 0;
        MatchFailure = null;
        SteamMatchmaking.SetLobbyMemberData(lobby, ReadyKey, "");
        if (IsHost)
        {
            SteamMatchmaking.DeleteLobbyData(lobby, StartKey);
            SteamMatchmaking.SetLobbyJoinable(lobby, true);
        }
        Status = "BOTH PLAYERS MUST READY UP AGAIN";
    }

    private static string ReadyValue(string epoch) => Protocol + "/" + epoch;
    private string Epoch() => LobbyValue(EpochKey);
    private string LobbyValue(string key) => SteamMatchmaking.GetLobbyData(lobby, key) ?? "";
    private bool MemberReady(ulong id) => InLobby && id != 0 && Epoch() is { Length: > 0 } epoch &&
        SteamMatchmaking.GetLobbyMemberData(lobby, new CSteamID(id), ReadyKey) == ReadyValue(epoch);

    private void OnSessionRequest(SteamNetworkingMessagesSessionRequest_t request)
    {
        var identity = request.m_identityRemote;
        if (allowedPeer != 0 && identity.GetSteamID64() == allowedPeer)
            SteamNetworkingMessages.AcceptSessionWithUser(ref identity);
    }

    private void OnSessionFailed(SteamNetworkingMessagesSessionFailed_t failed)
    {
        if (allowedPeer != 0 && failed.m_info.m_identityRemote.GetSteamID64() == allowedPeer)
            MatchFailure = $"STEAM PEER FAILED ({failed.m_info.m_eEndReason})";
    }

    public void Leave(string reason = null)
    {
        canceled = pending;
        if (InLobby)
            SteamMatchmaking.LeaveLobby(lobby);
        if (openedMatch != Guid.Empty && reason != null)
            MatchFailure = reason;
        lobby = selectedFriend = default;
        owner = guest = allowedPeer = 0;
        openedMatch = rejectedStart = Guid.Empty;
        Status = reason ?? "READY TO HOST OR ACCEPT A STEAM INVITE";
    }

    public void Dispose()
    {
        Leave();
        sessionFailed?.Dispose();
        sessionRequest?.Dispose();
        overlay?.Dispose();
        invite?.Dispose();
        entered?.Dispose();
        created?.Dispose();
        if (steamInitialized)
            SteamAPI.Shutdown();
        steamInitialized = Available = Online = false;
    }
}
