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

public sealed class Game1 : Game
{
    private static readonly Color ClearColor = new(17, 16, 30);
    private const float InGameUiOpacity = .7f;
    private RenderTarget2D arenaTarget, pickerFrame, hallFrame;
    private double pickerHandoff;
    private MatchLoadout enteringParty;
    private CoopWorld entranceWorld;
    private double entranceTime;
    private const double GateSeconds = .50, BlackSeconds = .35, FadeSeconds = 1.40;

    private RenderTarget2D inGameUiTarget;
    private SpriteBatch arenaComposite;
    private readonly TouchControls touch = new();
#if TOWER_WEB
    private bool touchEnabled;
#else
    private readonly bool touchEnabled = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() ||
        Environment.GetEnvironmentVariable("TOWER_TOUCH_CONTROLS") == "1";
#endif
    private TouchHud touchHud;
    private bool TouchArena => touchEnabled && IsActive && !steam.OverlayActive && enteringParty == null &&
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
    private KeyboardState previousKeyboard;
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
        Window.TextInput += OnTextInput;
    }

    private void ReleaseRenderTargets(object sender, EventArgs args)
    {
        pickerFrame?.Dispose();
        pickerFrame = null;
        hallFrame?.Dispose();
        hallFrame = null;
        ui?.ResetLevelPreview();
        arenaTarget?.Dispose();
        arenaTarget = null;
        inGameUiTarget?.Dispose();
        inGameUiTarget = null;
    }

    private void OnTextInput(object sender, TextInputEventArgs input)
    {
        if (!ui.LevelScreenActive)
            lobby.Text(input.Character);
    }

    internal void ToggleEditorFullscreen()
    {
        graphics.HardwareModeSwitch = false;
        graphics.ToggleFullScreen();
    }

    internal void OpenSolo() => ui.OpenLocalParty();
    internal void OpenPlayground() => ui.OpenLevelPicker(level => lobby.OpenPractice(playground: true, level), use: TowerUi.PickerUse.Playground);
    internal void ChooseLobby(bool steamLobby) => lobby.OpenLobby(steamLobby);
    protected override void Draw(GameTime gameTime)
    {
        var backBuffer = GraphicsDevice.PresentationParameters;
        int width = backBuffer.BackBufferWidth;
        int height = backBuffer.BackBufferHeight;
        if (width <= 0 || height <= 0)
            return;

        if (enteringParty != null)
        {
            DrawEntrance(width, height);
            base.Draw(gameTime);
            return;
        }
        bool inArena = !ui.LevelScreenActive && (lobby.Session.Playing || lobby.Session.InPractice);
        Rectangle layout = ArenaLayout.Fit(width, height, ui.EditingLevel ? ArenaScaling.AspectFit : ui.Scaling);
        ui.Layout(width, height, inArena || ui.EditingLevel ? layout : null, TouchArena);
        ui.PrepareLevelPreview(arenaView, gameTime.TotalGameTime);
        if (inArena)
        {
            arenaTarget ??= new RenderTarget2D(GraphicsDevice, CoopWorld.Width, CoopWorld.Height);
            GraphicsDevice.SetRenderTarget(arenaTarget);
            GraphicsDevice.Viewport = new Viewport(0, 0, CoopWorld.Width, CoopWorld.Height);
            GraphicsDevice.Clear(ClearColor);
            var shake = lobby.ArenaShake;
            lobby.Render(Matrix.CreateTranslation(shake.X, shake.Y, 0));

            if (inGameUiTarget == null || inGameUiTarget.Width != width || inGameUiTarget.Height != height)
            {
                inGameUiTarget?.Dispose();
                inGameUiTarget = new RenderTarget2D(GraphicsDevice, width, height, false,
                    SurfaceFormat.Color, DepthFormat.Depth24Stencil8);
            }
            GraphicsDevice.SetRenderTarget(inGameUiTarget);
            GraphicsDevice.Viewport = new Viewport(0, 0, width, height);
            GraphicsDevice.Clear(Color.Transparent);
            ui.Draw();
            GraphicsDevice.SetRenderTarget(null);
        }
        GraphicsDevice.Viewport = new Viewport(0, 0, width, height);
        GraphicsDevice.Clear(ui.EditingLevel ? new Color(20, 24, 29) : ClearColor);
        if (inArena || ui.EditingLevel)
        {
            arenaComposite.Begin(samplerState: SamplerState.PointClamp);
            var arenaBounds = ui.EditingLevel ? ui.EditorBounds :
                lobby.Session.InPlayground || lobby.Session.Lab != null ? ui.TrainingBounds(layout) : ArenaLayout.Arena(layout, ui.UsesToolDock);
            arenaComposite.Draw(inArena ? arenaTarget : ui.LevelPreview, arenaBounds, Color.White);
            if (inArena)
                arenaComposite.Draw(inGameUiTarget, Vector2.Zero, Color.White * (ui.TrainingDock ? 1f : InGameUiOpacity));
            arenaComposite.End();
        }
        if (TouchArena)
        {
            touchHud ??= new TouchHud(GraphicsDevice);
            touchHud.Draw(arenaComposite, touch, TouchBounds(width, height));
        }
        if (!inArena && (ui.PartyPickerVisible || ui.PartyHallVisible))
        {
            ref var frame = ref (ui.PartyPickerVisible ? ref pickerFrame : ref hallFrame);
            if (frame == null || frame.Width != width || frame.Height != height)
            {
                frame?.Dispose();
                frame = new RenderTarget2D(GraphicsDevice, width, height, false, SurfaceFormat.Color, DepthFormat.Depth24Stencil8);
            }
            GraphicsDevice.SetRenderTarget(frame);
            GraphicsDevice.Clear(ClearColor);
            ui.Draw();
            GraphicsDevice.SetRenderTarget(null);
            GraphicsDevice.Clear(ClearColor);
            arenaComposite.Begin(samplerState: SamplerState.PointClamp);
            arenaComposite.Draw(frame, new Rectangle(0, 0, width, height), Color.White);
            if (ui.PartyPickerVisible && pickerHandoff < .24 && hallFrame != null)
                DrawLeaves(hallFrame, width, height, pickerHandoff / .24);
            arenaComposite.End();
        }
        else if (!inArena) ui.Draw();
        base.Draw(gameTime);
    }

    private void DrawLeaves(Texture2D source, int width, int height, double t)
    {
        int dx = (int)Math.Round(Math.Round(216 * t * t * (3 - 2 * t)) * width / 432.0);
        int half = source.Width / 2;
        int middle = width / 2;
        arenaComposite.Draw(source, new Rectangle(-dx, 0, middle, height), new Rectangle(0, 0, half, source.Height), Color.White);
        arenaComposite.Draw(source, new Rectangle(middle + dx, 0, width - middle, height),
            new Rectangle(half, 0, source.Width - half, source.Height), Color.White);
    }

    private void DrawEntrance(int width, int height)
    {
        var bounds = ArenaLayout.Fit(width, height, ui.Scaling);
        GraphicsDevice.Clear(Color.Black);
        if (entranceTime < GateSeconds && pickerFrame != null)
        {
            arenaComposite.Begin(samplerState: SamplerState.PointClamp);
            DrawLeaves(pickerFrame, width, height, entranceTime / GateSeconds);
            arenaComposite.End();
        }
        else if (entranceTime >= GateSeconds + BlackSeconds)
        {
            arenaTarget ??= new RenderTarget2D(GraphicsDevice, CoopWorld.Width, CoopWorld.Height);
            GraphicsDevice.SetRenderTarget(arenaTarget);
            GraphicsDevice.Clear(ClearColor);
            lobby.DrawEntrance(entranceWorld, enteringParty);
            GraphicsDevice.SetRenderTarget(null);
            GraphicsDevice.Clear(Color.Black);
            float t = Math.Clamp((float)((entranceTime - GateSeconds - BlackSeconds) / FadeSeconds), 0, 1);
            arenaComposite.Begin(samplerState: SamplerState.PointClamp);
            arenaComposite.Draw(arenaTarget, ArenaLayout.Arena(bounds, false), Color.White * (t * t * (3 - 2 * t)));
            arenaComposite.End();
        }
    }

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
            ui.CancelLevelPicker();
            lobby.JoinSteamInvite(invite);
        }

#if TOWER_WEB
        touchEnabled = Tower.Web.BrowserInput.ShowTouchControls();
#endif
        bool active = IsActive;
        var keyboard = active ? Keyboard.GetState() : default;
        var input = new HostInput(keyboard, previousKeyboard,
            active ? GamePad.GetState(PlayerIndex.One) : default, active);
        previousKeyboard = keyboard;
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
        if (input.Pressed(Keys.Escape) && !ui.EditingLevel && !ui.HandleMenuBack())
        {
            if (ui.EditorPlaytest)
                lobby.ExitArena();
            else
            {
                Exit();
                return;
            }
        }

        bool selectingOnline = lobby.Session.Match.SelectingLoadout;
        lobby.EditingJoinCode = ui.EditingJoinCode;
        if (!steam.OverlayActive && (ui.HandleMenuKeyboard(input) || ui.LevelScreenActive))
            lobby.EditingJoinCode = false;
        else if (!ui.LevelScreenActive)
            lobby.Update(input);
        if (selectingOnline && ui.LevelScreenActive && lobby.Session.Match.SelectingLoadout)
            lobby.Session.Update(0);
        base.Update(gameTime);
        if (lobby.EditingJoinCode && input.Pressed(Keys.Enter))
            ui.SubmitJoinCode(lobby);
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
        ui.Update(gameTime, active && !steam.OverlayActive);

        // Pacing changes when ticks are scheduled, never the simulation step.
        TargetElapsedTime = TimeSpan.FromSeconds(1.0 / 60 + lobby.FramePacingSeconds);
    }

    protected override void UnloadContent()
    {
        Window.TextInput -= OnTextInput;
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
