using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Presentation;
using Tower.Simulation;

namespace Tower.App;

public sealed partial class Game1
{
    private static readonly Color ClearColor = new(17, 16, 30);
    private const float InGameUiOpacity = .7f;
    private RenderTarget2D arenaTarget, pickerFrame, hallFrame;
    private double pickerHandoff;
    private RenderTarget2D inGameUiTarget;
    private SpriteBatch arenaComposite;
    private ArenaFeedback testFeedback;
    private static Rectangle ControlBounds(int width, int height) =>
        ArenaLayout.Fit(width, height, ArenaScaling.AspectFit);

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

    protected override void Draw(GameTime gameTime)
    {
        audio.BeginAudioFrame();
        var backBuffer = GraphicsDevice.PresentationParameters;
        int width = backBuffer.BackBufferWidth;
        int height = backBuffer.BackBufferHeight;
        if (width <= 0 || height <= 0)
            return;

        if (ui.TestRoom is { } test)
        {
            arenaTarget ??= new RenderTarget2D(GraphicsDevice, CoopWorld.Width, CoopWorld.Height);
            GraphicsDevice.SetRenderTarget(arenaTarget);
            GraphicsDevice.Clear(ClearColor);
            testFeedback ??= new ArenaFeedback(GameFeelTuning.Current, test.Tuning);
            var prior = arenaView.PlayerLooks[0];
            arenaView.PlayerLooks[0] = new PlayerAppearance(0, 0);
            arenaView.Render(test, 0, false, null, Matrix.Identity, ArenaDisplay.Sprites,
                null, testFeedback, null, Session.Configuration.ArenaBackdrop.CumulusBlue);
            arenaView.PlayerLooks[0] = prior;
            GraphicsDevice.SetRenderTarget(null);
            GraphicsDevice.Clear(ClearColor);
            DrawControls(width, height);
            base.Draw(gameTime);
            return;
        }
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
                (lobby.Session.InPlayground && lobby.Session.Tutorial == null || lobby.Session.Lab != null) ? ui.TrainingBounds(layout) : ArenaLayout.Arena(layout, ui.UsesToolDock);
            if (inArena && lobby.Session.InReplay) arenaBounds.Y -= (int)Math.Round(20 * layout.Height / 480.0);
            arenaComposite.Draw(inArena ? arenaTarget : ui.LevelPreview, arenaBounds, Color.White);
            if (inArena)
            {
                ui.DrawTutorial(arenaComposite, layout);
                ui.DrawRun(arenaComposite, layout, lobby);
                ui.DrawGivePrompts(arenaComposite, layout, arenaBounds, lobby);
                ui.DrawDeviceHints(arenaComposite, layout);
            }
            if (inArena)
                arenaComposite.Draw(inGameUiTarget, Vector2.Zero, Color.White * (ui.TrainingDock || ui.ShowingResults || lobby.Session.InReplay ? 1f : InGameUiOpacity));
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
        if (ui.ControlMenuOpen) DrawControls(width, height);
        base.Draw(gameTime);
    }

    private void DrawControls(int width, int height)
    {
        arenaComposite.Begin(samplerState: SamplerState.PointClamp);
        ui.DrawControlMenu(arenaComposite, ControlBounds(width, height), arenaTarget);
        arenaComposite.End();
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
            ui.DrawRunEntrance(arenaComposite, bounds, enteringParty.Level, t);
            arenaComposite.End();
        }
    }
}
