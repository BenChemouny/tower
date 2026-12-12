using System;
using System.Collections.Generic;
using Gum;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.App;
using Tower.Presentation;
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
    private readonly ContainerRuntime tools, replayBrowser, replayControls, movementLab, settings, quit;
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
    private readonly MenuNavigator menus = new();
    private readonly MenuArcher railArcher;
    private readonly ContainerRuntime rail;
    private readonly List<FrameworkElement> menuControls = new(), steamControls = new();
    private readonly List<FrameworkElement> toolControls = new(), browserControls = new();
    private readonly List<FrameworkElement> settingsControls = new(), quitControls = new(), udpControls = new();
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
        rail = Layer();
        rail.Width = CanvasWidth;
        railArcher = new MenuArcher(game.GraphicsDevice, rail);
        RailChrome();
        main = RailPage("MAIN MENU");
        tools = RailPage("TOOLS");
        replayBrowser = Page();
        settings = RailPage("SETTINGS");
        quit = RailPage("QUIT TOWER?");
        steamPanel = Page();
        udp = Page();
        CreateLevelScreens(game, flow);
        hud = Layer();
        hud.Width = CanvasWidth;

        CreateRailActions(game, flow);
        Label(settings, "Arena scaling", 288, 84, Mint);
        integerScaling = RailAction(settings, "INTEGER", 61, () => Scaling = ArenaScaling.Integer);
        aspectFitScaling = RailAction(settings, "ASPECT FIT", 90, () => Scaling = ArenaScaling.AspectFit);
        Label(settings, "Integer uses whole pixels where the window allows.", 288, 242, Muted);
        Label(settings, "Aspect Fit uses as much space as possible.", 288, 277, Muted);
        RailAction(settings, "BACK", 175, () => flow.OpenSubmenu(MainSubmenu.None));

        replayBrowserPanel = new ReplayBrowser(this, flow);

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
        Label(steamPanel, "Ready to choose archers", 415, 256, Muted);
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
        RegisterMenus(flow);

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
        arenaExit = Action(hud, "MENU", 12, 438, 88, () =>
        {
            if (flow.Session.InPlayground || flow.Session.Lab != null) LeaveTraining();
            else flow.ExitArena();
        }, height: 30);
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
        menus.Register(practice, playgroundActions, () => navigatingTools = false);
        menus.Register(movementLab, labActions, () => navigatingTools = false);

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

    public bool EditingJoinCode => steamPanel.Visible && joinCode.IsFocused;
    public void SubmitJoinCode(CoopLobby flow) => flow.JoinByCode(joinCode.Text);

    public void Layout(int width, int height, Rectangle? gameplay, bool touchControls)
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
        arenaExit.Y = practiceToggle.Y = touchControls ? 40 : 438;
        diagnostics.X = CanvasWidth - PanelWidth;
        spawn.X = gameplay.HasValue ? SideWidth * 2 : 0;
        diagnosticsToggle.X = gameplay.HasValue ? RightPanel + 60 : CanvasWidth - 54;
        spawnToggle.X = RightPanel + 14;
        diagnosticsToggle.Y = spawnToggle.Y = touchControls ? 40 : gameplay.HasValue ? 428 : 10;
    }

    public void Update(GameTime gameTime, bool active)
    {
        if (movementLab.Visible) movementLabPanel.Animate(gameTime.ElapsedGameTime.TotalSeconds);
        if (rail.Visible)
            railArcher.Update(gameTime.ElapsedGameTime.TotalSeconds);
        menus.Update(gameTime.ElapsedGameTime.TotalSeconds, rail.Visible);
        if (levelPicker.Visible) AnimatePicker(gameTime.ElapsedGameTime.TotalSeconds);
        UpdatePortrait(gameTime.ElapsedGameTime);
        if (!PartyPickerVisible || party is { Host: true, Prepared: false }) gum.Update(gameTime);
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
        railArcher.Dispose();
        foreach (var texture in pickerTextures) texture.Dispose();
        theme.Dispose();
        foreach (var texture in loadoutTextures)
            texture.Dispose();
        workbench.Dispose();
        levelPreview.Dispose();
    }
}
