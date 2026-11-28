using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Tower.Input;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Session.Playback;
using Tower.Simulation;

namespace Tower.Diagnostics;

internal static partial class CoopDiagnostics
{
    private static void CheckPlaygroundTools()
    {
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true);
        var tools = new PlaygroundTools();
        if (tools.Predict(world, CoopInput.Right, seeking: false) != null || tools.ApplyDelay(CoopInput.Jump) != CoopInput.Jump)
            throw new InvalidOperationException("Playground tools should be off by default.");

        tools.AdjustDelay(2);
        tools.AdjustForecast(3);
        if (tools.ApplyDelay(CoopInput.Right) != 0 || tools.ApplyDelay(CoopInput.Jump) != 0)
            throw new InvalidOperationException("Playground input arrived before its delay expired.");

        byte[] initial = world.InitialSnapshot();
        var predicted = tools.Predict(world, CoopInput.Left, seeking: false);
        var expected = new CoopWorld(world.Tuning, solo: true);
        expected.Load(initial);
        expected.Step(CoopInput.Right, 0, seeking: false);
        expected.Step(CoopInput.Jump, 0, seeking: false);
        expected.Step(CoopInput.Left, 0, seeking: false);
        if (!predicted.InitialSnapshot().AsSpan().SequenceEqual(expected.InitialSnapshot()) ||
            !world.InitialSnapshot().AsSpan().SequenceEqual(initial))
            throw new InvalidOperationException("Playground forecast did not match delayed controls or changed live state.");

        if (tools.ApplyDelay(CoopInput.Left) != CoopInput.Right || tools.ApplyDelay(0) != CoopInput.Jump)
            throw new InvalidOperationException("Playground forecasting consumed queued controls.");
        tools.ResetInputs();
        if (tools.ApplyDelay(CoopInput.Down) != 0 || tools.ApplyDelay(0) != 0 ||
            tools.ApplyDelay(0) != CoopInput.Down)
            throw new InvalidOperationException("Playground reset retained stale controls.");
    }

    private static void CheckArenaPresentation()
    {
        var layout = ArenaLayout.Fit(1296, 720, ArenaScaling.Integer);
        if (ArenaLayout.Arena(layout, docked: false) != new Rectangle(18, 0, 1260, 720))
            throw new InvalidOperationException("The live arena must use the full three-times pixel scale.");
        foreach (var size in new[] { new Point(1296, 720), new Point(1024, 768), new Point(1680, 900), new Point(640, 360) })
        {
            layout = ArenaLayout.Fit(size.X, size.Y, ArenaScaling.AspectFit);
            var preview = ArenaLayout.Arena(layout, docked: true);
            if (!layout.Contains(preview) || preview.X <= layout.X || preview.Y <= layout.Y ||
                Math.Abs(preview.Width - preview.Height * (CoopWorld.Width / (float)CoopWorld.Height)) > 3)
                throw new InvalidOperationException("The tool preview must fit between the side controls at the arena aspect ratio.");
        }
        Console.WriteLine("Live and tool-docked layouts fit the 420×240 arena at desktop and resized windows.");
    }

    private static void CheckHostInput()
    {
        var held = new KeyboardState(Keys.Right, Keys.Up, Keys.C, Keys.X, Keys.Z, Keys.Tab, Keys.RightShift);
        var keyboard = new HostInput(held, default, default, true);
        var expected = new ArcherInput(new Vector2(1, -1), true, true, true, true, true);
        if (ArcherInput.Read(keyboard) != expected || !keyboard.Pressed(Keys.C) ||
            (keyboard with { PreviousKeyboard = held }).Pressed(Keys.C))
            throw new InvalidOperationException("Keyboard mapping or press edges changed.");
        var inactive = keyboard with { IsActive = false };
        if (ArcherInput.Read(inactive) != default || inactive.Pressed(Keys.C))
            throw new InvalidOperationException("An inactive window accepted gameplay input.");

        var pad = new GamePadState(new Vector2(-.8f, .8f), Vector2.Zero, .8f, .8f,
            Buttons.A | Buttons.X | Buttons.Y);
        var controller = keyboard with { GamePad = pad };
        if (ArcherInput.Read(controller) != expected with { Direction = new Vector2(-1, -1) })
            throw new InvalidOperationException("Controller stick, triggers, or face button mapping changed.");
        pad = new GamePadState(new Vector2(.1f, .1f), Vector2.Zero, .2f, .2f, Buttons.None);
        if (ArcherInput.Read(controller with { GamePad = pad }) != default)
            throw new InvalidOperationException("The controller dead zone or keyboard fallback changed.");
        pad = new GamePadState(new Vector2(-1, 0), Vector2.Zero, 0f, 0f,
            Buttons.DPadRight | Buttons.LeftShoulder | Buttons.RightShoulder);
        expected = new ArcherInput(Vector2.UnitX, false, false, true, false, true);
        if (ArcherInput.Read(controller with { GamePad = pad }) != expected)
            throw new InvalidOperationException("D-pad priority or shoulder mapping changed.");
        Console.WriteLine("Keyboard edges, focus, and controller mapping checks passed.");
    }

    private static void CheckRemoteView()
    {
        var view = new RemoteArcherView();
        var actor = new CoopWorld.Actor { X = (CoopWorld.Width - 1) * CoopWorld.Scale, Y = 239 * CoopWorld.Scale };
        view.Update(actor);
        var corrected = new CoopWorld.Actor { X = CoopWorld.Scale, Y = CoopWorld.Scale };
        actor.X = actor.Y = 2 * CoopWorld.Scale;
        view.Update(actor, (new CoopWorld.Actor { X = (CoopWorld.Width - 1) * CoopWorld.Scale, Y = 239 * CoopWorld.Scale }, corrected));
        if (view.Position.X != 0 || view.Position.Y != 0)
            throw new InvalidOperationException("Remote smoothing did not preserve movement across the wrap seam.");
        actor.X = 5 * CoopWorld.Scale;
        view.Update(actor);
        if (Math.Abs(view.Position.X - 3.6f) > .001f)
            throw new InvalidOperationException("Ordinary movement was smoothed along with the correction.");
        for (int i = 0; i < 30; i++)
            view.Update(actor);
        if (view.Position.X != 5)
            throw new InvalidOperationException("Remote smoothing did not converge after a correction.");
        actor.X = 50 * CoopWorld.Scale;
        view.Update(actor);
        if (view.Position.X != 50)
            throw new InvalidOperationException("Remote view lagged behind ordinary movement.");
        actor.Respawn = 1;
        view.Update(actor);
        actor.Respawn = 0;
        actor.X = 150 * CoopWorld.Scale;
        view.Update(actor);
        if (view.Position.X != 150)
            throw new InvalidOperationException("Remote respawn reused the old display position.");
        Console.WriteLine("Remote smoothing follows wrap seams, converges after corrections, and resets on respawn.");
    }

    private static void CheckSoundTimeline()
    {
        var sounds = new CoopFeedback();
        WorldSound heard = WorldSound.None;
        int played = 0;
        int visuals = 0;
        void Play(FeedbackFrame frame) { heard |= frame.Sounds; played++; visuals += frame.Impacts.Length; }
        sounds.Record(new FeedbackFrame(10, WorldSound.Tink, new[] { new WorldImpact(ImpactKind.Tink, 0, 0, 0, 0) }));
        sounds.Record(new FeedbackFrame(11, WorldSound.Terrain, Array.Empty<WorldImpact>()));
        sounds.PlayThrough(9, Play);
        sounds.Record(new FeedbackFrame(10, WorldSound.None, Array.Empty<WorldImpact>())); // The correction removes the predicted clash.
        sounds.Record(new FeedbackFrame(11, WorldSound.Shield, new[] { new WorldImpact(ImpactKind.Shield, 0, 0, 1, 0, 0) }));
        sounds.PlayThrough(11, Play);
        sounds.Record(new FeedbackFrame(11, WorldSound.Bow, Array.Empty<WorldImpact>()));
        sounds.PlayThrough(11, Play);
        if (heard != WorldSound.Shield || played != 1 || visuals != 1)
            throw new InvalidOperationException("Rollback presentation played a corrected or duplicate cue.");
        sounds.Reset();
        sounds.Record(new FeedbackFrame(1, WorldSound.Catch, Array.Empty<WorldImpact>()));
        sounds.PlayThrough(1, Play);
        if (heard != (WorldSound.Shield | WorldSound.Catch) || played != 2)
            throw new InvalidOperationException("The next match inherited the audio playback cursor.");
        Console.WriteLine("Rollback presentation corrections, duplicate suppression and match reset passed.");
    }

    private static void CheckArenaFeedback()
    {
        const int scale = CoopWorld.Scale;
        var feel = new GameFeelTuning();
        var feedback = new ArenaFeedback(feel, GameplayConfiguration.Current);
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true);
        var snapshot = world.InitialSnapshot();
        var pose = world.Actors[0];
        var jump = new WorldImpact(ImpactKind.Jump, pose.X, pose.Y, 0, -scale, 0, pose);
        var wallJump = new WorldImpact(ImpactKind.WallJump, pose.X, pose.Y, -scale, -scale, 1, world.Actors[1]);
        var land = new WorldImpact(ImpactKind.Land, pose.X, pose.Y, 0, scale, 0, pose);
        var defeat = new WorldImpact(ImpactKind.Defeat, pose.X, pose.Y, scale, 0, 0, pose, 1, world.Actors[1]);
        var catchImpact = new WorldImpact(ImpactKind.Catch, pose.X, pose.Y, 0, scale, 0, pose);
        var otherCatch = new WorldImpact(ImpactKind.Catch, pose.X, pose.Y, 0, scale, 1, world.Actors[1]);
        void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException("Game feel check: " + message);
        }

        var debris = new ArenaFeedback(feel, GameplayConfiguration.Current);
        var shatter = new WorldImpact(ImpactKind.BreakableShatter, pose.X, pose.Y, 0, -scale);
        debris.Apply(new FeedbackFrame(1, WorldSound.Break, new[] { shatter }));
        Require(debris.Particles.Count == 7 && debris.Particles.All(p => p.Size == 1 && !p.Dust),
            "breaking a block emits a small burst of one-pixel debris");

        var gameplay = GameplayConfiguration.Current;
        foreach (int id in new[] { CoopWorld.GroundEnemy, CoopWorld.FirstFlyer })
        {
            var enemyFeedback = new ArenaFeedback(feel, gameplay);
            int duration = id == CoopWorld.GroundEnemy ? gameplay.Enemies.Archer.DefeatTicks :
                gameplay.Enemies.Flyer.DefeatTicks;
            var enemyPose = pose;
            enemyPose.Kind = id == CoopWorld.GroundEnemy ? ArenaPieceKind.Archer :
                ArenaPieceKind.Flyer;
            enemyFeedback.Apply(new FeedbackFrame(1, WorldSound.Hit,
                new[] { new WorldImpact(ImpactKind.Defeat, pose.X, pose.Y, scale, 0, id, enemyPose) }), world);
            Require(enemyFeedback.TryGetEnemyDefeatPose(id, out _) == (duration > 0),
                "confirmed enemy defeat remains visible briefly");
            for (int i = 0; i < duration; i++)
                enemyFeedback.Advance();
            Require(!enemyFeedback.TryGetEnemyDefeatPose(id, out _), "enemy defeat pose expires");
        }

        var padFeedback = new ArenaFeedback(feel, GameplayConfiguration.Current);
        padFeedback.ApplyMotion(new[] { new WorldImpact(ImpactKind.Jump, pose.X, pose.Y, 0, -scale, 0, pose, jumpPad: 2) });
        for (int tick = 0; tick <= 10; tick++)
        {
            int expected = tick < 2 ? 1 : tick < 6 ? 2 : tick < 10 ? 3 : 0;
            Require(padFeedback.JumpPadFrame(0) == 0 && padFeedback.JumpPadFrame(1) == expected,
                "only the activated jump pad compresses, extends, and settles");
            padFeedback.Advance();
        }
        padFeedback.ApplyMotion(new[] { jump });
        Require(padFeedback.JumpPadFrame(1) == 0, "a regular jump does not animate a pad");

        feedback.Apply(new FeedbackFrame(1, WorldSound.None, new[] { jump }));
        Require(feedback.GetScale(0).Y > 1 && feedback.GetScale(0).X < 1, "jump stretches only the sprite");
        Require(feedback.Particles.Count == feel.JumpDustCount &&
            feedback.Particles.All(p => p.Dust && p.Size == 2 && p.Color == ArenaView.ActorColor(0)), "jump dust matches the first player");
        feedback.ApplyMotion(new[] { wallJump });
        Require(feedback.Particles.Count == feel.JumpDustCount + feel.WallJumpDustCount &&
            feedback.Particles.Skip(feel.JumpDustCount).All(p => p.Dust && p.Size == 2 && p.Color == ArenaView.ActorColor(1) && p.Velocity.X < 0),
            "wall jump dust matches the second player and moves away from the wall");
        feedback.Apply(new FeedbackFrame(2, WorldSound.None, new[] { land }));
        Require(feedback.GetScale(0).X > 1 && feedback.GetScale(0).Y < 1 &&
            feedback.Particles.Count(p => p.Dust && p.Size == 2 && p.Color == new Color(132, 126, 135)) == feel.DustCount,
            "landing squashes the sprite and emits textured dust");
        feedback.Apply(new FeedbackFrame(3, WorldSound.Hit, new[] { defeat }));
        Require(feedback.TryGetHeldPose(0, out var held) && held.X == pose.X &&
            feedback.TryGetHeldPose(1, out _) && feedback.IsFlashing(0),
            "defeat holds both poses and flashes the target");
        Require(feedback.Shake == new Point(3, 0), "shake starts along the impact vector");
        for (int i = 0; i < feel.DefeatHoldFrames; i++)
        {
            Require(feedback.IsFlashing(0) == (i < feel.FlashFrames), "flash lasts two presentation ticks");
            Require(feedback.TryGetHeldPose(0, out _), "hold persists for five presentation ticks");
            feedback.Advance();
        }
        Require(!feedback.TryGetHeldPose(0, out _) && !feedback.TryGetHeldPose(1, out _), "hitstop expires on time");
        for (int i = 0; i < 15; i++)
            feedback.Advance();
        Require(feedback.Particles.Count == 0 && feedback.Shake == Point.Zero && feedback.GetScale(0) == Vector2.One,
            "particles, shake and squash expire");
        Require(world.InitialSnapshot().AsSpan().SequenceEqual(snapshot), "presentation leaves snapshot bytes untouched");

        feedback.Apply(new FeedbackFrame(20, WorldSound.Catch, new[] { catchImpact }));
        Require(feedback.CatchChain == 1 && feedback.TryGetHeldPose(0, out _), "catch starts a chain and a pose hold");
        for (int i = 0; i < feel.CatchHoldFrames; i++)
            feedback.Advance();
        Require(!feedback.TryGetHeldPose(0, out _), "catch holds for three ticks");
        feedback.Apply(new FeedbackFrame(21, WorldSound.Catch, new[] { otherCatch }));
        Require(feedback.CatchChain == 1, "another actor starts their own combo");
        feedback.Apply(new FeedbackFrame(22, WorldSound.Catch, new[] { catchImpact }));
        Require(feedback.CatchChain == 2 && GameAudio.ComboPitch(2, feel) > GameAudio.ComboPitch(1, feel), "combo pitch rises");
        feedback.Apply(new FeedbackFrame(100, WorldSound.Catch, new[] { catchImpact }));
        Require(feedback.CatchChain == 1, "combo expires after the window");

        feedback.Reset();
        world.FixtureActors[0].Respawn = int.MaxValue;
        feedback.Apply(new FeedbackFrame(1, WorldSound.Hit, new[] { defeat }), world);
        Require(!feedback.TryGetHeldPose(0, out _), "late online cues do not redraw defeated actors");
        feedback.Reset();
        Require(feedback.Shake == Point.Zero && feedback.Particles.Count == 0 && feedback.CatchChain == 0,
            "seeking or leaving can clear transient feedback");
        Console.WriteLine("Presentation hitstop, flashes, directional shake, squash, particles and combo pitch passed.");
    }
}
