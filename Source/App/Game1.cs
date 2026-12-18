using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using Tower.Input;
using Tower.Presentation;
using Tower.Session.Steam;
using Tower.Session.Netcode;
using Tower.Session.Configuration;
using Tower.Simulation;
using Tower.UI;

namespace Tower.App;

public sealed partial class Game1 : Game
{
    private MatchLoadout enteringParty;
    private CoopWorld entranceWorld;
    private double entranceTime;
    private const double GateSeconds = .50, BlackSeconds = .35, FadeSeconds = 1.40;

    private readonly TouchControls touch = new();
#if TOWER_WEB
    private bool touchEnabled;
#else
    private readonly bool touchEnabled = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() ||
        Environment.GetEnvironmentVariable("TOWER_TOUCH_CONTROLS") == "1";
#endif
    private TouchHud touchHud;
    private bool TouchArena => touchEnabled && !ui.ControlMenuOpen && !ui.ShowingResults && IsActive && !steam.OverlayActive && enteringParty == null &&
        !ui.LevelScreenActive && !lobby.Session.InReplay && (lobby.Session.Playing || lobby.Session.InPractice);
    private Rectangle TouchBounds(int width, int height) => ui.TrainingDock
        ? ui.TrainingBounds(ArenaLayout.Fit(width, height, ui.Scaling))
        : new Rectangle(0, 0, width, height);

    private ArenaView arenaView;
    private readonly GraphicsDeviceManager graphics;
    private CoopLobby lobby;
    private SteamCoopLobby steam;
    private TowerUi ui;
    private GameAudio audio;

    private readonly ulong launchInvite;
    private readonly bool relayOnly;
    private readonly string recordingPath;

    public Game1(ulong launchInvite = 0, bool relayOnly = false, string recordingPath = null)
    {
        this.launchInvite = launchInvite;
        this.relayOnly = relayOnly;
        this.recordingPath = recordingPath;
        graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = ArenaLayout.Width * 3,
            PreferredBackBufferHeight = CoopWorld.Height * 3,
            GraphicsProfile = GraphicsProfile.HiDef,
            PreferredDepthStencilFormat = DepthFormat.Depth24Stencil8,
            SynchronizeWithVerticalRetrace = true
        };

        Window.Title = "Tower | Archery Arena";
        Window.AllowUserResizing = true;
        Content.RootDirectory = "Content";
        IsMouseVisible = true;
        IsFixedTimeStep = true;
        TargetElapsedTime = TimeSpan.FromSeconds(1.0 / 60);
    }

    protected override void Initialize()
    {
        base.Initialize();
        steam = new SteamCoopLobby(relayOnly);
        audio = new GameAudio();
        arenaView = new ArenaView(GraphicsDevice);
        lobby = new CoopLobby(arenaView, steam, recordingPath, audio);
        if (launchInvite != 0)
            lobby.QueueSteamInvite(launchInvite);
        ui = new TowerUi(this, lobby, audio);
        arenaComposite = new SpriteBatch(GraphicsDevice);
        GraphicsDevice.DeviceResetting += ReleaseRenderTargets;
    }

    internal void ToggleEditorFullscreen()
    {
        graphics.HardwareModeSwitch = false;
        graphics.ToggleFullScreen();
    }

    internal void OpenSolo() => ui.OpenLocalParty();
    internal void OpenPlayground() => ui.OpenLevelPicker(level => lobby.OpenPractice(playground: true, level), use: TowerUi.PickerUse.Playground);
    internal void ChooseLobby(bool steamLobby) => lobby.OpenLobby(steamLobby);

    private bool UpdateEntrance(GameTime time)
    {
        var party = lobby.Party;
        if (enteringParty != null && enteringParty != party) enteringParty = null;
        if (enteringParty == null)
        {
            if (party == null || !party.Committed || party.IntroFinished) return false;
            if (lobby.Session.Match.Active && !lobby.Session.Match.ReadyForEntrance) return false;
            enteringParty = party;
            entranceWorld = new CoopWorld(GameplayConfiguration.Current, arena: party.Level.Arena, playerCount: party.Count, peltastMask: party.PeltastMask, chakramMask: party.WeaponMask >> 4);
            entranceTime = 0;
            lobby.Session.SelectLevel(party.Level);
        }
        if (lobby.Session.Match.Active) lobby.Session.Update(0);
        if (lobby.Party != party)
        {
            enteringParty = null;
            ui.Refresh(lobby);
            return false;
        }
        entranceTime += time.ElapsedGameTime.TotalSeconds;
        if (entranceTime >= GateSeconds + BlackSeconds + FadeSeconds)
        {
            lobby.Controls.ClearFire();
            lobby.Controls.ConsumeHeld();
            party.FinishIntro();
            if (lobby.LocalParty == party) lobby.StartLocalParty(party);
            if (lobby.LocalParty == party || lobby.Session.Playing)
            {
                enteringParty = null;
                entranceWorld = null;
                ui.Refresh(lobby);
            }
        }
        return true;
    }

    protected override void Update(GameTime gameTime)
    {
        steam.Pump();
        if (steam.TakeInvite() is > 0 and var invite)
        {
            ui.CloseControlMenu();
            ui.CancelLevelPicker();
            lobby.JoinSteamInvite(invite);
        }

#if TOWER_WEB
        touchEnabled = Tower.Web.BrowserInput.ShowTouchControls();
#endif
        bool active = IsActive;
        var keyboard = active ? Keyboard.GetState() : default;
        var devices = lobby.Controls;
        Span<GamePadState> pads = stackalloc GamePadState[4];
        for (int i = 0; i < pads.Length; i++)
            pads[i] = GamePad.GetState((PlayerIndex)i, GamePadDeadZone.None);
        devices.Sample(keyboard, active && !steam.OverlayActive, pads);
        if (!ui.ControlMenuOpen && (lobby.Session.Lab != null || lobby.Session.InPlayground))
            devices.FollowTrainingDevice();
        var input = devices.MenuInput(lobby.Party != null && (ui.LevelScreenActive || ui.ShowingResults));
        if (TouchArena)
        {
            var backBuffer = GraphicsDevice.PresentationParameters;
            TouchPanel.DisplayWidth = backBuffer.BackBufferWidth;
            TouchPanel.DisplayHeight = backBuffer.BackBufferHeight;
            var area = TouchBounds(backBuffer.BackBufferWidth, backBuffer.BackBufferHeight);
            input = input with { Touch = touch.Read(TouchPanel.GetState(), area) };
        }
        else touch.Reset();
        if (UpdateEntrance(gameTime)) { base.Update(gameTime); return; }
        bool selectingOnline = lobby.Session.Match.SelectingLoadout;
        var buffer = GraphicsDevice.PresentationParameters;
        bool modal = ui.HandleControls(active && !steam.OverlayActive,
            ControlBounds(buffer.BackBufferWidth, buffer.BackBufferHeight));
        if (modal)
        {
            if (lobby.Session.Playing) lobby.UpdateOnlineMenu();
        }
        else if (input.Pressed(Keys.Escape) && !ui.EditingLevel)
        {
            if (!ui.HandleMenuBack() && ui.EditorPlaytest) lobby.ExitArena();
        }
        else if (ui.ShowingResults)
        {
            if (!steam.OverlayActive)
                ui.HandleMenuKeyboard(input);
            if (lobby.Session.Playing || lobby.Session.InPractice)
                lobby.Update(input);
        }
        else if ((steam.OverlayActive || !ui.HandleMenuKeyboard(input)) && !ui.LevelScreenActive)
            lobby.Update(input);
        else if (!ui.EditingLevel)
            devices.ConsumeHeld();
        if (selectingOnline && ui.LevelScreenActive && lobby.Session.Match.SelectingLoadout)
            lobby.Session.Update(0);
        base.Update(gameTime);
        if (modal || ui.ControlMenuOpen) input = default;
        if (!ui.LevelScreenActive && !lobby.Session.Playing && !lobby.Session.Connecting && input.Pressed(Keys.F2))
            OpenSolo();
        if (!ui.LevelScreenActive && !lobby.Session.Playing && !lobby.Session.Connecting && input.Pressed(Keys.F4))
            ChooseLobby(!lobby.MainMenu && !lobby.SteamMode);
        if (input.Pressed(Keys.F3))
            ui.ToggleDiagnostics();
        if (input.Pressed(Keys.F7) && !steam.OverlayActive)
            ui.ToggleSpawn();
        if (input.Pressed(Keys.F5))
            ui.TogglePractice();

        ui.Refresh(lobby);
        pickerHandoff = ui.PartyPickerVisible ? pickerHandoff + gameTime.ElapsedGameTime.TotalSeconds : 0;
        int width = GraphicsDevice.PresentationParameters.BackBufferWidth;
        int height = GraphicsDevice.PresentationParameters.BackBufferHeight;
        bool useArenaLayout = ui.EditingLevel || !ui.LevelScreenActive && (lobby.Session.Playing || lobby.Session.InPractice);
        ui.Layout(width, height, useArenaLayout ? ArenaLayout.Fit(width, height, ui.EditingLevel ? ArenaScaling.AspectFit : ui.Scaling) : null, TouchArena);
        if (!modal && !ui.ControlMenuOpen) ui.Update(gameTime, active && !steam.OverlayActive);

        // Pacing changes when ticks are scheduled, never the simulation step.
        TargetElapsedTime = TimeSpan.FromSeconds(1.0 / 60 + lobby.FramePacingSeconds);
    }

    protected override void UnloadContent()
    {
        ui?.Close();
        lobby?.Dispose();
        arenaView?.Dispose();
        audio?.Dispose();
        steam?.Dispose();
        GraphicsDevice.DeviceResetting -= ReleaseRenderTargets;
        ReleaseRenderTargets(this, EventArgs.Empty);
        touchHud?.Dispose();
        arenaComposite?.Dispose();
        base.UnloadContent();
    }
}
