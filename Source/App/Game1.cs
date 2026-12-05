using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Tower.Input;
using Tower.Presentation;
using Tower.Session.Steam;
using Tower.Simulation;
using Tower.UI;

namespace Tower.App;

public sealed class Game1 : Game
{
    private static readonly Color ClearColor = new(17, 16, 30);
    private const float InGameUiOpacity = .7f;
    private RenderTarget2D arenaTarget;
    private RenderTarget2D inGameUiTarget;
    private SpriteBatch arenaComposite;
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

    internal void OpenSolo() => ui.OpenLevelPicker(level => lobby.OpenPractice(level: level), solo: true);
    internal void OpenPlayground() => ui.OpenLevelPicker(level => lobby.OpenPractice(playground: true, level), includeStudies: true);
    internal void ChooseLobby(bool steamLobby) => ui.OpenLevelPicker(level => lobby.OpenLobby(steamLobby, level));
    protected override void Draw(GameTime gameTime)
    {
        var backBuffer = GraphicsDevice.PresentationParameters;
        int width = backBuffer.BackBufferWidth;
        int height = backBuffer.BackBufferHeight;
        if (width <= 0 || height <= 0)
            return;

        bool inArena = !ui.LevelScreenActive && (lobby.Session.Playing || lobby.Session.InPractice);
        Rectangle layout = ArenaLayout.Fit(width, height, ui.EditingLevel ? ArenaScaling.AspectFit : ui.Scaling);
        ui.Layout(width, height, inArena || ui.EditingLevel ? layout : null);
        ui.PrepareLevelPreview(arenaView);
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
            var arenaBounds = ui.EditingLevel ? ui.EditorBounds : ArenaLayout.Arena(layout, ui.UsesToolDock);
            if (inArena && lobby.InspectLighting)
            {
                int zoom = Math.Min(arenaBounds.Width / CoopWorld.Width, arenaBounds.Height / CoopWorld.Height);
                if (zoom >= 1)
                    arenaBounds = new Rectangle(arenaBounds.Center.X - CoopWorld.Width * zoom / 2,
                        arenaBounds.Center.Y - CoopWorld.Height * zoom / 2, CoopWorld.Width * zoom, CoopWorld.Height * zoom);
            }
            arenaComposite.Draw(inArena ? arenaTarget : ui.LevelPreview, arenaBounds, Color.White);
            if (inArena)
                arenaComposite.Draw(inGameUiTarget, Vector2.Zero, Color.White * InGameUiOpacity);
            arenaComposite.End();
        }
        if (!inArena)
            ui.Draw();
        base.Draw(gameTime);
    }

    protected override void Update(GameTime gameTime)
    {
        steam.Pump();
        if (steam.TakeInvite() is > 0 and var invite)
        {
            ui.CancelLevelPicker();
            lobby.JoinSteamInvite(invite);
        }

        bool active = IsActive;
        var keyboard = active ? Keyboard.GetState() : default;
        var input = new HostInput(keyboard, previousKeyboard,
            active ? GamePad.GetState(PlayerIndex.One) : default, active);
        previousKeyboard = keyboard;
        if (input.Pressed(Keys.Escape) && !ui.EditingLevel && !ui.HandleLoadoutEscape())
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
        int width = GraphicsDevice.PresentationParameters.BackBufferWidth;
        int height = GraphicsDevice.PresentationParameters.BackBufferHeight;
        bool useArenaLayout = ui.EditingLevel || !ui.LevelScreenActive && (lobby.Session.Playing || lobby.Session.InPractice);
        ui.Layout(width, height, useArenaLayout ? ArenaLayout.Fit(width, height, ui.EditingLevel ? ArenaScaling.AspectFit : ui.Scaling) : null);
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
        arenaComposite?.Dispose();
        base.UnloadContent();
    }
}
