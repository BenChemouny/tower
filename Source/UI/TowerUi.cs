using System;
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

internal sealed class TowerUi
{
    private const int Width = 640, Height = 480;
    private const int GameplayWidth = ArenaLayout.Width * 2;
    private const int SideWidth = ArenaLayout.SideWidth * 2;
    private const int RightPanel = GameplayWidth - SideWidth;
    private static readonly Color Ink = new(244, 239, 252);
    private static readonly Color Muted = new(188, 180, 210);
    private static readonly Color Mint = new(119, 228, 196);
    private static readonly Color Amber = new(255, 195, 127);

    private readonly PixelUiTheme theme;
    private readonly GumService gum = GumService.Default;
    private readonly ContainerRuntime canvas = new();
    private readonly ContainerRuntime main, steamPanel, udp, hud, diagnostics, practice, spawn;
    private readonly ContainerRuntime tools, replayBrowser, replayControls, settings;
    private readonly TextRuntime steamStatus, steamMembers, steamCode, steamFriend, udpStatus, steamInitDetail;
    private readonly TextRuntime hudTitle, hudStatus, rightHudTitle, rightHudStatus, diagText, practiceText;
    private readonly NineSliceRuntime diagnosticsFrame;
    private readonly Button host, invite, inviteFriend, ready, join, friendPrev, friendNext;
    private readonly Button udpSlot, udpPort, udpPeer, udpConnect, udpLatency, udpDelay, udpPrediction, udpSmoothing, udpMode;
    private readonly TextBox joinCode;
    private readonly List<FrameworkElement> menuControls = new(), steamControls = new();
    private readonly List<FrameworkElement> toolControls = new(), browserControls = new();
    private readonly List<FrameworkElement> settingsControls = new();
    private readonly Button integerScaling, aspectFitScaling, diagnosticsToggle;
    public ArenaScaling Scaling { get; private set; }
    private readonly TextRuntime replaySelection, replayBrowserStatus, replayPlaybackStatus;
    private readonly Button previousReplay, nextReplay, playReplay, pauseReplay, stepReplay;
    private readonly Button replayDisplay, previousFrame;
    private readonly Button replaySpeed;
    private readonly TextRuntime replayInput;
    private readonly Slider replayTimeline;
    private string[] replays = Array.Empty<string>();
    private int replayIndex;
    private string replayListError, replayOpenError;
    private readonly Button spawnToggle, spawnArcher, spawnFlyer, spawnFlying3;
    private bool showDiagnostics, showSpawn;
    private bool showPractice = true;
    private CoopWorld lastPracticeWorld;
    private CoopInput lastPracticeEdge;
    private readonly Button displayMode, pausePractice, stepPractice, startRecording, stopRecording;
    private readonly TextRuntime playgroundPose, replayStatus;
    private readonly TextRuntime forecastValue, delayValue, delayTiming;
    private readonly Button earlier, later, lessDelay, moreDelay;

    public TowerUi(Game1 game, CoopLobby flow)
    {
        gum.Initialize(game);
        RenderingLibrary.Graphics.Renderer.TextureFilter = TextureFilter.Point;
        theme = new PixelUiTheme(game.GraphicsDevice);
        canvas.Width = Width;
        canvas.Height = Height;
        gum.Root.Children.Add(canvas);
        main = Page();
        tools = Page();
        replayBrowser = Page();
        settings = Page();
        steamPanel = Page();
        udp = Page();
        hud = Layer();
        hud.Width = GameplayWidth;

        main.Children.Add(theme.Frame(44, 56, 552, 362, new Color(55, 50, 78), recessed: true));
        PixelUiTheme.Font(Label(main, "TOWER", 72, 86), "SilkscreenTitle");
        Label(main, "ARCHERY CO-OP", 72, 158, Mint);
        Label(main, "Invite a friend or warm up in the arena.", 72, 190, Muted);
        Action(main, "PLAY ON STEAM", 72, 237, 238, () => flow.OpenLobby(true));
        Action(main, "SOLO PRACTICE", 328, 237, 238, game.OpenSolo);
        Action(main, "DIRECT UDP", 72, 296, 238, () => flow.OpenLobby(false));
        Action(main, "QUIT", 328, 296, 238, game.Exit);
        Action(main, "TOOLS", 72, 348, 238, () => flow.OpenSubmenu(MainSubmenu.Tools));
        Action(main, "SETTINGS", 328, 348, 238, () => flow.OpenSubmenu(MainSubmenu.Settings));
        Rect(main, 72, 394, 494, 1, new Color(84, 74, 111));
        Label(main, "Tab to focus   /   Enter to select   /   F3 Diagnostics", 72, 397, Muted);

        Header(tools, "TOOLS", "Practice and replay");
        Action(tools, "DEBUG PLAYGROUND", 36, 126, 268, game.OpenPlayground);
        Action(tools, "PLAY REPLAY", 36, 176, 268, () => BrowseReplays(flow));
        Action(tools, "BACK", 36, 418, 100, flow.ReturnToMenu);

        Header(settings, "SETTINGS", "Arena scaling");
        integerScaling = Action(settings, "INTEGER", 36, 124, 268, () => Scaling = ArenaScaling.Integer);
        aspectFitScaling = Action(settings, "ASPECT FIT", 36, 182, 268, () => Scaling = ArenaScaling.AspectFit);
        Label(settings, "Integer uses whole pixels where the window allows.", 36, 243, Muted);
        Label(settings, "Aspect Fit uses as much space as possible.", 36, 270, Muted);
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

        OverlayFrame(hud, 0, 0, SideWidth, Height);
        OverlayFrame(hud, RightPanel, 0, SideWidth, Height);
        hudTitle = Label(hud, "", 9, 15, Mint);
        hudStatus = Label(hud, "", 9, 65);
        rightHudTitle = Label(hud, "", RightPanel + 9, 15, Mint);
        rightHudStatus = Label(hud, "", RightPanel + 9, 65);
        Action(hud, "MENU", 12, 438, 88, flow.ExitArena, height: 30);

        replayControls = Layer();
        OverlayFrame(replayControls, 164, 316, 460, 152);
        replayInput = Label(replayControls, "", 174, 322, Mint);
        replayPlaybackStatus = Label(replayControls, "", 174, 372, Amber);
        replaySpeed = Action(replayControls, "", 500, 367, 114, flow.CycleReplaySpeed, height: 25);
        previousFrame = Action(replayControls, "<", 174, 397, 30,
            () => flow.SeekReplay(flow.ReplayFrame - 1), height: 23);
        replayTimeline = new Slider
        {
            X = 214, Y = 397, Width = 400, Height = 23, Minimum = 0, SmallChange = 1,
            IsMoveToPointEnabled = true
        };
        replayTimeline.ValueChangedByUi += (_, _) => flow.SeekReplay((int)Math.Round(replayTimeline.Value));
        replayControls.Children.Add(replayTimeline.Visual);
        pauseReplay = Action(replayControls, "PAUSE", 174, 429, 80, flow.TogglePracticePause, height: 28);
        stepReplay = Action(replayControls, "STEP / .", 260, 429, 79, flow.RequestPracticeStep, height: 28);
        Action(replayControls, "RESTART / R", 345, 429, 105, flow.RestartReplay, height: 28);
        replayDisplay = Action(replayControls, "", 456, 429, 158, flow.CycleDisplay, height: 28);

        practice = Layer();
        OverlayFrame(practice, 306, 178, 318, 290);
        OverlayTitle(Label(practice, "DEBUG PLAYGROUND / F5", 316, 182, Mint));
        practiceText = Label(practice, "", 316, 208);
        playgroundPose = Label(practice, "", 316, 308, Mint);
        Label(practice, "Cyan body / red hit / green pickup", 316, 349, Muted);
        displayMode = Action(practice, "", 316, 373, 144, flow.CycleDisplay, height: 26);
        pausePractice = Action(practice, "", 466, 373, 72, flow.TogglePracticePause, height: 26);
        stepPractice = Action(practice, "STEP / .", 544, 373, 70, flow.RequestPracticeStep, height: 26);
        startRecording = Action(practice, "START REC", 316, 404, 144, flow.TogglePracticeRecording, height: 26);
        stopRecording = Action(practice, "END REC", 466, 404, 148, flow.TogglePracticeRecording, height: 26);
        replayStatus = Label(practice, "", 316, 436, Amber);

        OverlayFrame(practice, 14, 306, 271, 124);
        OverlayTitle(Label(practice, "PLAYGROUND SETTINGS", 24, 310, Mint));
        earlier = Action(practice, "-", 24, 335, 28, () => flow.Playground.AdjustForecast(-1), height: 22);
        later = Action(practice, "+", 247, 335, 28, () => flow.Playground.AdjustForecast(1), height: 22);
        forecastValue = Label(practice, "", 59, 336, new Color(220, 174, 255));
        Label(practice, "Purple boxes / hold input", 59, 357, Muted);
        lessDelay = Action(practice, "-", 24, 378, 28, () => flow.Playground.AdjustDelay(-1), height: 22);
        moreDelay = Action(practice, "+", 247, 378, 28, () => flow.Playground.AdjustDelay(1), height: 22);
        delayValue = Label(practice, "", 59, 379);
        delayTiming = Label(practice, "", 24, 404, Muted);

        diagnostics = Layer();
        diagnosticsFrame = OverlayFrame(diagnostics, 306, 70, 318, 96);
        OverlayTitle(Label(diagnostics, "ROLLBACK DIAGNOSTICS", 316, 75, Mint));
        diagText = Label(diagnostics, "", 316, 99);
        diagText.Width = 298;
        diagText.WidthUnits = DimensionUnitType.Absolute;
        spawn = Layer();
        OverlayFrame(spawn, 398, 70, 226, 139);
        OverlayTitle(Label(spawn, "SPAWN", 410, 74, Mint));
        spawnArcher = Action(spawn, "ARCHER", 410, 99, 202, () => flow.RequestSpawn(CoopInput.SpawnArcher), height: 29);
        spawnFlyer = Action(spawn, "FLYER", 410, 134, 202, () => flow.RequestSpawn(CoopInput.SpawnFlyer), height: 29);
        spawnFlying3 = Action(spawn, "FLYING3", 410, 169, 202, () => flow.RequestSpawn(CoopInput.SpawnFlying3), height: 29);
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
        bool inSolo = flow.InPractice;
        main.Visible = !inSolo && flow.MainMenu && flow.Submenu == MainSubmenu.None;
        tools.Visible = flow.MainMenu && flow.Submenu == MainSubmenu.Tools;
        settings.Visible = flow.MainMenu && flow.Submenu == MainSubmenu.Settings;
        if (settings.Visible)
        {
            integerScaling.Text = Scaling == ArenaScaling.Integer ? "INTEGER / ACTIVE" : "INTEGER";
            aspectFitScaling.Text = Scaling == ArenaScaling.AspectFit ? "ASPECT FIT / ACTIVE" : "ASPECT FIT";
        }
        replayBrowser.Visible = flow.MainMenu && flow.Submenu == MainSubmenu.Replays;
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
        steamPanel.Visible = !inSolo && !flow.MainMenu && !flow.Playing && flow.SteamMode;
        udp.Visible = !inSolo && !flow.MainMenu && !flow.Playing && !flow.SteamMode;
        hud.Visible = inSolo || flow.Playing;
        rightHudTitle.Text = "";
        rightHudStatus.Text = "";
        spawnToggle.IsVisible = hud.Visible && !flow.InReplay;
        if (!spawnToggle.IsVisible)
            showSpawn = false;
        spawn.Visible = showSpawn;
        if (showSpawn)
        {
            spawnArcher.IsEnabled = flow.CanSpawn(CoopInput.SpawnArcher);
            spawnFlyer.IsEnabled = flow.CanSpawn(CoopInput.SpawnFlyer);
            spawnFlying3.IsEnabled = flow.CanSpawn(CoopInput.SpawnFlying3);
        }
        diagnostics.Visible = showDiagnostics;
        practice.Visible = flow.InPlayground && showPractice && !showDiagnostics;
        replayControls.Visible = flow.InReplay;
        var steam = steamPanel.Visible || showDiagnostics ? flow.ReadSteamLobby() : default;
        if (steamPanel.Visible)
        {
            bool canJoin = steam.Online && !steam.Busy && !steam.InLobby && !flow.Connecting;
            host.IsEnabled = join.IsEnabled = joinCode.IsEnabled = canJoin;
            invite.IsEnabled = inviteFriend.IsEnabled = friendPrev.IsEnabled = friendNext.IsEnabled =
                steam.IsHost && !flow.Connecting;
            ready.IsEnabled = steam.InLobby && !flow.Connecting;
            ready.Text = steam.LocalReady ? "UNREADY" : "READY";
            ButtonTint(ready, steam.LocalReady ? PixelUiTheme.Ready : PixelUiTheme.Primary);
            steamMembers.Text = steam.InLobby
                ? $"You: {Safe(steam.LocalName, 18)} [{(steam.LocalReady ? "ready" : "waiting")}]    Peer: {Safe(steam.PeerName, 18)}"
                : "No active lobby";
            steamCode.Text = steam.InLobby
                ? $"Lobby ID: {steam.LobbyId}   /   Peer {(steam.PeerReady ? "ready" : "waiting")}"
                : "Join with a lobby ID or accept an invite in Steam.";
            steamFriend.Text = steam.IsHost ? $"Friend: {Safe(steam.SelectedFriendName, 20)}" : "";
            steamInitDetail.Text = Safe(steam.InitializationDetail, 75);
            steamStatus.Color = flow.Error == null && flow.Connecting ? Mint : Amber;
            steamStatus.Text = flow.Error ?? flow.ReadyStatus?.Replace("   |   ", "\n") ?? (flow.Connecting ? "Connecting to Steam peer..." : steam.Status);
        }
        if (udp.Visible)
        {
            udpSlot.Text = $"ARCHER {flow.Slot + 1}";
            udpPort.Text = $"UDP PORT   {flow.Port}{(flow.Field == 1 ? " |" : "")}";
            udpPeer.Text = $"PEER   {flow.Remote}{(flow.Field == 2 ? " |" : "")}";
            udpLatency.Text = flow.SimulatedLatency == 0
                ? "SIMULATED LATENCY   OFF" : $"SIMULATED LATENCY   +{flow.SimulatedLatency} ms OUTBOUND";
            udpDelay.Text = flow.ManualUdp ? $"INPUT DELAY   {flow.UdpInputDelay} TICKS" : "INPUT DELAY   AUTO";
            udpPrediction.Text = flow.ManualUdp ? $"ROLLBACK WINDOW   {flow.UdpPrediction} TICKS" : "ROLLBACK WINDOW   AUTO";
            udpMode.Text = flow.ManualUdp ? "MODE   MANUAL" : "MODE   AUTO PROFILE";
            udpConnect.Text = flow.ManualUdp ? "CONNECT" : flow.Connecting ? "READY LOCKED" : "READY";
            ButtonTint(udpConnect, flow.Connecting ? PixelUiTheme.Ready : PixelUiTheme.Primary);
            ButtonTint(udpSlot, flow.Field == 0 ? PixelUiTheme.Primary : PixelUiTheme.Button);
            ButtonTint(udpPort, flow.Field == 1 ? PixelUiTheme.Primary : PixelUiTheme.Button);
            ButtonTint(udpPeer, flow.Field == 2 ? PixelUiTheme.Primary : PixelUiTheme.Button);
            udpSmoothing.Text = $"CORRECTION SMOOTHING   {(flow.UdpCorrectionSmoothing ? "ON" : "OFF")}   /   F6";
            udpMode.IsEnabled = udpLatency.IsEnabled = !flow.Connecting;
            udpDelay.IsEnabled = udpPrediction.IsEnabled = flow.ManualUdp && !flow.Connecting;
            udpConnect.IsEnabled = udpSlot.IsEnabled = udpPort.IsEnabled = udpPeer.IsEnabled = !flow.Connecting;
            udpStatus.Color = flow.Error == null && flow.Connecting ? Mint : Amber;
            udpStatus.Text = flow.Error ?? flow.ReadyStatus?.Replace("   |   ", "\n") ?? (flow.Connecting ? "Connecting..." : "");
        }

        var n = flow.Network;
        var world = flow.World;
        if (flow.InReplay)
        {
            hudTitle.Text = "REPLAY";
            hudStatus.Text = $"Frame\n{flow.ReplayFrame}\n/ {flow.ReplayLength}";
            bool canAdvance = flow.ReplayError == null && flow.ReplayFrame < flow.ReplayLength;
            pauseReplay.Text = flow.PracticePaused ? "RESUME" : "PAUSE";
            pauseReplay.IsEnabled = canAdvance;
            stepReplay.IsEnabled = canAdvance && flow.PracticePaused;
            previousFrame.IsEnabled = flow.ReplayFrame > 0;
            replayTimeline.IsEnabled = flow.ReplayLength > 0;
            replayTimeline.Maximum = Math.Max(1, flow.ReplayLength);
            replayTimeline.Value = flow.ReplayFrame;
            replayDisplay.Text = DisplayLabel(flow.Display);
            replaySpeed.Text = $"SPEED {flow.ReplaySpeed:0.##}X";
            replayInput.Text = ReplayInputLabel(flow.ReplayFrame, flow.ReplayInput);
            replayPlaybackStatus.Text = flow.ReplayError ??
                (canAdvance ? flow.PracticePaused ? "Paused" : "Playing" : "Replay complete");
        }
        else if (inSolo)
        {
            var actor = world.Actors[0];
            hudTitle.Text = flow.InPlayground ? "DEBUG\nPLAYGROUND" : "SOLO\nPRACTICE";
            hudStatus.Text = $"Arrows {actor.Ammo}\n{SideStatus(actor)}\nHits {world.Stats.Hits}";
            rightHudTitle.Text = flow.PracticePaused ? "PAUSED" : "";
            rightHudStatus.Text = world.Seeking ? "R Reset" : "R Reset\nSeek off";
            if (practice.Visible)
            {
                if (!ReferenceEquals(lastPracticeWorld, world))
                {
                    lastPracticeWorld = world;
                    lastPracticeEdge = 0;
                }
                if (actor.Pressed != 0)
                    lastPracticeEdge = (CoopInput)actor.Pressed;
                int age = actor.Dash != 0 ? world.Tick - actor.DashStarted + 1 : 0;
                string move = actor.CatchStop > 0 ? "CATCH STOP" : actor.Slide != 0 ? "SLIDE" :
                    age > world.Tuning.DodgeTicks ? "STALL" : actor.Dash != 0 ? "DODGE" :
                    actor.Ledge != 0 ? "LEDGE" : actor.Boost > 0 ? "BOOST" : "FREE";
                practiceText.Text = $"Tick {world.Tick}  {move}   Dodge {age}   CD {actor.Cooldown}\n" +
                    $"VX {actor.Vx}  VY {actor.Vy}  Coyote {actor.Coyote}\n" +
                    $"Jump {actor.JumpBuffer}  Hold {actor.JumpHold}  Catch {actor.CatchStop}\n" +
                    $"Wings {actor.Wings}  Pad {actor.LastPad}  Miracle {actor.MiracleTick}\n" +
                    $"Last edge {Safe(lastPracticeEdge.ToString(), 24)}";
                playgroundPose.Text = $"Sim {actor.X / (float)CoopWorld.Scale:0.00}, {actor.Y / (float)CoopWorld.Scale:0.00}   " +
                    $"Draw {actor.X / CoopWorld.Scale}, {actor.Y / CoopWorld.Scale}\n" +
                    "Frame 0 (static) / white sim, pink pivot";
                displayMode.Text = DisplayLabel(flow.Display);
                pausePractice.Text = flow.PracticePaused ? "RESUME" : "PAUSE";
                stepPractice.IsEnabled = flow.PracticePaused;
                startRecording.IsEnabled = !flow.Recording;
                stopRecording.IsEnabled = flow.Recording;
                replayStatus.Text = flow.ReplayStatus;
                int frames = flow.Playground.ForecastFrames;
                int delay = flow.Playground.DelayTicks;
                earlier.IsEnabled = frames > 0;
                later.IsEnabled = frames < PlaygroundTools.MaxForecastFrames;
                lessDelay.IsEnabled = delay > 0;
                moreDelay.IsEnabled = delay < PlaygroundTools.MaxDelayTicks;
                forecastValue.Text = frames == 0 ? "Forecast off" : $"Forecast +{frames}f";
                delayValue.Text = $"Input delay {delay}t";
                delayTiming.Text = $"{delay * 1000.0 / 60:0}ms local / ~{delay * 2000.0 / 60:0}ms RTT";
            }
        }
        else if (flow.Playing)
        {
            var a = world.Actors[0];
            var b = world.Actors[1];
            hudTitle.Text = flow.Slot == 0 ? "P1 / YOU" : "P1";
            rightHudTitle.Text = flow.Slot == 1 ? "P2 / YOU" : "P2";
            hudStatus.Text = $"Arrows {a.Ammo}\n{SideStatus(a)}";
            rightHudStatus.Text = $"Arrows {b.Ammo}\n{SideStatus(b)}";
            if (!flow.SteamMode)
                rightHudStatus.Text += $"\n\nF6 Smooth\n{(flow.UdpCorrectionSmoothing ? "On" : "Off")}";
        }

        if (showDiagnostics)
        {
            string report = world != null && (flow.Playing || flow.Connecting)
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
            return "APPLIED INPUT / INITIAL STATE";
        if (input == 0)
            return "APPLIED INPUT / NONE";

        const CoopInput directions = CoopInput.Up | CoopInput.Down | CoopInput.Left | CoopInput.Right;
        var direction = input & directions;
        var actions = input & ~directions;
        return $"DIRECTION  {(direction == 0 ? "-" : direction)}\n" +
            $"ACTIONS    {(actions == 0 ? "-" : actions.ToString().Replace("SpawnArcher", "+Archer").Replace("SpawnFlyer", "+Flyer").Replace("SpawnFlying3", "+Flying3"))}";
    }

    private static string DisplayLabel(ArenaDisplay display) => display switch
    {
        ArenaDisplay.Overlay => "B: SPRITES + BOXES",
        ArenaDisplay.Hitboxes => "B: BOXES",
        _ => "B: SPRITES"
    };

    private static string SideStatus(CoopWorld.Actor actor) =>
        actor.Respawn != 0 ? "Respawn" : actor.Shield != 0 ? "Shield" : "Exposed";

    public void Layout(int width, int height, Rectangle? gameplay)
    {
        float zoom = gameplay is { } rect
            ? rect.Height / (float)Height
            : Math.Min(width / (float)Width, height / (float)Height);
        if (zoom <= 0)
            return;
        gum.Renderer.Camera.Zoom = zoom;
        canvas.Width = gameplay.HasValue ? GameplayWidth : Width;
        canvas.X = gameplay is { } layout ? layout.X / zoom : (width / zoom - Width) / 2;
        canvas.Y = gameplay is { } bounds ? bounds.Y / zoom : (height / zoom - Height) / 2;
        practice.X = replayControls.X = gameplay.HasValue ? SideWidth : 0;
        diagnostics.X = spawn.X = gameplay.HasValue ? GameplayWidth - Width : 0;
        diagnosticsToggle.X = gameplay.HasValue ? RightPanel + 60 : 586;
        spawnToggle.X = RightPanel + 14;
        diagnosticsToggle.Y = spawnToggle.Y = gameplay.HasValue ? 428 : 10;
    }

    public void Update(GameTime gameTime)
    {
        gum.Update(gameTime);
        theme.Update(gum.Cursor);

    }

    public void Draw() => gum.Draw();
    public void Close()
    {
        gum.Uninitialize();
        theme.Dispose();
    }

    private ContainerRuntime Layer()
    {
        var layer = new ContainerRuntime { Width = Width, Height = Height, HasEvents = false };
        canvas.Children.Add(layer);
        return layer;
    }

    private ContainerRuntime Page()
    {
        var page = Layer();
        page.Children.Add(theme.Frame(14, 14, 612, 452, new Color(74, 66, 99)));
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
        button.Click += (_, _) => click();
        layer.Children.Add(button.Visual);
        if (layer == main)
            menuControls.Add(button);
        else if (layer == tools)
            toolControls.Add(button);
        else if (layer == replayBrowser)
            browserControls.Add(button);
        else if (layer == settings)
            settingsControls.Add(button);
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
        var controls = main.Visible ? menuControls : tools.Visible ? toolControls :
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
                if (controls[index].IsEnabled)
                {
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
