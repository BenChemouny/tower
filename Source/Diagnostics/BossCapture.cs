using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Session.Practice;
using Tower.Session.Tools;
using Tower.Simulation;

namespace Tower.Diagnostics;

// Fixed input, native-size visual references. Time submission separately from PNG encoding.
internal sealed class BossCapture : Game
{
    private readonly string folder;
    private readonly GraphicsDeviceManager manager;
    private ArenaView view;
    private RenderTarget2D target;
    private BossPractice practice;
    private readonly ArenaFeedback feedback = new(GameFeelTuning.Current, GameplayConfiguration.Current);
    private int scene, frame;
    private readonly double[] samples = new double[120];

    public BossCapture(string output)
    {
        folder = output;
        Directory.CreateDirectory(folder);
        manager = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 840, PreferredBackBufferHeight = 480,
            SynchronizeWithVerticalRetrace = false
        };
        IsFixedTimeStep = false;
    }

    protected override void LoadContent()
    {
        view = new ArenaView(GraphicsDevice);
        target = new RenderTarget2D(GraphicsDevice, 420, 240);
    }

    protected override void Draw(GameTime gameTime)
    {
        if (frame == 0)
        {
            int room = 4 + scene;
            var level = LevelFiles.List().First(l => !l.PvP && l.Name == $"world1-{room}");
            practice = new BossPractice(level, new BossDraft(level.Arena.BossSettings)
            {
                Phase = 2, Players = 4, Storage = scene == 2 ? StoragePreview.Mixed : StoragePreview.Empty
            }, scene == 0 ? 2 : 0);
            for (int i = 0; i < 4; i++)
                view.PlayerLooks[i] = new PlayerAppearance(i, scene == 2 && i < 3 ? i : 0);
            feedback.Reset();
            view.ResetMovementEffects();
        }
        var w = practice.World;
        practice.Update(0, true);
        var map = practice.Room;
        long start = Stopwatch.GetTimestamp();
        feedback.Advance();
        feedback.Apply(FeedbackFrame.Capture(w), w);
        GraphicsDevice.SetRenderTarget(target);
        GraphicsDevice.Clear(Color.Black);
        view.Render(w, 0, false, null, Matrix.Identity, ArenaDisplay.Sprites, null, feedback, null,
            map.Background, map.Lighting, map.Lighting == null ? LightingView.Original : LightingView.Final);
        GraphicsDevice.SetRenderTarget(null);
        if (frame >= 20) samples[frame - 20] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        if (frame is 0 or 19 or 39 or 57 or 74 or 112 or 139)
        {
            using var stream = File.Create(Path.Combine(folder, $"{map.Name}-{frame + 1:000}.png"));
            target.SaveAsPng(stream, 420, 240);
        }
        if (++frame < 140) return;
        Array.Sort(samples);
        Console.WriteLine($"{map.Name} median {samples[60]:F1} us, p95 {samples[113]:F1} us");
        frame = 0;
        if (++scene == 3) Exit();
    }

    protected override void UnloadContent()
    {
        target?.Dispose();
        view?.Dispose();
        base.UnloadContent();
    }
}
