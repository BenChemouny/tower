using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Tower.App;
using Tower.Input;
using Tower.Presentation;
using Tower.Session.Playback;
using Tower.Simulation;

namespace Tower.UI;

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
    private readonly ContainerRuntime tools, replayBrowser, replayControls, movementLab, settings;
    private readonly TextRuntime steamStatus, steamMembers, steamCode, steamFriend, udpStatus, steamInitDetail;
    private readonly TextRuntime hudTitle, hudStatus, rightHudTitle, rightHudStatus, diagText;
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
    public bool UsesToolDock => EditingLevel || practice.Visible || replayControls.Visible || movementLab.Visible;
    private readonly ReplayBrowser replayBrowserPanel;
    private readonly ReplayTimeline replayTimeline;
    private readonly Button spawnToggle, spawnArcher, spawnFlyingEye, spawnBellEye;
    private bool showDiagnostics, showSpawn;
    private bool showPractice = true;
    private readonly PlaygroundPanel playgroundPanel;
    private readonly MovementLabPanel movementLabPanel;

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
        Action(tools, "MOVEMENT LAB", 36, 126, 268, flow.OpenMovementLab);
        Action(tools, "DEBUG PLAYGROUND", 36, 176, 268, game.OpenPlayground);
        Action(tools, "PLAY REPLAY", 36, 226, 268, () => replayBrowserPanel.Open(flow));
        Action(tools, "LEVEL EDITOR", 36, 276, 268, OpenEditor);
        Action(tools, "BACK", 36, 418, 100, flow.ReturnToMenu);

        Header(settings, "SETTINGS", "Arena scaling");
        integerScaling = Action(settings, "INTEGER", 36, 124, 268, () => Scaling = ArenaScaling.Integer);
        aspectFitScaling = Action(settings, "ASPECT FIT", 36, 182, 268, () => Scaling = ArenaScaling.AspectFit);
        var integerScalingHelp = Label(settings, "Integer uses whole pixels where the window allows.", 36, 243, Muted);
        var aspectFitScalingHelp = Label(settings, "Aspect Fit uses as much space as possible.", 36, 270, Muted);
        Action(settings, "BACK", 36, 418, 100, flow.ReturnToMenu);

        replayBrowserPanel = new ReplayBrowser(this, flow);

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
        replayTimeline = new ReplayTimeline(this, flow);

        practice = Layer();
        practice.Width = CanvasWidth;
        playgroundPanel = new PlaygroundPanel(this, flow);

        movementLab = Layer();
        movementLab.Width = CanvasWidth;
        movementLabPanel = new MovementLabPanel(this, flow);

        diagnostics = Layer();
        diagnosticsFrame = OverlayFrame(diagnostics, 306, 70, 318, 96);
        OverlayTitle(Label(diagnostics, "ROLLBACK DIAGNOSTICS", 316, 75, Mint));
        diagText = Label(diagnostics, "", 316, 99);
        diagText.Width = 298;
        diagText.WidthUnits = DimensionUnitType.Absolute;
        spawn = Layer();
        OverlayFrame(spawn, 398, 70, 226, 139);
        OverlayTitle(Label(spawn, "SPAWN", 410, 74, Mint));
        spawnArcher = Action(spawn, "Archer", 410, 99, 202, () => flow.Session.RequestSpawn(CoopInput.SpawnArcher), height: 29);
        spawnFlyingEye = Action(spawn, "Flying Eye", 410, 134, 202, () => flow.Session.RequestSpawn(CoopInput.SpawnFlyingEye), height: 29);
        spawnBellEye = Action(spawn, "Bell Eye", 410, 169, 202, () => flow.Session.RequestSpawn(CoopInput.SpawnBellEye), height: 29);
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

    public void Refresh(CoopLobby flow)
    {
        if (editorPlaytest && !flow.Session.InPlayground)
        {
            editorPlaytest = false;
            workbench.Resume();
            InvalidateLevelPreview();
        }
        arenaExit.Text = editorPlaytest ? "EDITOR" : "MENU";
        RefreshOnlineLoadout(flow);
        bool inSolo = flow.Session.InPractice && !LevelScreenActive;
        loadoutPage.Visible = ShowingLoadout;
        levelPicker.Visible = levelChosen != null && !ShowingLoadout;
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
            replayBrowserPanel.Refresh();
        steamPanel.Visible = normal && !inSolo && !flow.MainMenu && !flow.Session.Playing && flow.SteamMode;
        udp.Visible = normal && !inSolo && !flow.MainMenu && !flow.Session.Playing && !flow.SteamMode;
        hud.Visible = normal && (inSolo || flow.Session.Playing);
        rightHudTitle.Text = "";
        rightHudStatus.Text = "";
        spawnToggle.IsVisible = hud.Visible && !flow.Session.InReplay && flow.Session.Lab == null;
        if (!spawnToggle.IsVisible)
            showSpawn = false;
        spawn.Visible = showSpawn;
        if (showSpawn)
        {
            spawnArcher.IsEnabled = flow.Session.CanSpawn(CoopInput.SpawnArcher);
            spawnFlyingEye.IsEnabled = flow.Session.CanSpawn(CoopInput.SpawnFlyingEye);
            spawnBellEye.IsEnabled = flow.Session.CanSpawn(CoopInput.SpawnBellEye);
        }
        diagnostics.Visible = normal && showDiagnostics;
        practice.Visible = normal && flow.Session.InPlayground && showPractice && !showDiagnostics;
        movementLab.Visible = normal && flow.Session.Lab != null;
        replayControls.Visible = normal && flow.Session.InReplay;
        dockHud.Visible = UsesToolDock;
        liveHud.Visible = !UsesToolDock;
        practiceToggle.IsVisible = normal && flow.Session.InPlayground;
        practiceToggle.Text = showPractice ? "HIDE TOOLS" : "SHOW TOOLS";
        var steam = steamPanel.Visible || showDiagnostics ? flow.ReadSteamLobby() : default;
        if (steamPanel.Visible)
            RefreshSteamLobby(flow, steam);
        if (udp.Visible)
            RefreshUdpLobby(flow);

        var n = flow.Network;
        var world = flow.Session.World;
        if (flow.Session.InReplay)
        {
            hudTitle.Text = "REPLAY";
            hudStatus.Text = $"Frame\n{flow.Session.ReplayFrame}\n/ {flow.Session.ReplayLength}";
            replayTimeline.Refresh(flow);
        }
        else if (inSolo)
        {
            var actor = world.Actors[0];
            if (movementLab.Visible)
            {
                hudTitle.Text = "MOVEMENT\nLAB";
                hudStatus.Text = "";
                movementLabPanel.Refresh(flow, world, actor);
            }
            else
            {
                hudTitle.Text = flow.Session.InPlayground ? "DEBUG\nPLAYGROUND" : "SOLO\nPRACTICE";
                hudStatus.Text = $"Arrows {actor.Ammo}\n{SideStatus(actor)}\nHits {world.Stats.Hits}" + WaveStatus(world);
                rightHudTitle.Text = flow.Session.PracticePaused ? "PAUSED" : "";
                rightHudStatus.Text = flow.Session.Seeking ? "R Reset" : "R Reset\nSeek off";
                if (practice.Visible)
                    playgroundPanel.Refresh(flow, world, actor);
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
        if (EditingLevel) workbench.Layout(width, height);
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
        const int columnWidth = (contentWidth - gap) / 2;
        const int second = left + columnWidth + gap;
        for (int i = 0; i < 4; i++)
            PlaceButton((Button)toolControls[i], i % 2 == 0 ? left : second, 128 + i / 2 * 54, columnWidth);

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
        UpdatePortrait(gameTime.ElapsedGameTime);
        gum.Update(gameTime);
        theme.Update(gum.Cursor);
        if (EditingLevel) workbench.Update(active);
        replayTimeline.UpdatePointer(active);
    }

    public void Draw()
    {
        if (EditingLevel) workbench.Draw();
        else gum.Draw();
    }
    public void Close()
    {
        gum.Uninitialize();
        theme.Dispose();
        foreach (var texture in loadoutTextures)
            texture.Dispose();
        workbench.Dispose();
        levelPreview.Dispose();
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
            X = x,
            Y = y,
            Width = width,
            Height = height,
            IsFilled = true,
            FillColor = color,
            StrokeWidth = 0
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
        if (EditingLevel) return workbench.KeyboardInput(input);
        if (ShowingLoadout)
            return HandleLoadoutInput(input);
        if (soloPicker && levelPicker.Visible && HandleSoloArenaPad(input))
            return true;
        var controls = levelPicker.Visible ? levelControls : main.Visible ? menuControls : tools.Visible ? toolControls :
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
