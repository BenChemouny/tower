using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Tower.Input;
using Tower.Presentation;
using Tower.Session;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Session.Practice;
using Tower.Session.Steam;
using Tower.Simulation;

namespace Tower.App;

internal enum MainSubmenu { None, Tools, Replays, Settings, Quit }

internal sealed class CoopLobby : IDisposable
{
    private readonly ArenaPresentation presentation;
    internal MatchLoadout LocalParty { get; set; }
    internal MatchLoadout Party => Match.Active ? Match.Loadout : LocalParty;
    internal PlayerAppearance SelectedAppearance { get; set; }
    public SessionController Session { get; }
    private MatchSession Match => Session.Match;
    public string ReadyStatus => Match.ReadyStatus;
    public bool ManualUdp { get; private set; }
    public void ToggleManualUdp() => ManualUdp = !ManualUdp;
    private bool practiceDark;
    public bool InspectLighting => Session.InPlayground && Session.DisplayLevel?.Lighting != null;
    public LightingView Lighting { get; private set; } = LightingView.Final;
    public void SelectLighting(LightingView lighting) => Lighting = lighting;
    public bool PlaygroundEffects { get; private set; } = true;

    public void TogglePlaygroundEffects()
    {
        if (!Session.InPlayground)
            return;
        PlaygroundEffects = !PlaygroundEffects;
        presentation.ResetEffects();
    }

    public Point ArenaShake => Session.InPlayground && Display == ArenaDisplay.Hitboxes ? Point.Zero : presentation.Shake;
    public CoopWorld.Actor DrawnPlaygroundPose => presentation.DrawnActor(Session.World, 0, Display);

    private void Present(FeedbackFrame frame)
    {
        bool enhanced = !Session.InPlayground || PlaygroundEffects;
        presentation.Present(frame, Session.Playing ? Session.World : null, enhanced);
    }
    private bool steamMode;
    private static readonly int[] LatencyOptions = { 0, 30, 60, 100, 150, 200 };
    private int latencyIndex;
    public int SimulatedLatency => LatencyOptions[latencyIndex];
    public void CycleLatency() => latencyIndex = (latencyIndex + 1) % LatencyOptions.Length;

    public bool UdpCorrectionSmoothing { get; private set; } = true;
    private bool SmoothRemoteCorrections => steamMode || UdpCorrectionSmoothing;

    public void ToggleUdpCorrectionSmoothing()
    {
        UdpCorrectionSmoothing = !UdpCorrectionSmoothing;
        presentation.ResetRemote();
        if (Session.Playing && Session.World.PlayerCount == 2)
            presentation.UpdateRemote(Session.World.Actors[1 - Match.Slot]);
    }

    public byte UdpInputDelay { get; private set; } = GekkoSession.DefaultLocalDelay;
    public byte UdpPrediction { get; private set; } = GekkoSession.DefaultPrediction;
    public void CycleInputDelay() => UdpInputDelay = UdpInputDelay == 6 ? (byte)0 : (byte)(UdpInputDelay + 1);
    public void CyclePrediction() => UdpPrediction = UdpPrediction == 18 ? (byte)6 : (byte)(UdpPrediction + 2);
    public byte InputDelay => Match.InputDelay ?? UdpInputDelay;
    public byte Prediction => Match.Prediction ?? UdpPrediction;

    private int udpSlot;
    private int field;
    private string port = "7000";
    private string remote = "127.0.0.1:7001";

    public double FramePacingSeconds => Match.FramePacingSeconds;

    public bool EditingJoinCode { get; set; }
    public bool MainMenu { get; set; } = true;
    public MainSubmenu Submenu { get; private set; }
    public bool SteamMode => steamMode;
    public string Error => Match.Error;
    public int Slot => Session.Playing ? Match.Slot : udpSlot;
    public string Port => port;
    public string Remote => remote;
    public int Field => this.field;
    public ArenaDisplay Display { get; private set; }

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
        LocalParty = null;
        Session.OpenPractice(playground, level);
        MainMenu = false;
        Submenu = MainSubmenu.None;
        Lighting = LightingView.Final;
        Display = playground && !InspectLighting ? ArenaDisplay.Overlay : ArenaDisplay.Sprites;
        practiceDark = false;
    }

    public void OpenMovementLab()
    {
        Session.OpenMovementLab();
        MainMenu = false;
        Submenu = MainSubmenu.None;
        Display = ArenaDisplay.Sprites;
        practiceDark = false;
    }

    public void CycleDisplay() => Display = (ArenaDisplay)(((int)Display + 1) % 3);

    public GekkoNetworkStatus Network => Match.Stats;
    public int Resimulated => Match.Resimulated;
    public string Route => Match.Route ?? (SimulatedLatency == 0 ? "DIRECT UDP" : $"UDP / +{SimulatedLatency} ms outbound");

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

    public void SelectUdpField(int index) => field = index;

    public CoopLobby(ArenaView view, SteamCoopLobby steam, string recordingPath, GameAudio audio)
    {
        presentation = new ArenaPresentation(view, audio);
        Session = new SessionController(steam, recordingPath);
        Session.Feedback += Present;
        Session.OnlineAdvanced += presentation.ApplyMotion;
        Session.PresentationReset += presentation.Reset;
        steamMode = Match.SteamOnline;
    }

    public void Text(char character)
    {
        if (Session.InReplay || MainMenu || steamMode || Session.Connecting || !char.IsAsciiDigit(character) && (field != 2 || character is not ('.' or ':')))
            return;
        if (field == 1 && port.Length < 5)
            port += character;
        else if (field == 2 && remote.Length < 21)
            remote += character;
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
        Session.Leave();
        Submenu = MainSubmenu.None;
    }

    public void Update(HostInput keys)
    {
        presentation.Advance();
        if (Session.InPractice)
        {
            UpdatePracticeControls(keys);
            return;
        }

        if (!MainMenu && !steamMode && keys.Pressed(Keys.F6) && keys.IsActive)
            ToggleUdpCorrectionSmoothing();

        if (Match.Active)
        {
            if (keys.Pressed(Keys.F1))
                LeaveMatch();
            else
            {
                CoopInput input = keys.IsActive && (!steamMode || !Match.SteamOverlayActive)
                    ? ArcherInput.Read(keys) : 0;
                Session.Update(input, OtherInputs(keys));
                if (Session.Playing && Session.World.PlayerCount == 2 && SmoothRemoteCorrections)
                    presentation.UpdateRemote(Session.World.Actors[1 - Match.Slot], Match.RemoteCorrection);
            }
            return;
        }

        if (MainMenu)
            return;

        if (steamMode)
        {
            UpdateSteam(keys);
            return;
        }

        if (keys.Pressed(Keys.L))
            CycleLatency();
        if (keys.Pressed(Keys.Up))
            field = (field + 2) % 3;
        if (keys.Pressed(Keys.Down) || keys.Pressed(Keys.Tab))
            field = (field + 1) % 3;
        if (field == 0 && (keys.Pressed(Keys.Left) || keys.Pressed(Keys.Right)))
            ToggleUdpSlot();
        if (keys.Pressed(Keys.Back))
        {
            if (field == 1 && port.Length > 0) port = port[..^1];
            if (field == 2 && remote.Length > 0) remote = remote[..^1];
        }
        if (keys.Pressed(Keys.Delete))
        {
            if (field == 1) port = "";
            if (field == 2) remote = "";
        }
        if (keys.Pressed(Keys.Enter))
            ConnectUdp();
    }

    private void UpdatePracticeControls(HostInput keys)
    {
        if (keys.Pressed(Keys.F1))
        {
            ExitArena();
            return;
        }

        if (keys.Pressed(Keys.R))
        {
            if (Session.InReplay)
                Session.RestartReplay();
            else
                Session.ResetPractice();
        }
        if (!Session.InReplay)
        {
            if (keys.Pressed(Keys.H))
                Session.ToggleSeeking();
            if (keys.Pressed(Keys.F))
                practiceDark = !practiceDark;
        }
        if (Session.CanChangeWeapon)
        {
            if (keys.Pressed(Keys.D1)) Session.ChangePlaygroundWeapon(PracticeWeapon.Bow);
            if (keys.Pressed(Keys.D2)) Session.ChangePlaygroundWeapon(PracticeWeapon.Peltast);
            if (keys.Pressed(Keys.D3)) Session.ChangePlaygroundWeapon(PracticeWeapon.Chakram);
        }
        if (Session.Lab is { } lab)
        {
            for (int i = 0; i < MovementLab.Stations.Length; i++)
                if (keys.Pressed(Keys.D1 + i))
                {
                    Session.SelectMovementDrill((MovementLab.Drill)i);
                    break;
                }
            if (keys.Pressed(Keys.T))
                lab.FeedArrow();
            if (keys.Pressed(Keys.G))
                lab.ToggleGhostSpeed();
        }
        if ((Session.InPlayground || Session.InReplay || Session.Lab != null) && keys.Pressed(Keys.B))
            CycleDisplay();
        if (keys.Pressed(Keys.Enter))
            Session.TogglePracticePause();
        if (Session.InReplay && Session.ReplayFrame > 0 && keys.Pressed(Keys.OemComma))
            Session.SeekReplay(Session.ReplayFrame - 1);
        else if (keys.Pressed(Keys.OemPeriod))
            Session.RequestPracticeStep();

        Session.Update(Session.InReplay ? 0 : ArcherInput.Read(keys), OtherInputs(keys));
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

    public SteamLobbyStatus ReadSteamLobby() => Match.ReadSteamLobby();
    public void HostSteamLobby() => Match.HostSteamLobby();
    public void InviteThroughSteam() => Match.InviteThroughSteam();
    public void SelectSteamFriend(int direction) => Match.SelectSteamFriend(direction);
    public void InviteSelectedSteamFriend() => Match.InviteSelectedSteamFriend();

    public void ToggleSteamReady() => Session.ToggleSteamReady();

    private void UpdateSteam(HostInput keys)
    {

        if (!Match.SteamOverlayActive)
        {
            if (keys.Pressed(Keys.F1))
            {
                LeaveMatch();
                Match.Error = null;
                return;
            }
            if (keys.Pressed(Keys.I))
                InviteThroughSteam();
            else if (keys.Pressed(Keys.J))
                InviteSelectedSteamFriend();
            else if (keys.Pressed(Keys.Left))
                SelectSteamFriend(-1);
            else if (keys.Pressed(Keys.Right))
                SelectSteamFriend(1);
            else if (keys.Pressed(Keys.R))
                ToggleSteamReady();
            else if (!EditingJoinCode && keys.Pressed(Keys.Enter) && !Match.InSteamLobby)
                HostSteamLobby();
        }

        Match.StartSteamWhenReady();
    }

    internal void StartLocalParty(MatchLoadout party)
    {
        SelectedAppearance = new(party.Local(0).Character, party.Local(0).Weapon);
        Session.OpenPractice(level: party.Level, players: party.Count, weaponMask: party.WeaponMask);
        MainMenu = false;
        Display = ArenaDisplay.Sprites;
        practiceDark = false;
    }

    private ulong OtherInputs(HostInput input)
    {
        var party = Party;
        if (party == null || !input.IsActive || Match.SteamOverlayActive) return 0;
        ulong result = 0;
        for (int pad = 1; pad < 4; pad++)
        {
            int actor = party.Actor(party.Peer, pad);
            if (actor < 0) continue;
            var keys = new HostInput(default, default, GamePad.GetState((PlayerIndex)pad), true);
            result |= (ulong)(ushort)ArcherInput.Read(keys) << (actor * 16);
        }
        return result;
    }

    private void ApplyParty(MatchLoadout party)
    {
        for (int peer = 0; peer < party.Peers; peer++)
            for (int pad = 0; pad < 4; pad++)
            {
                int actor = party.Actor(peer, pad);
                if (actor < 0) continue;
                var choice = party.Choice(peer, pad);
                presentation.SetPlayerAppearance(actor, new PlayerAppearance(choice.Character, choice.Weapon));
            }
    }

    internal void DrawEntrance(CoopWorld world, MatchLoadout party)
    {
        ApplyParty(party);
        presentation.Render(world, party.Actor(party.Peer, 0), false, false, Matrix.Identity,
            ArenaDisplay.Sprites, null, null, party.Level, LightingView.Final);
    }

    public void Render(Matrix transform)
    {
        if (Session.Playing || Session.InPractice)
        {
            var forecast = Session.InPlayground && Display != ArenaDisplay.Sprites ? Session.Forecast() : null;
            if (Party is { Committed: true } party) ApplyParty(party);
            else for (int i = 0; i < Session.World.PlayerCount; i++)
            {
                PlayerAppearance? appearance = null;
                if (Session.BlockDrill != null)
                    appearance = i == 0 ? new PlayerAppearance(0, 1) : new PlayerAppearance(2, 0);
                else if (i == 0 && Session.InPlayground)
                    appearance = SelectedAppearance with { Weapon = (int)Session.World.EquippedWeapon };
                else if (i == 0 && Session.InPractice && !Session.InReplay && Session.Lab == null)
                    appearance = SelectedAppearance;
                presentation.SetPlayerAppearance(i, appearance);
            }
            presentation.Render(Session.World, Session.InPractice ? 0 : Match.Slot, Session.InPractice && practiceDark,
                Session.Playing && Session.World.PlayerCount == 2 && SmoothRemoteCorrections, transform,
                Session.InPlayground || Session.InReplay || Session.Lab != null ? Display : ArenaDisplay.Sprites,
                forecast, Session.Lab?.Demo.World, Session.DisplayLevel, InspectLighting ? Lighting : LightingView.Final);
        }
    }

    public void Dispose()
    {
        Session.Dispose();
    }
}
