using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using Gum;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Graphics;

namespace Tower;

internal sealed partial class TowerUi
{
    private const int PanelWidth = 640, Height = ArenaLayout.CanvasHeight;
    private const int CanvasWidth = ArenaLayout.CanvasWidth;
    private const int SideWidth = ArenaLayout.ToolSideWidth;
    private const int RightPanel = CanvasWidth - SideWidth;
    private static readonly Color Ink = new(244, 239, 252);
    private static readonly Color Muted = new(188, 180, 210);
    private static readonly Color Mint = new(119, 228, 196);
    private static readonly Color Amber = new(255, 195, 127);

    private readonly PixelUiTheme theme;
    private readonly GameAudio audio;
    private readonly GumService gum = GumService.Default;
    private readonly ContainerRuntime canvas = new();
    private readonly ContainerRuntime main, steamPanel, udp, hud, diagnostics, practice, spawn;
    private readonly ContainerRuntime tools, replayBrowser, replayControls, settings;
    private readonly TextRuntime steamStatus, steamMembers, steamCode, steamFriend, udpStatus, steamInitDetail;
    private readonly TextRuntime hudTitle, hudStatus, rightHudTitle, rightHudStatus, diagText, practiceText;
    private readonly NineSliceRuntime diagnosticsFrame;
    private readonly Button arenaExit, practiceToggle;
    private readonly ContainerRuntime dockHud, liveHud;
    private readonly TextRuntime liveStatus, livePeers;
    private readonly NineSliceRuntime livePeerFrame;
    private readonly Button host, invite, inviteFriend, ready, join, friendPrev, friendNext;
    private readonly Button udpSlot, udpPort, udpPeer, udpConnect, udpLatency, udpDelay, udpPrediction, udpSmoothing, udpMode;
    private readonly TextBox joinCode;
    private readonly List<FrameworkElement> menuControls = new(), steamControls = new();
    private readonly List<FrameworkElement> toolControls = new(), browserControls = new();
    private readonly List<FrameworkElement> settingsControls = new();
    private readonly Button integerScaling, aspectFitScaling, diagnosticsToggle;
    public ArenaScaling Scaling { get; private set; }
    public bool UsesToolDock => EditingLevel || practice.Visible || replayControls.Visible;
    private readonly TextRuntime replaySelection, replayBrowserStatus, replayPlaybackStatus;
    private readonly Button previousReplay, nextReplay, playReplay, pauseReplay;
    private readonly Button replayDisplay;
    private readonly Button replaySpeed;
    private readonly TextRuntime replayInput;
    private readonly RectangleRuntime replayTimelineProgress, replayTimelineThumb;
    private const int ReplayTrackTop = 49, ReplayTrackBottom = 354;
    private const int ReplayTrackX = RightPanel + 19;
    private MouseState previousReplayMouse;
    private bool scrubbingReplay;
    private int replayFrameCount;
    private readonly Action<int> seekReplay;
    private string[] replays = Array.Empty<string>();
    private int replayIndex;
    private string replayListError, replayOpenError;
    private readonly Button spawnToggle, spawnArcher, spawnFlyer, spawnFlying5;
    private bool showDiagnostics, showSpawn;
    private bool showPractice = true;
    private CoopWorld lastPracticeWorld;
    private CoopInput lastPracticeEdge;
    private readonly Button displayMode, pausePractice, stepPractice, startRecording, stopRecording;
    private readonly ContainerRuntime inspectTab, timingTab, effectsTab;
    private readonly Button inspectTabButton, timingTabButton, effectsTabButton, effectsToggle;
    private enum PlaygroundTab { Inspect, Timing, Effects }
    private PlaygroundTab selectedPlaygroundTab;
    private readonly TextRuntime playgroundPose, replayStatus;
    private readonly TextRuntime forecastValue, delayValue, delayTiming;
    private readonly Button earlier, later, lessDelay, moreDelay;

    public TowerUi(Game1 game, CoopLobby flow, GameAudio audio)
    {
        this.audio = audio;
        gum.Initialize(game);
        RenderingLibrary.Graphics.Renderer.TextureFilter = TextureFilter.Point;
        theme = new PixelUiTheme(game.GraphicsDevice);
        canvas.Width = CanvasWidth;
        canvas.Height = Height;
        gum.Root.Children.Add(canvas);
        main = Page();
        tools = Page();
        replayBrowser = Page();
        settings = Page();
        steamPanel = Page();
        udp = Page();
        CreateLevelScreens(game, flow);
        hud = Layer();
        hud.Width = CanvasWidth;

        main.Children.Add(theme.Frame(44, 56, 552, 362, new Color(55, 50, 78), recessed: true));
        PixelUiTheme.Font(Label(main, "TOWER", 72, 86), "SilkscreenTitle");
        Label(main, "ARCHERY CO-OP", 72, 158, Mint);
        Label(main, "Invite a friend or warm up in the arena.", 72, 190, Muted);
        Action(main, "PLAY ON STEAM", 72, 237, 238, () => game.ChooseLobby(true));
        Action(main, "SOLO PRACTICE", 328, 237, 238, game.OpenSolo);
        Action(main, "DIRECT UDP", 72, 296, 238, () => game.ChooseLobby(false));
        Action(main, "QUIT", 328, 296, 238, game.Exit);
        Action(main, "TOOLS", 72, 348, 238, () => flow.OpenSubmenu(MainSubmenu.Tools));
        Action(main, "SETTINGS", 328, 348, 238, () => flow.OpenSubmenu(MainSubmenu.Settings));
        Rect(main, 72, 394, 494, 1, new Color(84, 74, 111));
        Label(main, "Tab to focus   /   Enter to select   /   F3 Diagnostics", 72, 397, Muted);

        Header(tools, "TOOLS", "Practice and replay");
        Action(tools, "DEBUG PLAYGROUND", 36, 126, 268, game.OpenPlayground);
        Action(tools, "PLAY REPLAY", 36, 176, 268, () => BrowseReplays(flow));
        Action(tools, "LEVEL EDITOR", 36, 226, 268, OpenEditor);
        Action(tools, "BACK", 36, 418, 100, flow.ReturnToMenu);

        Header(settings, "SETTINGS", "Arena scaling");
        integerScaling = Action(settings, "INTEGER", 36, 124, 268, () => Scaling = ArenaScaling.Integer);
        aspectFitScaling = Action(settings, "ASPECT FIT", 36, 182, 268, () => Scaling = ArenaScaling.AspectFit);
        var integerScalingHelp = Label(settings, "Integer uses whole pixels where the window allows.", 36, 243, Muted);
        var aspectFitScalingHelp = Label(settings, "Aspect Fit uses as much space as possible.", 36, 270, Muted);
        Action(settings, "BACK", 36, 418, 100, flow.ReturnToMenu);

        Header(replayBrowser, "PLAY REPLAY", "Debug Playground recordings");
        previousReplay = Action(replayBrowser, "<", 36, 132, 42, () => SelectReplay(-1));
        nextReplay = Action(replayBrowser, ">", 562, 132, 42, () => SelectReplay(1));
        replaySelection = Label(replayBrowser, "", 92, 144, Mint);
        replaySelection.Width = 456;
        replaySelection.WidthUnits = DimensionUnitType.Absolute;
        replaySelection.MaxNumberOfLines = 1;
        replaySelection.IsTruncatingWithEllipsisOnLastLine = true;
        replayBrowserStatus = ConnectionLabel(replayBrowser, 187);
        playReplay = Action(replayBrowser, "PLAY", 36, 244, 142, () =>
        {
            if (replays.Length > 0)
                replayOpenError = flow.OpenReplay(replays[replayIndex]);
        });
        Action(replayBrowser, "BACK", 36, 418, 100, () => flow.OpenSubmenu(MainSubmenu.Tools));

        Header(steamPanel, "STEAM CO-OP", "Friends-only lobby");
        steamLevel = Action(steamPanel, "SELECT LEVEL", 382, 68, 222, () =>
        {
            if (flow.ReadSteamLobby() is { InLobby: true, IsHost: false })
                flow.Session.SyncSteamLevel(reload: true);
            else
                OpenLevelPicker(flow.Session.SelectSteamLevel);
        }, height: 30);
        host = Action(steamPanel, "CREATE LOBBY", 36, 124, 171, flow.HostSteamLobby);
        joinCode = new TextBox { X = 226, Y = 124, Width = 235, Height = 38 };
        joinCode.Placeholder = "Steam lobby ID";
        joinCode.MaxLength = 20;
        if (joinCode.Visual is TextBoxVisual inputVisual)
            theme.Style(inputVisual);
        steamPanel.Children.Add(joinCode.Visual);
        steamControls.Add(joinCode);
        join = Action(steamPanel, "JOIN LOBBY", 474, 124, 130, () => flow.JoinByCode(joinCode.Text));
        steamMembers = Label(steamPanel, "", 40, 179);
        steamCode = Label(steamPanel, "", 40, 210, Muted);
        invite = Action(steamPanel, "STEAM INVITE", 36, 244, 171, flow.InviteThroughSteam);
        ready = Action(steamPanel, "READY", 226, 244, 171, flow.ToggleSteamReady);
        Label(steamPanel, "Starts when both ready", 415, 256, Muted);
        friendPrev = Action(steamPanel, "<", 36, 302, 42, () => flow.SelectSteamFriend(-1));
        friendNext = Action(steamPanel, ">", 88, 302, 42, () => flow.SelectSteamFriend(1));
        steamFriend = Label(steamPanel, "", 144, 314);
        inviteFriend = Action(steamPanel, "INVITE FRIEND", 416, 302, 188, flow.InviteSelectedSteamFriend);
        steamPanel.Children.Add(theme.Frame(36, 352, 568, 56, new Color(60, 53, 80), recessed: true));
        steamStatus = ConnectionLabel(steamPanel, 358);
        steamInitDetail = Label(steamPanel, "", 48, 382, Muted);
        Action(steamPanel, "BACK", 36, 418, 100, flow.ReturnToMenu);

        Header(udp, "DIRECT UDP", "Local and LAN testing");
        udpLevel = Action(udp, "SELECT LEVEL", 382, 68, 222, () => OpenLevelPicker(flow.Session.SelectLevel), height: 30);
        udpSlot = Action(udp, "", 36, 120, 568, flow.ToggleUdpSlot);
        udpPort = Action(udp, "", 36, 161, 568, () => flow.SelectUdpField(1));
        udpPeer = Action(udp, "", 36, 202, 568, () => flow.SelectUdpField(2));
        udpLatency = Action(udp, "", 36, 243, 568, flow.CycleLatency);
        udpDelay = Action(udp, "", 36, 284, 278, flow.CycleInputDelay);
        udpPrediction = Action(udp, "", 326, 284, 278, flow.CyclePrediction);
        udpSmoothing = Action(udp, "", 36, 325, 568, flow.ToggleUdpCorrectionSmoothing);
        udpMode = Action(udp, "", 150, 418, 240, flow.ToggleManualUdp);
        udpConnect = Action(udp, "CONNECT", 416, 418, 188, flow.ConnectUdp);
        udp.Children.Add(theme.Frame(36, 368, 568, 44, new Color(60, 53, 80), recessed: true));
        udpStatus = ConnectionLabel(udp, 370);
        Action(udp, "BACK", 36, 418, 100, flow.ReturnToMenu);
        foreach (var page in new[] { main, tools, settings, replayBrowser, steamPanel, udp })
            WidenMenu(page);
        ConfigureMenuColumns(integerScalingHelp, aspectFitScalingHelp);

        dockHud = new ContainerRuntime { Width = CanvasWidth, Height = Height, HasEvents = false };
        liveHud = new ContainerRuntime { Width = CanvasWidth, Height = Height, HasEvents = false };
        hud.Children.Add(dockHud);
        hud.Children.Add(liveHud);
        OverlayFrame(dockHud, 0, 0, SideWidth, Height);
        OverlayFrame(dockHud, RightPanel, 0, SideWidth, Height);
        hudTitle = Label(dockHud, "", 9, 15, Mint);
        hudStatus = Label(dockHud, "", 9, 65);
        rightHudTitle = Label(dockHud, "", RightPanel + 9, 15, Mint);
        rightHudStatus = Label(dockHud, "", RightPanel + 9, 65);
        OverlayFrame(liveHud, 12, 8, 402, 28);
        livePeerFrame = OverlayFrame(liveHud, 426, 8, 426, 28);
        liveStatus = Label(liveHud, "", 20, 13, Mint);
        livePeers = Label(liveHud, "", 434, 13);
        liveStatus.FontScale = livePeers.FontScale = .65f;
        arenaExit = Action(hud, "MENU", 12, 438, 88, flow.ExitArena, height: 30);
        practiceToggle = Action(hud, "TOOLS", 108, 438, 112, TogglePractice, height: 30);

        replayControls = Layer();
        replayControls.Width = CanvasWidth;
        const int replayInset = 8, replayPanelWidth = SideWidth - 2 * replayInset;
        seekReplay = flow.Session.SeekReplay;
        SidePanelText(replayControls, "TIMELINE", RightPanel + replayInset, 18, Mint);
        Rect(replayControls, ReplayTrackX - 2, ReplayTrackTop, 5, ReplayTrackBottom - ReplayTrackTop, Muted * .38f);
        replayTimelineProgress = new RectangleRuntime
        {
            X = ReplayTrackX - 2, Y = ReplayTrackTop, Width = 5,
            Height = 0, FillColor = Mint, IsFilled = true, StrokeWidth = 0
        };
        replayTimelineThumb = new RectangleRuntime
        {
            X = ReplayTrackX - 7, Y = ReplayTrackTop - 3, Width = 15,
            Height = 7, FillColor = Ink, IsFilled = true, StrokeWidth = 0
        };
        replayControls.Children.Add(replayTimelineProgress);
        replayControls.Children.Add(replayTimelineThumb);
        pauseReplay = Action(replayControls, "PAUSE", RightPanel + replayInset, 368, replayPanelWidth,
            flow.Session.TogglePracticePause, height: 24);
        replaySpeed = Action(replayControls, "", RightPanel + replayInset, 397, replayPanelWidth,
            flow.Session.CycleReplaySpeed, height: 24);
        replayDisplay = Action(replayControls, "", replayInset, 187, replayPanelWidth, flow.CycleDisplay, height: 24);

        SidePanelText(replayControls, "INPUT", RightPanel + 39, 46, Mint).Width = SideWidth - 47;
        replayInput = SidePanelText(replayControls, "", RightPanel + 39, 66, Ink);
        replayInput.Width = SideWidth - 47;
        replayPlaybackStatus = SidePanelText(replayControls, "", replayInset, 137, Amber);
        replayPlaybackStatus.MaxNumberOfLines = 5;
        replayPlaybackStatus.IsTruncatingWithEllipsisOnLastLine = true;

        practice = Layer();
        practice.Width = CanvasWidth;
        const int sideInset = 8, sideContent = SideWidth - 2 * sideInset;
        const int inspectX = RightPanel + sideInset;
        SidePanelText(practice, "TABS / F5", sideInset, 139, Mint);
        inspectTabButton = Action(practice, "INSPECT", sideInset, 160, sideContent,
            () => selectedPlaygroundTab = PlaygroundTab.Inspect, height: 24);
        timingTabButton = Action(practice, "TIMING", sideInset, 188, sideContent,
            () => selectedPlaygroundTab = PlaygroundTab.Timing, height: 24);
        effectsTabButton = Action(practice, "EFFECTS", sideInset, 216, sideContent,
            () => selectedPlaygroundTab = PlaygroundTab.Effects, height: 24);

        inspectTab = PracticeTabPanel();
        timingTab = PracticeTabPanel();
        effectsTab = PracticeTabPanel();

        SidePanelText(inspectTab, "Cyan body\nRed hit zone\nGreen pickup\nPink pivot", sideInset, 255, Muted);
        practiceText = SidePanelText(inspectTab, "", inspectX, 109, Ink);
        playgroundPose = SidePanelText(inspectTab, "", inspectX, 252, Mint);

        forecastValue = SidePanelText(timingTab, "", sideInset, 252, new Color(220, 174, 255));
        earlier = Action(timingTab, "-", sideInset, 270, 44, () => flow.Session.Playground.AdjustForecast(-1), height: 22);
        later = Action(timingTab, "+", sideInset + 52, 270, 44, () => flow.Session.Playground.AdjustForecast(1), height: 22);
        SidePanelText(timingTab, "Purple forecast\nHolds input", sideInset, 296, Muted);
        delayValue = SidePanelText(timingTab, "", inspectX, 109, Ink);
        lessDelay = Action(timingTab, "-", inspectX, 128, 44, () => flow.Session.Playground.AdjustDelay(-1), height: 22);
        moreDelay = Action(timingTab, "+", inspectX + 52, 128, 44, () => flow.Session.Playground.AdjustDelay(1), height: 22);
        delayTiming = SidePanelText(timingTab, "", inspectX, 156, Muted);

        effectsToggle = Action(effectsTab, "", sideInset, 253, sideContent, flow.TogglePlaygroundEffects, height: 26);
        SidePanelText(effectsTab, "Off keeps base\nsound cues.", sideInset, 289, Muted);
        SidePanelText(effectsTab, "Hitstop\nScreen shake\nSprite effects\nAudio layers\nand pitch", inspectX, 109, Mint);

        replayStatus = SidePanelText(practice, "", sideInset, 379, Amber);
        replayStatus.MaxNumberOfLines = 4;
        replayStatus.IsTruncatingWithEllipsisOnLastLine = true;

        displayMode = Action(practice, "", inspectX, 310, sideContent, flow.CycleDisplay, height: 24);
        pausePractice = Action(practice, "", inspectX, 338, sideContent, flow.Session.TogglePracticePause, height: 24);
        stepPractice = Action(practice, "STEP / .", inspectX, 366, sideContent, flow.Session.RequestPracticeStep, height: 24);
        startRecording = Action(practice, "START REC", inspectX, 394, sideContent, flow.Session.TogglePracticeRecording, height: 24);
        stopRecording = Action(practice, "END REC", inspectX, 394, sideContent, flow.Session.TogglePracticeRecording, height: 24);

        diagnostics = Layer();
        diagnosticsFrame = OverlayFrame(diagnostics, 306, 70, 318, 96);
        OverlayTitle(Label(diagnostics, "ROLLBACK DIAGNOSTICS", 316, 75, Mint));
        diagText = Label(diagnostics, "", 316, 99);
        diagText.Width = 298;
        diagText.WidthUnits = DimensionUnitType.Absolute;
        spawn = Layer();
        OverlayFrame(spawn, 398, 70, 226, 139);
        OverlayTitle(Label(spawn, "SPAWN", 410, 74, Mint));
        spawnArcher = Action(spawn, "ARCHER", 410, 99, 202, () => flow.Session.RequestSpawn(CoopInput.SpawnArcher), height: 29);
        spawnFlyer = Action(spawn, "FLYER", 410, 134, 202, () => flow.Session.RequestSpawn(CoopInput.SpawnFlyer), height: 29);
        spawnFlying5 = Action(spawn, "FLYING5", 410, 169, 202, () => flow.Session.RequestSpawn(CoopInput.SpawnFlying5), height: 29);
        spawnToggle = Action(canvas, "s", 542, 10, 38, ToggleSpawn, height: 32);
        diagnosticsToggle = Action(canvas, "i", 586, 10, 38, ToggleDiagnostics, height: 32);
        Refresh(flow);
    }

    public void TogglePractice() => showPractice = !showPractice;
    public void ToggleDiagnostics()
    {
        showDiagnostics = !showDiagnostics;
        if (showDiagnostics)
            showSpawn = false;
    }

    public void ToggleSpawn()
    {
        if (!spawnToggle.IsVisible)
            return;
        showSpawn = !showSpawn;
        if (showSpawn)
            showDiagnostics = false;
    }
    public bool EditingJoinCode => steamPanel.Visible && joinCode.IsFocused;
    public void SubmitJoinCode(CoopLobby flow) => flow.JoinByCode(joinCode.Text);

    private void BrowseReplays(CoopLobby flow)
    {
        replayIndex = 0;
        replayListError = replayOpenError = null;
        replays = Array.Empty<string>();
        try
        {
            replays = Directory.GetFiles(PracticeReplay.DirectoryPath, "*.replay");
            Array.Sort(replays, (left, right) => StringComparer.Ordinal.Compare(right, left));
        }
        catch (DirectoryNotFoundException)
        {
            // The folder is created by the first recording.
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            replayListError = "Could not read the replay folder.";
            Console.Error.WriteLine(failure.Message);
        }
        flow.OpenSubmenu(MainSubmenu.Replays);
    }

    private void SelectReplay(int offset)
    {
        replayIndex = Math.Clamp(replayIndex + offset, 0, Math.Max(0, replays.Length - 1));
        replayOpenError = null;
    }

    public void Refresh(CoopLobby flow)
    {
        if (editorPlaytest && !flow.Session.InPlayground)
        {
            editorPlaytest = false;
            RefreshEditor();
        }
        arenaExit.Text = editorPlaytest ? "EDITOR" : "MENU";
        bool inSolo = flow.Session.InPractice && !LevelScreenActive;
        levelPicker.Visible = levelChosen != null;
        levelEditorPage.Visible = EditingLevel;
        diagnosticsToggle.IsVisible = !LevelScreenActive;
        bool normal = !LevelScreenActive;
        main.Visible = normal && !inSolo && flow.MainMenu && flow.Submenu == MainSubmenu.None;
        tools.Visible = normal && flow.MainMenu && flow.Submenu == MainSubmenu.Tools;
        settings.Visible = normal && flow.MainMenu && flow.Submenu == MainSubmenu.Settings;
        if (settings.Visible)
        {
            integerScaling.Text = Scaling == ArenaScaling.Integer ? "INTEGER / ACTIVE" : "INTEGER";
            aspectFitScaling.Text = Scaling == ArenaScaling.AspectFit ? "ASPECT FIT / ACTIVE" : "ASPECT FIT";
        }
        replayBrowser.Visible = normal && flow.MainMenu && flow.Submenu == MainSubmenu.Replays;
        if (replayBrowser.Visible)
        {
            bool hasReplay = replays.Length > 0;
            previousReplay.IsEnabled = replayIndex > 0;
            nextReplay.IsEnabled = replayIndex < replays.Length - 1;
            playReplay.IsEnabled = hasReplay;
            replaySelection.Text = hasReplay ? Safe(Path.GetFileName(replays[replayIndex]), 55) : "";
            replayBrowserStatus.Text = replayOpenError ?? replayListError ??
                (hasReplay ? $"Recording {replayIndex + 1} / {replays.Length}" : "Record a run in Debug Playground to play it here.");
        }
        steamPanel.Visible = normal && !inSolo && !flow.MainMenu && !flow.Session.Playing && flow.SteamMode;
        udp.Visible = normal && !inSolo && !flow.MainMenu && !flow.Session.Playing && !flow.SteamMode;
        hud.Visible = normal && (inSolo || flow.Session.Playing);
        rightHudTitle.Text = "";
        rightHudStatus.Text = "";
        spawnToggle.IsVisible = hud.Visible && !flow.Session.InReplay;
        if (!spawnToggle.IsVisible)
            showSpawn = false;
        spawn.Visible = showSpawn;
        if (showSpawn)
        {
            spawnArcher.IsEnabled = flow.Session.CanSpawn(CoopInput.SpawnArcher);
            spawnFlyer.IsEnabled = flow.Session.CanSpawn(CoopInput.SpawnFlyer);
            spawnFlying5.IsEnabled = flow.Session.CanSpawn(CoopInput.SpawnFlying5);
        }
        diagnostics.Visible = normal && showDiagnostics;
        practice.Visible = normal && flow.Session.InPlayground && showPractice && !showDiagnostics;
        replayControls.Visible = normal && flow.Session.InReplay;
        dockHud.Visible = UsesToolDock;
        liveHud.Visible = !UsesToolDock;
        practiceToggle.IsVisible = normal && flow.Session.InPlayground;
        practiceToggle.Text = showPractice ? "HIDE TOOLS" : "SHOW TOOLS";
        var steam = steamPanel.Visible || showDiagnostics ? flow.ReadSteamLobby() : default;
        if (steamPanel.Visible)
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
        if (udp.Visible)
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

        var n = flow.Network;
        var world = flow.Session.World;
        if (flow.Session.InReplay)
        {
            hudTitle.Text = "REPLAY";
            hudStatus.Text = $"Frame\n{flow.Session.ReplayFrame}\n/ {flow.Session.ReplayLength}";
            bool canAdvance = flow.Session.ReplayError == null && flow.Session.ReplayFrame < flow.Session.ReplayLength;
            pauseReplay.Text = flow.Session.PracticePaused ? "RESUME" : "PAUSE";
            pauseReplay.IsEnabled = canAdvance;
            replayFrameCount = flow.Session.ReplayLength;
            float progress = flow.Session.ReplayFrame / (float)Math.Max(1, replayFrameCount);
            replayTimelineProgress.Height = progress * (ReplayTrackBottom - ReplayTrackTop);
            replayTimelineThumb.Y = ReplayTrackTop + replayTimelineProgress.Height - 3;
            replayDisplay.Text = DisplayLabel(flow.Display);
            replaySpeed.Text = $"RATE {flow.Session.ReplaySpeed:0.##}X";
            replayInput.Text = ReplayInputLabel(flow.Session.ReplayFrame, flow.Session.ReplayInput);
            replayPlaybackStatus.Text = flow.Session.ReplayError ??
                (canAdvance ? flow.Session.PracticePaused ? "Paused" : "Playing" : "Replay complete");
        }
        else if (inSolo)
        {
            var actor = world.Actors[0];
            hudTitle.Text = flow.Session.InPlayground ? "DEBUG\nPLAYGROUND" : "SOLO\nPRACTICE";
            hudStatus.Text = $"Arrows {actor.Ammo}\n{SideStatus(actor)}\nHits {world.Stats.Hits}" + WaveStatus(world);
            rightHudTitle.Text = flow.Session.PracticePaused ? "PAUSED" : "";
            rightHudStatus.Text = world.Seeking ? "R Reset" : "R Reset\nSeek off";
            if (practice.Visible)
            {
                inspectTab.Visible = selectedPlaygroundTab == PlaygroundTab.Inspect;
                timingTab.Visible = selectedPlaygroundTab == PlaygroundTab.Timing;
                effectsTab.Visible = selectedPlaygroundTab == PlaygroundTab.Effects;
                ButtonTint(inspectTabButton, inspectTab.Visible ? PixelUiTheme.Primary : PixelUiTheme.Button);
                ButtonTint(timingTabButton, timingTab.Visible ? PixelUiTheme.Primary : PixelUiTheme.Button);
                ButtonTint(effectsTabButton, effectsTab.Visible ? PixelUiTheme.Primary : PixelUiTheme.Button);
                effectsToggle.Text = flow.PlaygroundEffects ? "FX ON" : "FX OFF";
                if (!ReferenceEquals(lastPracticeWorld, world))
                {
                    lastPracticeWorld = world;
                    lastPracticeEdge = 0;
                }
                if (actor.Pressed != 0)
                    lastPracticeEdge = (CoopInput)actor.Pressed;
                int age = actor.Dash != 0 ? world.ActionTick - actor.DashStarted + 1 : 0;
                string move = actor.CatchStop > 0 ? "CATCH STOP" : actor.Slide != 0 ? "SLIDE" :
                    age > world.Tuning.Player.DodgeTicks ? "STALL" : actor.Dash != 0 ? "DODGE" :
                    actor.Ledge != 0 ? "LEDGE" : actor.Boost > 0 ? "BOOST" : "FREE";
                practiceText.Text = $"Tick {world.Tick}\n{move}\nDodge {age} / {actor.Cooldown}\n" +
                    $"VX {actor.Vx}\nVY {actor.Vy}\nCoyote {actor.Coyote}\n" +
                    $"Jump {actor.JumpBuffer} / {actor.JumpHold}\nCatch {actor.CatchStop}\n" +
                    $"Wings {actor.Wings} Pad {actor.LastPad}\nMiracle {actor.MiracleTick}\n" +
                    $"Edge {(lastPracticeEdge == 0 ? "-" : Safe(lastPracticeEdge.ToString(), 10))}";
                var drawn = flow.DrawnPlaygroundPose;
                playgroundPose.Text = $"Sim {actor.X / (float)CoopWorld.Scale:0.0} {actor.Y / (float)CoopWorld.Scale:0.0}\n" +
                    $"Draw {drawn.X / CoopWorld.Scale} {drawn.Y / CoopWorld.Scale}\nFrame 0 (static)";
                displayMode.Text = DisplayLabel(flow.Display);
                pausePractice.Text = flow.Session.PracticePaused ? "RESUME" : "PAUSE";
                stepPractice.IsEnabled = flow.Session.PracticePaused;
                startRecording.IsVisible = !flow.Session.Recording;
                stopRecording.IsVisible = flow.Session.Recording;
                string status = flow.Session.ReplayStatus;
                replayStatus.Text = status.Length > 22 && status.EndsWith(".replay", StringComparison.Ordinal)
                    ? $"Saved replay\n{status[..11]}\n{status[11..22]}\n{status[22..]}"
                    : status;
                int frames = flow.Session.Playground.ForecastFrames;
                int delay = flow.Session.Playground.DelayTicks;
                earlier.IsEnabled = frames > 0;
                later.IsEnabled = frames < PlaygroundTools.MaxForecastFrames;
                lessDelay.IsEnabled = delay > 0;
                moreDelay.IsEnabled = delay < PlaygroundTools.MaxDelayTicks;
                forecastValue.Text = frames == 0 ? "Forecast off" : $"Forecast +{frames}f";
                delayValue.Text = $"Delay {delay}t";
                delayTiming.Text = $"{delay * 1000.0 / 60:0}ms local\n~{delay * 2000.0 / 60:0}ms RTT";
            }
        }
        else if (flow.Session.Playing)
        {
            var a = world.Actors[flow.Slot];
            hudTitle.Text = $"P{flow.Slot + 1} / YOU";
            hudStatus.Text = $"Arrows {a.Ammo}\n{SideStatus(a)}" + WaveStatus(world);
            rightHudTitle.Text = world.PlayerCount == 2 ? $"P{2 - flow.Slot}" : "TEAM";
            rightHudStatus.Text = string.Join("\n\n", Enumerable.Range(0, world.PlayerCount)
                .Where(slot => slot != flow.Slot).Select(slot => world.PlayerCount == 2
                    ? $"Arrows {world.Actors[slot].Ammo}\n{SideStatus(world.Actors[slot])}"
                    : $"P{slot + 1}  {world.Actors[slot].Ammo} arrows\n{SideStatus(world.Actors[slot])}"));
            if (!flow.SteamMode)
                rightHudStatus.Text += $"\n\nF6 Smooth\n{(flow.UdpCorrectionSmoothing ? "On" : "Off")}";
        }

        if (liveHud.Visible && hud.Visible)
        {
            string left = hudTitle.Text.Replace('\n', ' ');
            liveStatus.Text = $"{left}   {hudStatus.Text.Trim().Replace("\n", "  /  ")}";
            livePeerFrame.X = inSolo ? 632 : 426;
            livePeerFrame.Width = CanvasWidth - 12 - livePeerFrame.X;
            livePeers.X = livePeerFrame.X + 8;
            if (inSolo)
                livePeers.Text = $"{rightHudTitle.Text}   {rightHudStatus.Text.Replace("\n", "  /  ")}".Trim();
            else
            {
                livePeers.Text = string.Join("  /  ", Enumerable.Range(0, world.PlayerCount)
                    .Where(slot => slot != flow.Slot).Select(slot =>
                        $"P{slot + 1} {world.Actors[slot].Ammo} / {SideStatus(world.Actors[slot])}"));
                if (!flow.SteamMode)
                    livePeers.Text += flow.UdpCorrectionSmoothing ? "  /  F6 smooth on" : "  /  F6 smooth off";
            }
        }

        if (showDiagnostics)
        {
            string report = world != null && (flow.Session.Playing || flow.Session.Connecting)
                ? $"{Safe(flow.Route, 34)}\nTick {world.Tick}   RTT {n.LastPing} ms\nAverage {n.AveragePing:0} ms   Jitter {n.Jitter:0.0} ms\nAhead {n.FramesAhead:0.0}f   Stalls {n.Stalls}\nRollbacks {n.Rollbacks}   Last {flow.Resimulated}f   Max {n.MaxRollback}f\nInput delay {flow.InputDelay}f   Limit {flow.Prediction}f\nHits {world.Stats.Hits}   Enemy shots {world.Stats.EnemyShots}\nTiles {world.Stats.BrokenTiles}/{world.Stats.FallenTiles}   Wraps {world.Stats.Wraps}" +
                    (flow.SteamMode ? "" : $"\nSmoothing {(flow.UdpCorrectionSmoothing ? "on" : "off")}   F6")
                : flow.ReadyStatus?.Replace("   |   ", "\n") ?? $"{(inSolo ? "Solo practice" : "No rollback session")}\nSteam: {(steam.Online ? "Online" : "Unavailable")}{(string.IsNullOrEmpty(steam.RelayAvailability) ? "" : $"\nRelay access: {Safe(steam.RelayAvailability, 25)}")}\n{Safe(flow.Error ?? "", 37)}";
            diagText.Text = report.TrimEnd();
            diagnosticsFrame.Height = 35 + Math.Max(1, diagText.WrappedText.Count) * 20;
        }
    }

    private static string ReplayInputLabel(int frame, CoopInput input)
    {
        if (frame == 0)
            return "Initial state";
        if (input == 0)
            return "None";

        return input.ToString()
            .Replace(", ", "\n")
            .Replace("SpawnArcher", "+Archer")
            .Replace("SpawnFlyer", "+Flyer")
            .Replace("SpawnFlying5", "+Flying5");
    }

    private static string DisplayLabel(ArenaDisplay display) => display switch
    {
        ArenaDisplay.Overlay => "B: BOTH",
        ArenaDisplay.Hitboxes => "B: BOXES",
        _ => "B: SPRITES"
    };

    private static string WaveStatus(CoopWorld world) => !world.Arena.WavesEnabled || world.Arena.WaveCount == 0 ? "" :
        world.WavesCleared ? "\nWaves cleared" :
        world.WaveIntroRemaining > 0 ? $"\nWave {world.Stats.Wave}/{world.Arena.WaveCount}\nStarts {world.WaveIntroRemaining / 60f:0.0}s" :
        $"\nWave {world.Stats.Wave}/{world.Arena.WaveCount}\n{world.WaveEnemiesRemaining} enemies";

    private static string SideStatus(CoopWorld.Actor actor) =>
        actor.Respawn != 0 ? "Respawn" : actor.Shield != 0 ? "Shield" : "Exposed";

    public void Layout(int width, int height, Rectangle? gameplay)
    {
        float zoom = gameplay is { } rect
            ? rect.Height / (float)Height
            : Math.Min(width / (float)CanvasWidth, height / (float)Height);
        if (zoom <= 0)
            return;
        gum.Renderer.Camera.Zoom = zoom;
        editorArena = EditingLevel && gameplay is { } editorLayout ? ArenaLayout.Arena(editorLayout, docked: true) : Rectangle.Empty;
        canvas.X = gameplay is { } layout ? layout.X / zoom : (width / zoom - CanvasWidth) / 2;
        canvas.Y = gameplay is { } bounds ? bounds.Y / zoom : (height / zoom - Height) / 2;
        diagnostics.X = CanvasWidth - PanelWidth;
        spawn.X = gameplay.HasValue ? SideWidth * 2 : 0;
        diagnosticsToggle.X = gameplay.HasValue ? RightPanel + 60 : CanvasWidth - 54;
        spawnToggle.X = RightPanel + 14;
        diagnosticsToggle.Y = spawnToggle.Y = gameplay.HasValue ? 428 : 10;
    }

    private void ConfigureMenuColumns(TextRuntime integerHelp, TextRuntime aspectFitHelp)
    {
        const int left = 36, gap = 20;
        const int contentWidth = CanvasWidth - 2 * left;
        const int toolWidth = (contentWidth - 2 * gap) / 3;
        for (int i = 0; i < 3; i++)
            PlaceButton((Button)toolControls[i], left + i * (toolWidth + gap), 128, toolWidth);

        const int columnWidth = (contentWidth - gap) / 2;
        const int second = left + columnWidth + gap;
        PlaceButton(integerScaling, left, 126, columnWidth);
        PlaceButton(aspectFitScaling, second, 126, columnWidth);
        integerHelp.X = left;
        aspectFitHelp.X = second;
        integerHelp.Y = aspectFitHelp.Y = 184;
        integerHelp.Width = aspectFitHelp.Width = columnWidth;
        integerHelp.WidthUnits = aspectFitHelp.WidthUnits = DimensionUnitType.Absolute;
    }

    private static void WidenMenu(ContainerRuntime page)
    {
        // Convert the original menu coordinates once at initialization. Window resizing
        // changes only the Gum camera zoom and canvas offset.
        page.Width = CanvasWidth;
        page.Children[0].Width = CanvasWidth - 28;
        const float scale = (CanvasWidth - 72f) / (PanelWidth - 72f);
        for (int i = 1; i < page.Children.Count; i++)
        {
            var element = page.Children[i];
            element.X = 36 + (element.X - 36) * scale;
            if (element.WidthUnits == DimensionUnitType.Absolute)
                element.Width *= scale;
        }
    }

    public void Update(GameTime gameTime, bool active)
    {
        gum.Update(gameTime);
        theme.Update(gum.Cursor);
        UpdateEditorPointer(active);
        UpdateReplayPointer(active);
    }

    private void UpdateReplayPointer(bool active)
    {
        var mouse = Mouse.GetState();
        if (!active || !replayControls.Visible || replayFrameCount == 0)
            scrubbingReplay = false;
        else
        {
            float zoom = gum.Renderer.Camera.Zoom;
            float x = mouse.X / zoom - canvas.X;
            float y = mouse.Y / zoom - canvas.Y;
            bool pressed = mouse.LeftButton == ButtonState.Pressed;
            bool began = pressed && previousReplayMouse.LeftButton == ButtonState.Released &&
                Math.Abs(x - ReplayTrackX) <= 15 && y >= ReplayTrackTop - 6 && y <= ReplayTrackBottom + 6;
            if (began || scrubbingReplay && mouse.Y != previousReplayMouse.Y)
            {
                float progress = Math.Clamp((y - ReplayTrackTop) / (ReplayTrackBottom - ReplayTrackTop), 0, 1);
                seekReplay((int)MathF.Round(progress * replayFrameCount));
            }
            scrubbingReplay = pressed && (began || scrubbingReplay);
        }
        previousReplayMouse = mouse;
    }

    public void Draw() => gum.Draw();
    public void Close()
    {
        gum.Uninitialize();
        theme.Dispose();
        pickerTexture.Dispose();
        editorTexture.Dispose();
    }

    private ContainerRuntime Layer()
    {
        var layer = new ContainerRuntime { Width = PanelWidth, Height = Height, HasEvents = false };
        canvas.Children.Add(layer);
        return layer;
    }

    private ContainerRuntime Page(int width = PanelWidth)
    {
        var page = Layer();
        page.Width = width;
        page.Children.Add(theme.Frame(14, 14, width - 28, 452, new Color(74, 66, 99)));
        return page;
    }

    private void Header(ContainerRuntime layer, string title, string subtitle)
    {
        PixelUiTheme.Font(Label(layer, title, 36, 39), "Silkscreen");
        Label(layer, subtitle, 38, 80, Mint);
    }

    private static void Rect(ContainerRuntime layer, int x, int y, int width, int height, Color color) =>
        layer.Children.Add(new RectangleRuntime
        {
            X = x, Y = y, Width = width, Height = height, IsFilled = true, FillColor = color, StrokeWidth = 0
        });

    private TextRuntime Label(ContainerRuntime layer, string text, int x, int y, Color? color = null)
    {
        var label = new TextRuntime { X = x, Y = y, Text = text, Color = color ?? Ink };
        PixelUiTheme.Font(label);
        layer.Children.Add(label);
        return label;
    }

    private ContainerRuntime PracticeTabPanel()
    {
        var panel = new ContainerRuntime { Width = CanvasWidth, Height = Height, HasEvents = false };
        practice.Children.Add(panel);
        return panel;
    }

    private TextRuntime SidePanelText(ContainerRuntime panel, string text, int x, int y, Color color)
    {
        var label = Label(panel, text, x, y, color);
        label.Width = SideWidth - 16;
        label.WidthUnits = DimensionUnitType.Absolute;
        label.FontScale = .65f;
        return label;
    }

    private TextRuntime ConnectionLabel(ContainerRuntime layer, int y)
    {
        var label = Label(layer, "", 48, y, Amber);
        label.Width = 544;
        label.WidthUnits = DimensionUnitType.Absolute;
        label.MaxNumberOfLines = 2;
        label.IsTruncatingWithEllipsisOnLastLine = true;
        return label;
    }

    private Button Action(ContainerRuntime layer, string text, int x, int y, int width, Action click, int height = 38)
    {
        var button = new Button { X = x, Y = y, Width = width, Height = height, Text = text };
        button.Visual.Name = text;
        button.Visual.HeightUnits = DimensionUnitType.Absolute;
        button.Visual.Height = height;
        if (button.Visual is ButtonVisual styled)
        {
            styled.ForegroundColor = Ink;
            theme.Style(styled, text is "PLAY ON STEAM" or "CREATE LOBBY" or "READY" or "CONNECT" or "i" or "s"
                ? PixelUiTheme.Primary : PixelUiTheme.Button);
        }
        string cue = text switch
        {
            "BACK" or "MENU" or "QUIT" => "ui-back",
            "READY" or "CONNECT" => "ui-ready",
            _ => "ui-confirm"
        };
        button.Click += (_, _) =>
        {
            audio.Play(cue, .24f);
            click();
        };
        layer.Children.Add(button.Visual);
        if (layer == main)
            menuControls.Add(button);
        else if (layer == tools)
            toolControls.Add(button);
        else if (layer == replayBrowser)
            browserControls.Add(button);
        else if (layer == settings)
            settingsControls.Add(button);
        else if (layer == levelPicker)
            levelControls.Add(button);
        else if (layer == levelEditorPage)
            editorControls.Add(button);
        else if (layer == steamPanel)
            steamControls.Add(button);
        return button;
    }

    private NineSliceRuntime OverlayFrame(ContainerRuntime layer, int x, int y, int width, int height)
    {
        var frame = theme.Frame(x, y, width, height, new Color(70, 62, 97, 240));
        layer.Children.Add(frame);
        return frame;
    }

    private static void OverlayTitle(TextRuntime title)
    {
        PixelUiTheme.Font(title, "Silkscreen");
        title.FontScale = .75f;
    }

    private static void ButtonTint(Button button, Color color)
    {
        if (button.Visual is ButtonVisual visual && visual.BackgroundColor != color)
            visual.BackgroundColor = color;
    }

    // Direct UDP already uses Tab to cycle its editable fields.
    public bool HandleMenuKeyboard(HostInput input)
    {
        var controls = levelPicker.Visible ? levelControls : levelEditorPage.Visible ? editorControls : main.Visible ? menuControls : tools.Visible ? toolControls :
            replayBrowser.Visible ? browserControls : settings.Visible ? settingsControls : steamPanel.Visible ? steamControls : null;
        if (controls == null)
            return false;

        int focused = controls.FindIndex(control => control.IsFocused);
        if (input.Pressed(Keys.Tab))
        {
            int direction = input.Keyboard.IsKeyDown(Keys.LeftShift) || input.Keyboard.IsKeyDown(Keys.RightShift) ? -1 : 1;
            int index = focused < 0 && direction < 0 ? 0 : focused;
            for (int count = 0; count < controls.Count; count++)
            {
                index = (index + direction + controls.Count) % controls.Count;
                if (controls[index].IsEnabled && controls[index].IsVisible)
                {
                    if (index != focused)
                        audio.Play("ui-focus", .16f);
                    controls[index].IsFocused = true;
                    break;
                }
            }
        }
        if (focused >= 0 && controls[focused] is Button { IsEnabled: true } button && input.Pressed(Keys.Enter))
        {
            button.Visual.CallClick();
            return true;
        }
        return false;
    }

    private static string Safe(string text, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";
        return string.Create(Math.Min(max, text.Length), text, (span, source) =>
        {
            for (int i = 0; i < span.Length; i++)
                span[i] = source[i] is >= ' ' and <= '~' ? source[i] : '?';
        });
    }
}
