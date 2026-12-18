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
    private readonly ContainerRuntime main, hud, diagnostics, practice, spawn;
    private readonly ContainerRuntime tools, replayBrowser, replayControls, movementLab, settings;
    private readonly OnlineMenus online;
    private readonly TextRuntime hudTitle, hudStatus, rightHudTitle, rightHudStatus, diagText;
    private readonly NineSliceRuntime diagnosticsFrame;
    private readonly Button arenaExit, practiceToggle;
    private readonly ContainerRuntime dockHud, liveHud;
    private readonly TextRuntime liveStatus, livePeers;
    private readonly NineSliceRuntime livePeerFrame;
    private readonly MenuNavigator menus = new();
    private readonly MenuArcher railArcher;
    private readonly ContainerRuntime rail;
    private readonly List<FrameworkElement> menuControls = new();
    private readonly List<FrameworkElement> toolControls = new(), browserControls = new();
    private readonly List<FrameworkElement> settingsControls = new();
    private readonly Button integerScaling, aspectFitScaling;
    private readonly ContainerRuntime scalingTick;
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
        glass = new CrownCanvas(game.GraphicsDevice);
        canvas.Width = CanvasWidth;
        canvas.Height = Height;
        gum.Root.Children.Add(canvas);
        rail = Layer();
        rail.Width = CanvasWidth;
        railArcher = new MenuArcher(game.GraphicsDevice, rail);
        RailChrome();
        main = RailPage("MAIN MENU");
        tools = RailPage("TOOLS");
        replayBrowser = Layer();
        settings = RailPage("SETTINGS");
        CreateLevelScreens(game, flow);
        online = new OnlineMenus(this, flow);
        hud = Layer();
        hud.Width = CanvasWidth;

        CreateRailActions(game, flow);
        Label(settings, "Arena scaling", 288, 84, Mint);
        integerScaling = RailAction(settings, "INTEGER", 61, () => Scaling = ArenaScaling.Integer);
        aspectFitScaling = RailAction(settings, "ASPECT FIT", 90, () => Scaling = ArenaScaling.AspectFit);
        scalingTick = new ContainerRuntime { X = 794, Width = 24, Height = 24, HasEvents = false };
        settings.Children.Add(scalingTick);
        Rect(scalingTick, 0, 0, 24, 24, Mint);
        Rect(scalingTick, 4, 4, 16, 16, CrownCanvas.Dark);
        Rect(scalingTick, 8, 8, 8, 8, Mint);
        RailAction(settings, "CONTROLS", 119, () => OpenControls(0));
        RailAction(settings, "BACK", 175, () => flow.OpenSubmenu(MainSubmenu.None));

        replayBrowserPanel = new ReplayBrowser(this, flow);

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
            if (InTutorial) OpenPause(0);
            else if (flow.Session.InPlayground || flow.Session.Lab != null) LeaveTraining();
            else if (flow.Party != null) OpenPause(0);
            else flow.ExitArena();
        }, height: 30);
        tutorialNext = Action(hud, "Next lesson", 676, 436, 166, ContinueTutorial, height: 32);
        ButtonTint(tutorialNext, PixelUiTheme.Primary);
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
        OverlayFrame(spawn, 436, 66, 178, 62);
        spawnArcher = Action(spawn, "Archer", 444, 74, 50, () => flow.Session.RequestSpawn(CoopInput.SpawnArcher), 46);
        spawnFlyingEye = Action(spawn, "Flying Eye", 500, 74, 50, () => flow.Session.RequestSpawn(CoopInput.SpawnFlyingEye), 46);
        spawnBellEye = Action(spawn, "Bell Eye", 556, 74, 50, () => flow.Session.RequestSpawn(CoopInput.SpawnBellEye), 46);
        Icon(spawnArcher, Symbol.Archer, 32);
        Icon(spawnFlyingEye, Symbol.Eye, 32);
        Icon(spawnBellEye, Symbol.Bell, 32);
        spawnToggle = Action(canvas, "Spawn", 542, 10, 38, ToggleSpawn, height: 32);
        Icon(spawnToggle, Symbol.Eye);
        CreateResults(flow);
        Refresh(flow);
    }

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
        arenaExit.X = runWorld != null ? 714 : 12;
        if (runWorld != null && !touchControls) arenaExit.Y = 432;
        diagnostics.X = CanvasWidth - PanelWidth;
        spawn.X = gameplay.HasValue ? SideWidth * 2 : 0;
        spawnToggle.X = RightPanel + 14;
        spawnToggle.Y = touchControls ? 40 : runWorld != null ? 432 : gameplay.HasValue ? 428 : 10;
    }

    public void Update(GameTime gameTime, bool active)
    {
        if (replayBrowser.Visible) replayBrowserPanel.Animate(gameTime.ElapsedGameTime.TotalSeconds);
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
        glass.Dispose();
        foreach (var texture in loadoutTextures)
            texture.Dispose();
        workbench.Dispose();
        levelPreview.Dispose();
    }
}
