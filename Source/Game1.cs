using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Tower;

public sealed class Game1 : Game
{
    private static readonly Color ClearColor = new(17, 16, 30);
    private RenderTarget2D arenaTarget;
    private SpriteBatch arenaComposite;
    private CoopLobby lobby;
    private SteamCoopLobby steam;
    private TowerUi ui;
    private KeyboardState previousKeyboard;
    private readonly ulong launchInvite;
    private readonly bool relayOnly;
    private readonly string recordingPath;

    public Game1(ulong launchInvite = 0, bool relayOnly = false, string recordingPath = null)
    {
        this.launchInvite = launchInvite;
        this.relayOnly = relayOnly;
        this.recordingPath = recordingPath;
        _ = new GraphicsDeviceManager(this)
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
        lobby = new CoopLobby(GraphicsDevice, steam, recordingPath);
        if (launchInvite != 0)
            lobby.QueueSteamInvite(launchInvite);
        ui = new TowerUi(this, lobby);
        arenaComposite = new SpriteBatch(GraphicsDevice);
        GraphicsDevice.DeviceResetting += ReleaseArenaTarget;
        Window.TextInput += OnTextInput;
    }

    private void ReleaseArenaTarget(object sender, EventArgs args)
    {
        arenaTarget?.Dispose();
        arenaTarget = null;
    }

    private void OnTextInput(object sender, TextInputEventArgs input) => lobby.Text(input.Character);

    internal void OpenSolo() => lobby.OpenPractice();
    internal void OpenPlayground() => lobby.OpenPractice(playground: true);
    protected override void Draw(GameTime gameTime)
    {
        var backBuffer = GraphicsDevice.PresentationParameters;
        int width = backBuffer.BackBufferWidth;
        int height = backBuffer.BackBufferHeight;
        if (width <= 0 || height <= 0)
            return;

        bool inArena = lobby.Playing || lobby.InPractice;
        Rectangle layout = ArenaLayout.Fit(width, height, ui.Scaling);
        if (inArena)
        {
            arenaTarget ??= new RenderTarget2D(GraphicsDevice, CoopWorld.Width, CoopWorld.Height);
            GraphicsDevice.SetRenderTarget(arenaTarget);
            GraphicsDevice.Viewport = new Viewport(0, 0, CoopWorld.Width, CoopWorld.Height);
            GraphicsDevice.Clear(ClearColor);
            lobby.Render(Matrix.Identity);
            GraphicsDevice.SetRenderTarget(null);
        }
        GraphicsDevice.Viewport = new Viewport(0, 0, width, height);
        GraphicsDevice.Clear(ClearColor);
        if (inArena)
        {
            arenaComposite.Begin(samplerState: SamplerState.PointClamp);
            arenaComposite.Draw(arenaTarget, ArenaLayout.Arena(layout), Color.White);
            arenaComposite.End();
        }
        ui.Layout(width, height, inArena ? layout : null);
        ui.Draw();
        base.Draw(gameTime);
    }

    protected override void Update(GameTime gameTime)
    {
        steam.Pump();
        if (steam.TakeInvite() is > 0 and var invite)
            lobby.JoinSteamInvite(invite);

        bool active = IsActive;
        var keyboard = active ? Keyboard.GetState() : default;
        var input = new HostInput(keyboard, previousKeyboard,
            active ? GamePad.GetState(PlayerIndex.One) : default, active);
        previousKeyboard = keyboard;
        if (input.Pressed(Keys.Escape))
        {
            Exit();
            return;
        }

        lobby.EditingJoinCode = ui.EditingJoinCode;
        if (!steam.OverlayActive && ui.HandleMenuKeyboard(input))
            lobby.EditingJoinCode = false;
        else
            lobby.Update(input);
        base.Update(gameTime);
        if (lobby.EditingJoinCode && input.Pressed(Keys.Enter))
            ui.SubmitJoinCode(lobby);
        if (input.Pressed(Keys.F2))
            OpenSolo();
        if (input.Pressed(Keys.F3))
            ui.ToggleDiagnostics();
        if (input.Pressed(Keys.F7) && !steam.OverlayActive)
            ui.ToggleSpawn();
        if (input.Pressed(Keys.F5))
            ui.TogglePractice();

        ui.Refresh(lobby);
        int width = GraphicsDevice.PresentationParameters.BackBufferWidth;
        int height = GraphicsDevice.PresentationParameters.BackBufferHeight;
        ui.Layout(width, height, lobby.Playing || lobby.InPractice ? ArenaLayout.Fit(width, height, ui.Scaling) : null);
        ui.Update(gameTime);

        // Pacing changes when ticks are scheduled, never the simulation step.
        TargetElapsedTime = TimeSpan.FromSeconds(1.0 / 60 + lobby.FramePacingSeconds);
    }

    protected override void UnloadContent()
    {
        Window.TextInput -= OnTextInput;
        ui?.Close();
        lobby?.Dispose();
        steam?.Dispose();
        GraphicsDevice.DeviceResetting -= ReleaseArenaTarget;
        ReleaseArenaTarget(this, EventArgs.Empty);
        arenaComposite?.Dispose();
        base.UnloadContent();
    }
}
