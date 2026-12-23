using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Tower.Input;
using Tower.UI;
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
    private readonly bool allFrames, runs, collectorRuns;
    private EncounterRun run;
    private StreamWriter events;
    private static readonly string[] Teams = ["bow", "spear", "chakram", "duo", "trio", "squad"];
    private readonly GraphicsDeviceManager manager;
    private ArenaView view;
    private GameAudio audio;
    private RenderTarget2D target, pending;
    private string outputName;
    private BossPractice practice;
    private readonly ArenaFeedback feedback = new(GameFeelTuning.Current, GameplayConfiguration.Current);
    private int scene, frame;
    private readonly double[] samples = new double[120];

    public BossCapture(string output, bool frames, bool runs, bool collectorRuns = false)
    {
        this.collectorRuns = collectorRuns;
        this.runs = runs;
        allFrames = frames;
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
        audio = new GameAudio();
        view = new ArenaView(GraphicsDevice);
        target = new RenderTarget2D(GraphicsDevice, 420, 240);
    }

    protected override void Draw(GameTime gameTime)
    {
        // DesktopVK queues draw commands until Present. Read last frame's
        // target before issuing a new draw, including the final editor sheet.
        if (pending != null)
        {
            using var stream = File.Create(Path.Combine(folder, outputName));
            pending.SaveAsPng(stream, pending.Width, pending.Height);
            if (pending != target) pending.Dispose();
            pending = null;
        }
        if (runs)
        {
            DrawRun();
            return;
        }
        if (scene >= 16)
        {
            if (scene == 16) InspectEditor(1920, 1080);
            else if (scene == 17) InspectEditor(2560, 1440);
            else if (scene == 18) InspectEditor(1920, 1080, true);
            else if (scene == 19) InspectEditor(2560, 1440, true);
            else if (scene == 20) InspectEditor(1920, 1080, collector: true);
            else if (scene == 21) InspectEditor(2560, 1440, collector: true);
            else Exit();
            scene++;
            return;
        }
        if (frame == 0)
        {
            int room = 4 + (scene >= 13 ? scene - 13 : scene % 3);
            var level = LevelFiles.List().First(l => !l.PvP && l.Name == $"world1-{room}");
            BossMoment? rehearsal = scene switch
            {
                < 3 or 12 => null,
                < 6 => BossMoment.Entrance,
                < 9 => BossMoment.Phase,
                < 12 => BossMoment.Defeat,
                13 => BossMoment.Fire,
                14 => BossMoment.Shatter,
                _ => BossMoment.Expose
            };
            practice = new BossPractice(level, new BossDraft(level.Arena.BossSettings)
            {
                Phase = scene >= 9 ? 3 : 2, Players = 4, Storage = scene == 2 ? StoragePreview.Mixed : StoragePreview.Empty
            }, room == 4 ? 2 : 0, rehearsal: rehearsal, serpent: scene == 12);
            for (int i = 0; i < 4; i++)
                view.PlayerLooks[i] = new PlayerAppearance(i, scene == 2 && i < 3 ? i : 0);
            feedback.Reset();
            feedback.Bosses.Direction = level.Presentation ?? BossDirection.Standard;
            view.ResetMovementEffects();
        }
        var w = practice.World;
        practice.Update(0, true);
        var map = practice.Room;
        string name = (scene switch
        {
            < 3 or 12 => "", < 6 => "intro-", < 9 => "phase-", < 12 => "finale-", _ => "accent-"
        }) + map.Name;
        audio.BeginAudioFrame();
        long start = Stopwatch.GetTimestamp();
        feedback.Advance();
        feedback.Apply(FeedbackFrame.Capture(w), w);
        feedback.Bosses.Opening(w);
        long audioStart = Stopwatch.GetTimestamp();
        audio.Score(w, feedback.Bosses, false, true);
        start += Stopwatch.GetTimestamp() - audioStart;
        GraphicsDevice.SetRenderTarget(target);
        GraphicsDevice.Clear(Color.Black);
        view.Render(w, 0, false, null, Matrix.Identity, ArenaDisplay.Sprites, null, feedback, null,
            map.Background, map.Lighting, map.Lighting == null ? LightingView.Original : LightingView.Final);
        GraphicsDevice.SetRenderTarget(null);
        if (frame >= 20) samples[frame - 20] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        if (allFrames || frame is 0 or 8 or 19 or 39 or 57 or 74 or 112 or 139)
        {
            pending = target;
            outputName = $"{name}-{frame + 1:000}.png";
        }
        if (++frame < 140) return;
        Array.Sort(samples);
        Console.WriteLine($"{name} median {samples[60]:F1} us, p95 {samples[113]:F1} us");
        frame = 0;
        scene++;
    }

    // Play the same inputs as ProductionEncounterTests at one action per frame.
    // Audio is logged for offline mixing because PNG encoding changes wall time.
    private void DrawRun()
    {
        if (scene == (collectorRuns ? 1 : 2) * Teams.Length) { Exit(); return; }
        int room = collectorRuns ? 6 : 4 + scene / Teams.Length;
        string team = Teams[scene % Teams.Length];
        string name = $"{room}-{team}";
        if (run == null)
        {
            run = new EncounterRun(Path.Combine("Tests", "Baseline", "Encounters"), room, team);
            events = new StreamWriter(Path.Combine(folder, name + ".tsv"));
            feedback.Reset();
            feedback.Bosses.Direction = run.Level.Presentation ?? BossDirection.Standard;
            view.ResetMovementEffects();
            for (int i = 0; i < run.World.PlayerCount; i++)
                view.PlayerLooks[i] = new PlayerAppearance(i, run.World.UsesChakram(i) ? 2 : run.World.UsesPeltast(i) ? 1 : 0);
        }
        if (!run.Advance())
        {
            if (run.World.Phase != CoopWorld.RunPhase.Victory) throw new InvalidDataException($"Unfinished attempt {name}.");
            Console.WriteLine($"{name}   {run.Length} ticks   {run.World.Stats.Shots} shots");
            events.Dispose();
            run = null;
            scene++;
            return;
        }
        var w = run.World;
        var action = FeedbackFrame.Capture(w);
        feedback.Advance();
        feedback.Apply(action, w);
        feedback.Bosses.Opening(w);
        events.WriteLine($"{w.Tick}\t{w.Boss(CoopWorld.BellEye).Phase}\t{action.Sounds}\t" +
            string.Join(',', w.BossCues.ToArray().Select(c => $"{c.Moment}:{c.Detail}")));
        GraphicsDevice.SetRenderTarget(target);
        GraphicsDevice.Clear(Color.Black);
        view.Render(w, 0, false, null, Matrix.Identity, ArenaDisplay.Sprites, null, feedback, null,
            run.Level.Background, run.Level.Lighting, run.Level.Lighting == null ? LightingView.Original : LightingView.Final);
        GraphicsDevice.SetRenderTarget(null);
        pending = target;
        outputName = $"{name}-{run.Cursor:0000}.png";
    }

    // Drive the normal pointer handling at both supported editor scales.
    // The draft stays in memory. No changes to the player's level files.
    private void InspectEditor(int width, int height, bool choreography = false, bool collector = false)
    {
        var level = LevelFiles.List().First(l => !l.PvP && l.Name == (collector ? "world1-6" : "world1-5"));
        var model = new LevelEditor(level);
        var controls = new LocalControls(new ControlProfiles(Path.Combine(folder, "empty-controls.json")));
        controls.BeginParty();
        void Ignore() { }
        using var editor = new BrushWorkbench(GraphicsDevice, controls, audio, Ignore, Ignore, Ignore, Ignore, Ignore, Ignore);
        var screen = new RenderTarget2D(GraphicsDevice, width, height, false,
            SurfaceFormat.Color, DepthFormat.Depth24Stencil8, 0, RenderTargetUsage.PreserveContents);
        using var sprites = new SpriteBatch(GraphicsDevice);
        editor.Open(model);
        editor.Layout(width, height);
        editor.PrepareArt(view);
        void Paint()
        {
            GraphicsDevice.SetRenderTarget(target);
            GraphicsDevice.Clear(Color.Black);
            editor.DrawScene(view);
            GraphicsDevice.SetRenderTarget(screen);
            GraphicsDevice.Clear(new Color(12, 16, 24));
            sprites.Begin(samplerState: SamplerState.PointClamp);
            sprites.Draw(target, editor.Arena, Color.White);
            sprites.End();
            editor.Draw();
            GraphicsDevice.SetRenderTarget(null);
        }
        void Move(int x, int y, bool down = false) =>
            editor.Update(true, new MouseState(x * width / 1280, y * height / 720, 0,
                down ? ButtonState.Pressed : ButtonState.Released, 0, 0, 0, 0));
        void Click(int x, int y)
        {
            Move(x, y, true);
            Move(x, y);
            Paint();
        }
        Move(0, 0);
        Paint();
        if (collector)
        {
            Click(76, 280); // Phase two shots
            Click(1256, 148);
            if (!model.Dirty) throw new InvalidOperationException("Collector shot edit missed.");
            Click(895, 22);
            if (model.Dirty) throw new InvalidOperationException("Collector shot undo missed.");
            Click(1186, 334); // Rehearse the third shot, a banked Chakram.
            if (model.Dirty) throw new InvalidOperationException("A Collector preset changed the level.");
            pending = screen;
            outputName = $"collector-{height}.png";
            Console.WriteLine($"Collector {height}p    edit and undo");
            return;
        }
        if (choreography)
        {
            Click(1222, 445); // North is the final gap.
            if (model.Dirty) throw new InvalidOperationException("Combat presets must stay local.");
            Click(78, 310); // Attack order
            Click(1228, 147); // Phase three
            Click(1256, 185);
            if (!model.Dirty) throw new InvalidOperationException("Phase order edit missed.");
            Click(895, 22);
            if (model.Dirty) throw new InvalidOperationException("One undo must restore the sequence.");
            Click(78, 167);
            Click(1222, 445);
            Click(78, 310);
            Move(467, 650, true);
            Move(664, 650, true);
            Move(664, 650);
            Paint();
            pending = screen;
            outputName = $"hands-{height}.png";
            Console.WriteLine($"Hand sequence {height}p    edit, undo and scrub");
            return;
        }
        Click(826, 21);
        Click(88, 367); // Colossus phase change
        Move(306, 660, true);
        Move(402, 660, true);
        Move(402, 660);
        Paint();
        if (!model.Dirty) throw new InvalidOperationException("The director track drag missed.");
        Click(895, 22);
        if (model.Dirty) throw new InvalidOperationException("One undo must restore the track.");
        Click(932, 22);
        if (!model.Dirty) throw new InvalidOperationException("Redo must restore the track.");
        Click(449, 602);
        pending = screen;
        outputName = $"director-{height}.png";
        Console.WriteLine($"Director {height}p    drag, undo, redo and seek passed");
    }

    protected override void UnloadContent()
    {
        events?.Dispose();
        audio?.Dispose();
        target?.Dispose();
        view?.Dispose();
        base.UnloadContent();
    }
}
