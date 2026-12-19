using System;
using Tower.Presentation;
using Tower.Session;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Session.Steam;

namespace Tower.App;

internal enum MainSubmenu { None, Tools, Replays, Settings }

internal sealed partial class CoopLobby : IDisposable
{
    internal bool UnlimitedPractice { get; set; }
    internal MatchLoadout LocalParty { get; set; }
    internal MatchLoadout Party => Match.Active ? Match.Loadout : LocalParty;
    public SessionController Session { get; }
    private MatchSession Match => Session.Match;
    public string ReadyStatus => Match.ReadyStatus;
    private bool steamMode;
    public double FramePacingSeconds => Match.FramePacingSeconds;

    public bool MainMenu { get; set; } = true;
    public MainSubmenu Submenu { get; private set; }
    public bool SteamMode => steamMode;
    public string Error => Match.Error;
    public int Slot => Match.Slot;

    public GekkoNetworkStatus Network => Match.Stats;
    public int Resimulated => Match.Resimulated;
    public string Route => Match.Route ?? (SimulatedLatency == 0 ? "DIRECT UDP" : $"UDP / +{SimulatedLatency} ms outbound");

    public CoopLobby(ArenaView view, SteamCoopLobby steam, string recordingPath, GameAudio audio)
    {
        presentation = new ArenaPresentation(view, audio);
        Session = new SessionController(steam, recordingPath);
        Session.Feedback += Present;
        Session.RestoreBossCue += presentation.RestoreBossCue;
        Session.OnlineAdvanced += presentation.ApplyMotion;
        Session.PresentationReset += presentation.Reset;
        steamMode = Match.SteamOnline;
    }

    public void OpenSubmenu(MainSubmenu page)
    {
        if (!MainMenu)
            ReturnToMenu();
        Submenu = page;
    }

    public string OpenReplay(string path)
    {
        string error = Session.OpenReplay(path);
        if (error == null)
        {
            MainMenu = false;
            Submenu = MainSubmenu.None;
            Display = ArenaDisplay.Sprites;
            practiceDark = false;
        }
        return error;
    }

    public void ExitArena()
    {
        if (Session.InReplay)
            OpenSubmenu(MainSubmenu.Replays);
        else if (Session.InPlayground || Session.Lab != null)
            OpenSubmenu(MainSubmenu.Tools);
        else
            ReturnToMenu();
    }

    public void OpenPractice(bool playground = false, LevelFile level = null)
    {
        Controls.BeginParty();
        LocalParty = null;
        Session.OpenPractice(playground, level);
        MainMenu = false;
        Submenu = MainSubmenu.None;
        playgroundPreview = null;
        Lighting = LightingView.Final;
        Display = playground && Session.Tutorial == null && !InspectLighting ? ArenaDisplay.Overlay : ArenaDisplay.Sprites;
        practiceDark = false;
    }

    public void OpenMovementLab()
    {
        Controls.BeginParty();
        Session.OpenMovementLab();
        MainMenu = false;
        Submenu = MainSubmenu.None;
        Display = ArenaDisplay.Sprites;
        practiceDark = false;
    }

    public void OpenLobby(bool useSteam, LevelFile level = null)
    {
        if (OperatingSystem.IsBrowser()) return;
        LeaveMatch();
        MainMenu = false;
        steamMode = useSteam;
        Session.SelectLevel(level);
        Match.Error = null;
    }

    public void ReturnToMenu()
    {
        LeaveMatch();
        MainMenu = true;
        Match.Error = null;
    }

    public void JoinByCode(string code)
    {
        if (ulong.TryParse(code.Trim(), out ulong id) && id != 0)
            JoinSteamInvite(id);
        else
            Match.Error = "Enter a valid Steam lobby ID.";
    }

    public void QueueSteamInvite(ulong id)
    {
        MainMenu = false;
        steamMode = true;
        Match.QueueSteamInvite(id);
    }

    public void JoinSteamInvite(ulong id)
    {
        if (Match.IsSteamLobby(id))
            return;
        LeaveMatch();
        MainMenu = false;
        steamMode = true;
        Match.Error = null;
        Match.JoinSteamLobby(id);
    }

    private void LeaveMatch()
    {
        LocalParty = null;
        UnlimitedPractice = false;
        Session.Leave();
        Submenu = MainSubmenu.None;
    }

    public SteamLobbyStatus ReadSteamLobby() => Match.ReadSteamLobby();
    public void HostSteamLobby()
    {
        Match.Error = null;
        Match.HostSteamLobby();
    }
    public void OpenSteamFriends() => Match.OpenSteamFriends();
    public void InviteThroughSteam() => Match.InviteThroughSteam();
    public void SelectSteamFriend(int direction) => Match.SelectSteamFriend(direction);
    public void InviteSelectedSteamFriend() => Match.InviteSelectedSteamFriend();

    public void ToggleSteamReady() => Session.ToggleSteamReady();

    internal void StartLocalParty(MatchLoadout party)
    {
        SelectedAppearance = new(party.Local(0).Character, party.Local(0).Weapon);
        Session.OpenPractice(level: party.Level, players: party.Count, weaponMask: party.WeaponMask, playRun: party.Level.PvP || !UnlimitedPractice, rules: party.Rules);
        MainMenu = false;
        Display = ArenaDisplay.Sprites;
        practiceDark = false;
    }

    public void Dispose()
    {
        Session.Dispose();
    }
}
