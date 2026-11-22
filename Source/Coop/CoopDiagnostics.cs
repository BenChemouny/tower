using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Tower;

internal static class CoopDiagnostics
{
    // Uses the same session adapter and simulation as the in-window lobby.
    public static int Run(string[] args)
    {
        try
        {
            if (args[0] == "--check-simulation")
                CheckSimulation();
            else if (args[0] == "--check-steam")
                return CheckSteam(args);
            else if (args[0] == "--verify-replay")
                Verify(args[1], args[2], Array.IndexOf(args, "--require-coverage") >= 0);
            else
                Peer(int.Parse(args[1]), ushort.Parse(args[2]), args[3], int.Parse(args[4]), args[5], Array.IndexOf(args, "--managed-adapter") >= 0, ReadOption(args, "--outbound-delay-ms", 0),
                    checked((byte)ReadOption(args, "--input-delay", GekkoSession.DefaultLocalDelay)),
                    checked((byte)ReadOption(args, "--rollback-window", GekkoSession.DefaultPrediction)),
                    Array.IndexOf(args, "--ready-check") >= 0, ReadLevel(args));
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }

    private static ArenaDefinition ReadLevel(string[] args)
    {
        int index = Array.IndexOf(args, "--level");
        return index < 0 ? null : LevelFiles.Decode(File.ReadAllText(args[index + 1]));
    }

    private static int ReadOption(string[] args, string name, int fallback)
    {
        int index = Array.IndexOf(args, name);
        return index < 0 ? fallback : int.Parse(args[index + 1], CultureInfo.InvariantCulture);
    }

    private static int CheckSteam(string[] args)
    {
        using var platform = new SteamCoopLobby(Array.IndexOf(args, "--steam-relay-only") >= 0);
        platform.Pump();
        if (platform.Online && Array.IndexOf(args, "--host-check") >= 0)
        {
            platform.Host();
            var timeout = Stopwatch.StartNew();
            while (platform.Busy && timeout.Elapsed.TotalSeconds < 10)
            {
                platform.Pump();
                Thread.Sleep(20);
            }
            if (!platform.InLobby || !platform.IsHost)
            {
                Console.WriteLine(platform.Status);
                return 3;
            }
            Console.WriteLine("Steam API created a temporary friends-only lobby.");
            platform.Leave();
        }
        Console.WriteLine(platform.Status);
        if (platform.Available)
            Console.WriteLine($"Relay access: {platform.RelayAvailability}");
        return platform.Online ? 0 : 2;
    }

    private static void CheckPlaygroundTools()
    {
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true) { Seeking = false };
        var tools = new PlaygroundTools();
        if (tools.Predict(world, CoopInput.Right) != null || tools.ApplyDelay(CoopInput.Jump) != CoopInput.Jump)
            throw new InvalidOperationException("Playground tools should be off by default.");

        tools.AdjustDelay(2);
        tools.AdjustForecast(3);
        if (tools.ApplyDelay(CoopInput.Right) != 0 || tools.ApplyDelay(CoopInput.Jump) != 0)
            throw new InvalidOperationException("Playground input arrived before its delay expired.");

        byte[] initial = world.InitialSnapshot();
        var predicted = tools.Predict(world, CoopInput.Left);
        var expected = new CoopWorld(world.Tuning, solo: true) { Seeking = world.Seeking };
        expected.Load(initial);
        expected.Step(CoopInput.Right, 0);
        expected.Step(CoopInput.Jump, 0);
        expected.Step(CoopInput.Left, 0);
        if (predicted.Seeking != world.Seeking ||
            !predicted.InitialSnapshot().AsSpan().SequenceEqual(expected.InitialSnapshot()) ||
            !world.InitialSnapshot().AsSpan().SequenceEqual(initial))
            throw new InvalidOperationException("Playground forecast did not match delayed controls or changed live state.");

        if (tools.ApplyDelay(CoopInput.Left) != CoopInput.Right || tools.ApplyDelay(0) != CoopInput.Jump)
            throw new InvalidOperationException("Playground forecasting consumed queued controls.");
        tools.ResetInputs();
        if (tools.ApplyDelay(CoopInput.Down) != 0 || tools.ApplyDelay(0) != 0 ||
            tools.ApplyDelay(0) != CoopInput.Down)
            throw new InvalidOperationException("Playground reset retained stale controls.");
    }

    private static void CheckSimulation()
    {
        var start = new SteamStart(new Guid("14ff1b9b-628a-4731-9c3b-29d2f9570e2b"), 10, 20);
        if (!SteamStart.TryParse(start.ToString(), out var parsed) || parsed != start ||
            !parsed.Matches(10, 20) || parsed.Matches(20, 10) ||
            SteamStart.TryParse($"{start.Token:N}:10:10", out _) || SteamStart.TryParse("invalid", out _))
            throw new InvalidOperationException("Steam start record did not validate slots.");
        CheckMatchToken(start.Token);
        CheckLevelLayouts();
        CheckHostInput();
        CheckSoundTimeline();
        CheckArenaFeedback();
        CheckPlaygroundTools();
        CheckArrowTuning();
        CheckArrowSupports();
        CheckPermanentTerrainRemoval();
        CheckFallingPlatformCrush();
        CheckMovingTerrainAndSpawning();
        CheckFlying3();
        CheckRegularArrowFlight();
        CheckTeamDamageAndEnemyInteractions();
        MovementChecks.Run();
        CheckRemoteView();
        const int total = 900, rewind = 373;
        var world = new CoopWorld(GameplayConfiguration.Current);
        byte[] saved = null;
        var expected = new byte[total - rewind][];
        for (int tick = 0; tick < total; tick++)
        {
            if (tick == rewind)
                saved = world.InitialSnapshot();
            world.Step(Script(0, tick), Script(1, tick));
            if (tick >= rewind)
                expected[tick - rewind] = world.InitialSnapshot();
        }

        var restored = new CoopWorld(GameplayConfiguration.Current);
        restored.Load(saved);
        for (int tick = rewind; tick < total; tick++)
        {
            restored.Step(Script(0, tick), Script(1, tick));
            if (!restored.InitialSnapshot().AsSpan().SequenceEqual(expected[tick - rewind]))
                throw new InvalidOperationException($"Offline restore diverged at tick {tick + 1}.");
        }
        Console.WriteLine($"Offline restore matched all {total - rewind} replayed ticks.");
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
        var actor = new CoopWorld.Actor { X = 319 * CoopWorld.Scale, Y = 239 * CoopWorld.Scale };
        view.Update(actor);
        var corrected = new CoopWorld.Actor { X = CoopWorld.Scale, Y = CoopWorld.Scale };
        actor.X = actor.Y = 2 * CoopWorld.Scale;
        view.Update(actor, (new CoopWorld.Actor { X = 319 * CoopWorld.Scale, Y = 239 * CoopWorld.Scale }, corrected));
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

    private static void CheckArrowTuning()
    {
        var tuning = GameplayConfiguration.Current;
        var world = new CoopWorld(GameplayConfiguration.Current);
        world.Arrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 0, X = 130 * CoopWorld.Scale,
            Y = 225 * CoopWorld.Scale, Vx = 1 };
        for (int i = 0; i < tuning.ArrowBurstTicks; i++)
        {
            world.Step(0, 0);
            if (world.Arrows[0].Y != 225 * CoopWorld.Scale)
                throw new InvalidOperationException("Gravity started during the configured burst.");
        }
        world.Step(0, 0);
        if (world.Arrows[0].Vy <= 0)
            throw new InvalidOperationException("Gravity did not start after the burst.");

        world = new CoopWorld(GameplayConfiguration.Current);
        var archer = world.Actors[0];
        world.Arrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 2, X = archer.X + 5 * CoopWorld.Scale,
            Y = archer.Y - 6 * CoopWorld.Scale, Vx = tuning.ArrowLaunchSpeed * CoopWorld.Scale / 60 };
        world.Step(CoopInput.Right | CoopInput.Dodge, 0);
        archer = world.Actors[0];
        if (world.Stats.Catches != 1 || archer.Vx != 0 || archer.Vy != 0 ||
            archer.Ammo != tuning.StartingArrows + 1 || archer.CatchStop != tuning.CatchStopTicks)
            throw new InvalidOperationException("Catch did not stop both velocity components.");
        world.Step(CoopInput.Right, 0);
        if (world.Actors[0].X != archer.X || world.Actors[0].Y != archer.Y)
            throw new InvalidOperationException("Movement resumed during the catch stop.");
        CheckArrowHitboxes();
        foreach (bool solo in new[] { true, false })
        {
            var patrol = new CoopWorld(GameplayConfiguration.Current, solo);
            patrol.Step(CoopInput.SpawnArcher | CoopInput.SpawnFlyer, 0);
            patrol.Step(0, 0);
            patrol.Step(CoopInput.SpawnFlyer, 0);
            var first = patrol.Actors[CoopWorld.FirstFlyer];
            var second = patrol.Actors[CoopWorld.FirstFlyer + 1];
            while (patrol.Tick < 60)
            {
                patrol.Step(0, 0);
                foreach (var arrow in patrol.Arrows)
                    if (arrow.Mode != 0 && CoopWorld.IsFlyer(arrow.Owner))
                        throw new InvalidOperationException("A flyer fired an arrow.");
            }
            if (patrol.Stats.EnemyShots != 1 ||
                (patrol.Actors[CoopWorld.FirstFlyer].X == first.X && patrol.Actors[CoopWorld.FirstFlyer].Y == first.Y) ||
                (patrol.Actors[CoopWorld.FirstFlyer + 1].X == second.X && patrol.Actors[CoopWorld.FirstFlyer + 1].Y == second.Y))
                throw new InvalidOperationException("Expected two moving flyers and one shooting ground enemy.");
        }
        Console.WriteLine("Configured arrow burst, catch stop, and enemy patrols passed in solo and co-op.");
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
        var feedback = new ArenaFeedback(feel);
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

        var debris = new ArenaFeedback(feel);
        var shatter = new WorldImpact(ImpactKind.BreakableShatter, pose.X, pose.Y, 0, -scale);
        debris.Apply(new FeedbackFrame(1, WorldSound.Break, new[] { shatter }));
        Require(debris.Particles.Count == 7 && debris.Particles.All(p => p.Size == 1 && !p.Dust),
            "breaking a block emits a small burst of one-pixel debris");

        var padFeedback = new ArenaFeedback(feel);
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
        world.Actors[0].Respawn = int.MaxValue;
        feedback.Apply(new FeedbackFrame(1, WorldSound.Hit, new[] { defeat }), world);
        Require(!feedback.TryGetHeldPose(0, out _), "late online cues do not redraw defeated actors");
        feedback.Reset();
        Require(feedback.Shake == Point.Zero && feedback.Particles.Count == 0 && feedback.CatchChain == 0,
            "seeking or leaving can clear transient feedback");
        Console.WriteLine("Presentation hitstop, flashes, directional shake, squash, particles and combo pitch passed.");
    }

    private static void CheckArrowHitboxes()
    {
        const int scale = CoopWorld.Scale;
        var tuning = GameplayConfiguration.Current;
        const int floor = 120;
        int halfBody = tuning.ActorWidthPixels * scale / 2;
        int halfDamage = halfBody - tuning.ArrowDamageInsetPixels * scale;
        int halfPickup = halfBody + tuning.ArrowPickupPaddingPixels * scale;
        const int seamX = 319 * scale;
        int y = (floor - tuning.ActorHeightPixels / 2) * scale;

        static CoopWorld AtSeam()
        {
            var world = new CoopWorld(GameplayConfiguration.Current, solo: true);
            world.Actors[0].X = seamX;
            world.Actors[0].Y = floor * scale;
            for (int i = CoopWorld.GroundEnemy; i < world.Actors.Length; i++)
                world.Actors[i].Respawn = int.MaxValue;
            return world;
        }

        void ArrowAt(CoopWorld world, int distance, int mode, int vx = 0, int vy = 0)
        {
            int x = (world.Actors[0].X + distance) % (CoopWorld.Width * scale);
            world.Arrows[0] = new CoopWorld.Arrow { X = x, Y = y, Owner = 2, Mode = mode, Rest = 12, Vx = vx, Vy = vy };
        }

        var pickup = AtSeam();
        ArrowAt(pickup, halfPickup + tuning.ArrowLengthPixels * scale / 2, 2);
        pickup.Step(0, 0);
        if (pickup.Stats.Pickups != 1 || pickup.Actors[0].Ammo != tuning.StartingArrows + 1)
            throw new InvalidOperationException("Pickup failed at its expanded wrap boundary.");
        if ((pickup.Sounds & WorldSound.Pickup) == 0)
            throw new InvalidOperationException("Arrow pickup did not emit its sound cue.");

        var outside = AtSeam();
        ArrowAt(outside, halfPickup + tuning.ArrowLengthPixels * scale, 2);
        outside.Step(0, 0);
        if (outside.Stats.Pickups != 0)
            throw new InvalidOperationException("An arrow outside pickup range was collected.");

        var miss = AtSeam();
        int fast = tuning.ArrowLaunchSpeed * scale / 60;
        ArrowAt(miss, halfDamage, 1, vy: -fast);
        miss.Step(0, 0);
        if (miss.Arrows[0].Mode != 1 || miss.Stats.Hits != 0)
            throw new InvalidOperationException("Arrow near miss registered damage.");

        var hit = AtSeam();
        ArrowAt(hit, halfDamage - 1, 1, vy: -fast);
        hit.Step(0, 0);
        if (hit.Arrows[0].Mode != 3)
            throw new InvalidOperationException("Arrow just inside the damage box did not register.");

        var dodge = AtSeam();
        ArrowAt(dodge, halfPickup + tuning.ArrowLengthPixels * scale / 2, 1, vx: fast);
        // Hold an active stationary dodge to check the hitbox rather than travel distance.
        dodge.Actors[0].Dash = tuning.DodgeTicks;
        dodge.Actors[0].DashStarted = 0;
        dodge.Actors[0].Previous = (int)CoopInput.Dodge;
        dodge.Step(CoopInput.Dodge, 0);
        if (dodge.Stats.Catches != 1 || dodge.Stats.Hits != 0 || dodge.Actors[0].Ammo != tuning.StartingArrows + 1)
            throw new InvalidOperationException("Active dodge did not catch an arrow on the pickup boundary.");
        if ((dodge.Sounds & WorldSound.Catch) == 0)
            throw new InvalidOperationException("Arrow catch did not emit its sound cue.");
        if (dodge.Impacts.Count != 1 || dodge.Impacts[0].Kind != ImpactKind.Catch || dodge.Impacts[0].Vx != fast)
            throw new InvalidOperationException("Arrow catch did not report its impact direction.");

        var dashPickup = AtSeam();
        ArrowAt(dashPickup, halfPickup - 1, 2);
        dashPickup.Step(CoopInput.Right | CoopInput.Dodge, 0);
        if (dashPickup.Stats.Pickups != 1 || dashPickup.Actors[0].Ammo != tuning.StartingArrows + 1)
            throw new InvalidOperationException("Dashing through a resting arrow did not pick it up.");
        var slow = AtSeam();
        ArrowAt(slow, halfPickup + tuning.ArrowLengthPixels * scale / 2, 1, vx: 1);
        slow.Step(0, 0);
        if (slow.Stats.Pickups != 1 || slow.Stats.Hits != 0 || slow.Actors[0].Shield != 1)
            throw new InvalidOperationException("A slow arrow could not be collected by its shaft.");

        var ricochet = AtSeam();
        ArrowAt(ricochet, 0, 1, vx: fast);
        for (int i = 0; i <= tuning.HitGraceTicks; i++)
            ricochet.Step(0, 0);
        if (ricochet.Actors[0].Shield != 0 || ricochet.Actors[0].Respawn != 0 ||
            ricochet.Arrows[0].Mode != 1 || ricochet.Arrows[0].Vx >= 0 ||
            Math.Abs(ricochet.Arrows[0].Vx) >= fast / 2)
            throw new InvalidOperationException("A shield did not produce a weak ricochet.");
        if ((ricochet.Sounds & WorldSound.Shield) == 0 || (ricochet.Sounds & WorldSound.Hit) != 0)
            throw new InvalidOperationException("Shield absorption emitted the wrong sound cue.");

        var kill = AtSeam();
        kill.Actors[0].Shield = 0;
        ArrowAt(kill, 0, 1, vx: fast);
        for (int i = 0; i <= tuning.HitGraceTicks; i++)
            kill.Step(0, 0);
        if (kill.Actors[0].Respawn == 0 || kill.Arrows[0].Mode != 1 || kill.Arrows[0].Vx != fast)
            throw new InvalidOperationException("A lethal hit did not preserve arrow velocity.");
        Console.WriteLine("Full-body pickup and catch, tip damage, shield ricochet, and lethal pass-through passed.");
    }

    private static void CheckTeamDamageAndEnemyInteractions()
    {
        const int scale = CoopWorld.Scale;
        foreach (bool teammateDamage in new[] { true, false })
        {
            var json = JsonSerializer.SerializeToNode(GameplayConfiguration.Current);
            json["TeammateDamage"] = teammateDamage;
            var tuning = json.Deserialize<GameplayTuning>();

            CoopWorld WithArrow(int owner)
            {
                var arena = new CoopWorld(tuning);
                for (int i = CoopWorld.GroundEnemy; i < arena.Actors.Length; i++)
                    arena.Actors[i].Respawn = int.MaxValue;
                arena.Actors[1].X = 215 * scale;
                arena.Actors[1].Y = 100 * scale;
                arena.Arrows[0] = new CoopWorld.Arrow
                {
                    Mode = 1, Owner = owner, X = 215 * scale, Y = 92 * scale,
                    Vx = tuning.ArrowLaunchSpeed * scale / 60, Cleared = 1, Wrapped = 1
                };
                return arena;
            }

            var hit = WithArrow(0);
            var self = WithArrow(1);
            for (int t = 0; t <= tuning.HitGraceTicks; t++)
            {
                hit.Step(0, 0);
                self.Step(0, 0);
            }
            if ((hit.Actors[1].Shield == 0) != teammateDamage || self.Actors[1].Shield != 0)
                throw new InvalidOperationException("Teammate or self-damage did not follow the rules.");

            var catchWorld = WithArrow(0);
            catchWorld.Step(0, CoopInput.Dodge);
            if (catchWorld.Stats.Catches != 1 || catchWorld.Actors[1].Shield == 0)
                throw new InvalidOperationException("Teammate arrow could not be caught.");
        }

        var world = new CoopWorld(GameplayConfiguration.Current, solo: true);
        world.Step(CoopInput.SpawnArcher, 0);
        for (int i = 0; i < world.Actors.Length; i++)
            if (i != CoopWorld.GroundEnemy)
                world.Actors[i].Respawn = int.MaxValue;
        ref var enemy = ref world.Actors[CoopWorld.GroundEnemy];
        enemy.X = 46 * scale;
        enemy.Y = 99 * scale + 1;
        enemy.Vy = scale;
        world.Arrows[0] = new CoopWorld.Arrow { Mode = 2, Owner = 0, X = enemy.X, Y = enemy.Y - 8 * scale, Rest = 12 };
        world.Step(0, 0);
        if (world.Tiles[0].Mode != 1 || world.Stats.Pickups != 1 || enemy.Ammo != world.Tuning.StartingArrows + 1)
            throw new InvalidOperationException("Ground enemy did not trigger terrain or pick up an arrow.");
        world.Tiles[0].Mode = 2;
        world.Tiles[0].Y = enemy.Y - (world.BodyHeight(CoopWorld.GroundEnemy, enemy) + CoopWorld.TileSize) * scale;
        world.Tiles[0].Vy = 2 * scale;
        world.Step(0, 0);
        if (enemy.Respawn == 0)
            throw new InvalidOperationException("Falling terrain did not hurt the enemy.");
        Console.WriteLine("Teammate damage on/off, self-hits, teammate catches, and enemy interactions passed.");
    }

    private static void CheckFallingPlatformCrush()
    {
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true);
        for (int i = 1; i < world.Actors.Length; i++)
            world.Actors[i].Respawn = int.MaxValue;
        world.Actors[0].Shield = 0;
        world.Tiles[0].Mode = 1;
        world.Tiles[0].Timer = 1;
        for (int i = 0; i < 30; i++)
            world.Step(0, 0);
        if (world.Stats.Hits != 0 || world.Actors[0].Respawn != 0)
            throw new InvalidOperationException("Falling with the platform hurt its rider.");
        Console.WriteLine("A falling platform does not hurt an actor falling with it.");
    }

    private static void CheckMovingTerrainAndSpawning()
    {
        const int scale = CoopWorld.Scale;
        var tuning = GameplayConfiguration.Current;
        var world = new CoopWorld(tuning, solo: true);
        for (int i = CoopWorld.GroundEnemy; i < world.Actors.Length; i++)
            if (world.Actors[i].Respawn == 0)
                throw new InvalidOperationException("An enemy spawned by default.");
        world.Step(CoopInput.SpawnFlyer, 0);
        var copy = new CoopWorld(tuning, solo: true);
        copy.Load(world.InitialSnapshot());
        world.Step(CoopInput.SpawnFlyer, 0);
        copy.Step(CoopInput.SpawnFlyer, 0);
        if (world.Stats.Spawned != 1 || !world.InitialSnapshot().AsSpan().SequenceEqual(copy.InitialSnapshot()))
            throw new InvalidOperationException("A held spawn request repeated or diverged after restore.");

        world = new CoopWorld(tuning, solo: true);
        world.Actors[0].X = 45 * scale;
        world.Actors[0].Y = 146 * scale;
        world.Arrows[0] = new CoopWorld.Arrow { Mode = 2, Owner = 0, X = 35 * scale, Y = 150 * scale,
            SupportTile = 3, SupportOffsetX = scale, SupportOffsetY = 4 * scale };
        for (int i = 0; i < 4; i++)
            world.Step(0, 0);
        if (world.Actors[0].X != 47 * scale || world.Arrows[0].X != 37 * scale)
            throw new InvalidOperationException("A moving platform did not carry its rider and arrow.");

        world = new CoopWorld(tuning, solo: true);
        world.Stats.Tick = 140;
        world.Tiles[3].Y = 160 * scale;
        world.Actors[0].X = 160 * scale;
        world.Actors[0].Y = 160 * scale;
        for (int i = 0; i < 10; i++)
            world.Step(0, 0);
        if (world.Stats.Crushed != 1 || world.Actors[0].Respawn == 0)
            throw new InvalidOperationException("A moving platform did not crush its shielded rider against the ceiling.");

        world = new CoopWorld(tuning, solo: true);
        world.Step(CoopInput.SpawnArcher, 0);
        ref var enemy = ref world.Actors[CoopWorld.GroundEnemy];
        enemy.X = 46 * scale;
        enemy.Y = 180 * scale;
        // Start after the horizontal platform has moved clear of the drop lane.
        world.Stats.Tick = 64;
        world.Tiles[2].X = 66 * scale;
        enemy.CatchStop = 8;
        world.Tiles[0].Mode = 2;
        world.Tiles[0].Y = (170 - world.ActorHeight) * scale;
        world.Tiles[0].Vy = 2 * scale;
        for (int i = 0; i < 12; i++)
            world.Step(0, 0);
        if (world.Stats.Crushed != 1 || enemy.Respawn != int.MaxValue ||
            world.Tiles[0].Mode != 3 || world.Stats.BrokenTiles == 0)
            throw new InvalidOperationException("A falling platform did not crush its target and break against the floor.");
        for (int i = 0; i < 150; i++)
            world.Step(0, 0);
        if (enemy.Respawn != int.MaxValue)
            throw new InvalidOperationException("A single-life enemy respawned.");
        Console.WriteLine("Moving platforms, crushes, falling-block impacts, and single-life spawn rollback checks passed.");
    }

    private static void CheckPermanentTerrainRemoval()
    {
        const int scale = CoopWorld.Scale;
        foreach (bool solo in new[] { true, false })
        {
            var world = new CoopWorld(GameplayConfiguration.Current, solo);
            for (int i = 1; i < world.Actors.Length; i++)
                world.Actors[i].Respawn = int.MaxValue;

            ref var player = ref world.Actors[0];
            player.X = 46 * scale;
            player.Y = 96 * scale + 1;
            for (int tick = 0; tick < 30 && world.Tiles[0].Mode == 0; tick++)
                world.Step(0, 0);
            if (world.Tiles[0].Mode != 1 || player.Y >= world.Tiles[0].Y)
                throw new InvalidOperationException("A fractional landing did not arm the falling platform.");

            player.X = 160 * scale;
            player.Y = 130 * scale;
            for (int hit = 0; hit < 3; hit++)
            {
                world.Arrows[hit] = new CoopWorld.Arrow
                    { Mode = 1, Owner = 0, X = 107 * scale, Y = (82 + hit * 6) * scale, Vx = 4 * scale };
                world.Step(0, 0);
            }
            for (int tick = 0; tick < 120 && world.Tiles[0].Mode != 3; tick++)
                world.Step(0, 0);
            if (world.Tiles[0].Mode != 3 || world.Tiles[1].Mode != 3 || world.Stats.FallenTiles != 1)
                throw new InvalidOperationException("Falling and breakable platforms were not removed.");

            player.Respawn = world.Tick + 1;
            var restored = new CoopWorld(GameplayConfiguration.Current, solo);
            restored.Load(world.InitialSnapshot());
            for (int tick = 0; tick < 360; tick++)
            {
                world.Step(0, 0);
                restored.Step(0, 0);
                if (world.Tiles[0].Mode != 3 || world.Tiles[1].Mode != 3 ||
                    !world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
                    throw new InvalidOperationException("Removed terrain respawned or diverged after rollback.");
            }
            if (world.Stats.Respawns == 0)
                throw new InvalidOperationException("Terrain check did not exercise a player respawn.");
        }
        Console.WriteLine("Falling and breakable platforms stay gone after player respawn and rollback in solo and co-op.");
    }

    private static void CheckArrowSupports()
    {
        const int scale = CoopWorld.Scale;
        foreach (bool solo in new[] { true, false })
        {
            CoopWorld Arena()
            {
                var arena = new CoopWorld(GameplayConfiguration.Current, solo) { Seeking = false };
                for (int i = 0; i < arena.Actors.Length; i++)
                    arena.Actors[i].Respawn = int.MaxValue;
                return arena;
            }

            var world = Arena();
            world.Arrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 0, X = 45 * scale, Y = 97 * scale, Vy = 4 * scale };
            world.Step(0, 0);
            var attached = world.Arrows[0];
            if (attached.Mode != 2 || attached.SupportTile != 1)
                throw new InvalidOperationException("Arrow failed to attach to the falling platform.");

            world.Tiles[0].Mode = 1;
            world.Tiles[0].Timer = 1;
            var replay = Arena();
            replay.Load(world.InitialSnapshot());
            for (int i = 0; i < 120; i++)
            {
                world.Step(0, 0);
                replay.Step(0, 0);
                if (!world.InitialSnapshot().AsSpan().SequenceEqual(replay.InitialSnapshot()))
                    throw new InvalidOperationException("Restored arrow attachment diverged.");
                var tile = world.Tiles[0];
                var arrow = world.Arrows[0];
                if (tile.Mode == 3)
                {
                    if (arrow.Mode != 1 || arrow.SupportTile != 0 || arrow.Vx != 0 || arrow.Vy != 0)
                        throw new InvalidOperationException("Arrow failed to drop when its platform disappeared.");
                    world.Step(0, 0);
                    if (world.Arrows[0].Vy <= 0)
                        throw new InvalidOperationException("Released arrow did not resume falling.");
                    break;
                }
                if (i == 119 || arrow.Mode != 2 || arrow.Y != tile.Y + attached.SupportOffsetY)
                    throw new InvalidOperationException("Arrow failed to follow the falling platform.");
            }

            world = Arena();
            for (int hit = 0; hit < 3; hit++)
            {
                world.Arrows[hit] = new CoopWorld.Arrow
                    { Mode = 1, Owner = 0, X = 107 * scale, Y = (82 + hit * 6) * scale, Vx = 4 * scale };
                var restored = Arena();
                restored.Load(world.InitialSnapshot());
                world.Step(0, 0);
                restored.Step(0, 0);
                bool shatters = hit == 2;
                if (world.Tiles[1].BreakHits != hit + 1 || world.Tiles[1].Mode != (shatters ? 3 : 0) ||
                    world.Arrows[hit].Mode != (shatters ? 1 : 2) ||
                    world.Stats.BrokenTiles != (shatters ? 1 : 0) ||
                    world.Impacts.Count(e => e.Kind == ImpactKind.BreakableShatter) != (shatters ? 1 : 0) ||
                    !world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
                    throw new InvalidOperationException($"Breakable block hit {hit + 1} failed: hits={world.Tiles[1].BreakHits}, block={world.Tiles[1].Mode}, arrow={world.Arrows[hit].Mode}, broken={world.Stats.BrokenTiles}.");
            }
            if (world.Arrows[2].Vx != 0)
                throw new InvalidOperationException("Arrow failed to drop when it broke terrain.");
            world.Step(0, 0);
            if (world.Arrows[0].SupportTile != 0 || world.Arrows[0].Mode != 1 || world.Arrows[2].Vy <= 0)
                throw new InvalidOperationException("Arrows did not fall after breaking terrain.");
        }
        Console.WriteLine("Solo and co-op platform attachment, three-hit breakable blocks, arrow drops, and rollback restore checks passed.");
    }

    private static void CheckMatchToken(Guid token)
    {
        var wire = new PacketLoop();
        using var framed = new MatchDatagrams(wire, token);
        framed.Send(new byte[] { 13, 27 }, 2);
        byte[] valid = wire.Packet;
        int deliveries = 0;
        void OnPacket(IntPtr data, int size)
        {
            if (size != 2 || System.Runtime.InteropServices.Marshal.ReadByte(data, 1) != 27)
                throw new InvalidOperationException("Match datagram was decoded incorrectly.");
            deliveries++;
        }
        framed.Receive(OnPacket);
        wire.Packet = (byte[])valid.Clone();
        wire.Packet[0] ^= 1;
        framed.Receive(OnPacket);
        wire.Packet = valid[..16];
        framed.Receive(OnPacket);
        if (deliveries != 1)
            throw new InvalidOperationException("Stale or empty match datagram was accepted.");
    }

    private sealed class PacketLoop : IRollbackTransport
    {
        public byte[] Packet;
        public string Failure => null;
        public void Send(byte[] packet, int length) => Packet = packet[..length];
        public unsafe void Receive(Action<IntPtr, int> receiver)
        {
            fixed (byte* data = Packet)
                receiver((IntPtr)data, Packet.Length);
        }
        public void Dispose() {}
    }

    private static void Peer(int slot, ushort port, string remote, int ticks, string output, bool managed, int delayMs, byte inputDelay, byte prediction, bool negotiate, ArenaDefinition arena)
    {
        ReadyCheck check = null;
        GekkoSession OpenAfterReady()
        {
            ulong peer = (ulong)(2 - slot);
            IRollbackTransport wire = new LocalUdpDatagrams(port, remote, delayMs);
            if (managed)
                wire = new MatchDatagrams(wire, new Guid("14ff1b9b-628a-4731-9c3b-29d2f9570e2b"));
            check = new ReadyCheck(wire, arena);
            try
            {
                var readyClock = Stopwatch.StartNew();
                int polls = 0;
                while (!check.Ready)
                {
                    if (readyClock.Elapsed.TotalSeconds * 60 < polls)
                    {
                        Thread.Sleep(1);
                        continue;
                    }
                    check.Receive(null);
                    if (check.Failure is { } failure)
                        throw new InvalidOperationException(failure);
                    polls++;
                }
            }
            catch
            {
                check.Dispose();
                throw;
            }
            return GekkoSession.ConnectTransport(slot, peer, managed ? check : new MatchDatagrams(check, check.MatchToken),
                true, check.Profile.Delay, check.Profile.Window, arena);
        }

        using var session = negotiate ? OpenAfterReady() : managed
            ? GekkoSession.ConnectTransport(slot, (ulong)(2 - slot),
                new MatchDatagrams(new LocalUdpDatagrams(port, remote, delayMs),
                    new Guid("14ff1b9b-628a-4731-9c3b-29d2f9570e2b")), true, inputDelay, prediction, arena)
            : delayMs > 0
                ? GekkoSession.ConnectTransport(slot, (ulong)(2 - slot),
                    new LocalUdpDatagrams(port, remote, delayMs), true, inputDelay, prediction, arena)
                : GekkoSession.Connect(slot, port, remote, true, inputDelay, prediction, arena);
        var clock = Stopwatch.StartNew();
        int updates = 0;
        double stalledSince = -1, longestStall = 0;
        while (session.World.Tick < ticks)
        {
            if (clock.Elapsed.TotalSeconds > ticks / 60.0 + 18)
                throw new TimeoutException($"Slot {slot} stalled at tick {session.World.Tick}.");

            if (clock.Elapsed.TotalSeconds * 60 < updates)
            {
                Thread.Sleep(1);
                continue;
            }
            int before = session.World.Tick;
            session.Update(Script(slot, before));
            double now = clock.Elapsed.TotalMilliseconds;
            if (session.Connected && session.World.Tick == before)
            {
                if (stalledSince < 0)
                    stalledSince = now;
            }
            else if (stalledSince >= 0)
            {
                longestStall = Math.Max(longestStall, now - stalledSince);
                stalledSince = -1;
            }
            if (session.Failure != null)
                throw new InvalidOperationException(session.Failure);
            updates++;
        }

        File.WriteAllBytes(output, session.FinishRecording());
        var s = session.Stats;
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            slot, session.InputDelay, session.Prediction, ReadyProfile = check?.ProfileIndex,
            ReadyRtt = check?.Rtt, ReadyLossPercent = check?.Lost / 2.0, tick = session.World.Tick, s.LastPing, s.AveragePing, s.Jitter,
            s.Rollbacks, s.MaxRollback, s.Stalls, LongestStallMs = Math.Round(longestStall, 1)
        }));
    }

    private static void CheckLevelLayouts()
    {
        const int scale = CoopWorld.Scale;
        var tuning = GameplayConfiguration.Current;
        var source = new ArenaDefinition(new ArenaPiece[]
        {
            new(ArenaPieceKind.Player1, 40, 70, 1, 1),
            new(ArenaPieceKind.Player2, 280, 70, 1, 1),
            new(ArenaPieceKind.MovingY, 96, 85, 30, 10, 50),
            new(ArenaPieceKind.Falling, 20, 70, 40, 10),
            new(ArenaPieceKind.MovingY, 240, 75, 30, 10, 20)
        });
        var loaded = LevelFiles.Decode(LevelFiles.Encode(source));
        var world = new CoopWorld(tuning, arena: loaded);
        var restored = new CoopWorld(tuning, arena: source);
        if (!LevelFiles.Fingerprint(source).AsSpan().SequenceEqual(LevelFiles.Fingerprint(loaded)) ||
            world.Actors[0].X != 40 * scale || world.Actors[1].X != 280 * scale)
            throw new InvalidOperationException("Level JSON round trip or player spawns did not match.");
        for (int i = 0; i < 8; i++)
            world.Step(0, 0);
        if (world.Tiles[0].Y != 89 * scale || world.Tiles[2].Y != 79 * scale)
            throw new InvalidOperationException("Both custom moving-platform slots should follow their file paths.");
        restored.Load(world.InitialSnapshot());
        for (int i = 0; i < 90; i++)
        {
            world.Step(0, 0);
            restored.Step(0, 0);
        }
        if (world.Stats.FallenTiles != 1 || !world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
            throw new InvalidOperationException("A falling piece in a custom slot did not survive rollback restoration.");
        Console.WriteLine("Custom level JSON, player spawns, multiple moving platforms and rollback restore passed.");
    }

    private static void CheckFlying3()
    {
        var tuning = GameplayConfiguration.Current;
        foreach (bool solo in new[] { true, false })
        {
            var world = new CoopWorld(tuning, solo);
            world.Step(CoopInput.SpawnArcher | (solo ? CoopInput.SpawnFlying3 : 0),
                solo ? 0 : CoopInput.SpawnFlying3);
            const int id = CoopWorld.Flying3;
            ref var flyer = ref world.Actors[id];
            if (flyer.Respawn != 0 || flyer.Shield != 2 || world.BodyWidth(id) != 36 ||
                world.BodyHeight(id, flyer) != 30 || world.Actors[CoopWorld.GroundEnemy].Ammo != tuning.StartingArrows)
                throw new InvalidOperationException("Flying3 spawn or archer ammo was incorrect.");

            for (int hit = 1; hit <= 3; hit++)
            {
                world.Stats.Tick = Math.Max(world.Tick, flyer.ProtectedUntil);
                world.Arrows[0] = new CoopWorld.Arrow { Mode = 3, Owner = 0, PendingTarget = id,
                    Y = flyer.Y - 4 * CoopWorld.Scale, PendingUntil = world.Tick + 1 };
                var restored = new CoopWorld(tuning, solo);
                restored.Load(world.InitialSnapshot());
                world.Step(0, 0);
                restored.Step(0, 0);
                if (flyer.Shield != Math.Max(0, 2 - hit) || (flyer.Respawn != 0) != (hit == 3) ||
                    world.Arrows[0].Ricochet == 0 ||
                    !world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
                    throw new InvalidOperationException($"Flying3 hit {hit} failed or diverged after restore.");
            }
        }
        foreach (int direction in new[] { -1, 1 })
        {
            const int scale = CoopWorld.Scale, id = CoopWorld.Flying3;
            var world = new CoopWorld(tuning, solo: true) { Seeking = false };
            world.Step(CoopInput.SpawnFlying3, 0);
            ref var flyer = ref world.Actors[id];
            flyer.X = flyer.PatrolX = 160 * scale;
            flyer.Y = flyer.PatrolY = 42 * scale;
            world.Arrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 0, Cleared = 1,
                X = (160 - direction * 26) * scale, Y = 27 * scale,
                Vx = direction * tuning.ArrowLaunchSpeed * scale / 60 };
            ref var arrow = ref world.Arrows[0];
            for (int frame = 0; frame < 8 && arrow.Ricochet == 0; frame++)
                world.Step(0, 0);
            if (flyer.Shield != 1 || arrow.Ricochet == 0 || arrow.Vx * direction >= 0)
                throw new InvalidOperationException("Flying3 did not reflect a live arrow approaching its side.");
            int impactX = arrow.X;
            int bounceSpeed = tuning.ArrowShieldBounceSpeed * scale / 60;
            if (arrow.Vx != -direction * bounceSpeed)
                throw new InvalidOperationException("Flying3's rebound did not use the configured bounce speed.");
            int expectedVx = arrow.Vx, expectedX = impactX;
            for (int frame = 0; frame < 14; frame++)
            {
                expectedVx = expectedVx * (100 - tuning.ArrowBounceHorizontalDragPercent) / 100;
                expectedX += expectedVx;
                world.Step(0, 0);
            }
            if (arrow.Mode == 0 || arrow.X != expectedX || arrow.Vx != expectedVx ||
                arrow.Vy <= 0 || world.Stats.Hits != 1)
                throw new InvalidOperationException("Flying3's rebound did not lose horizontal speed and fall.");
        }
        Console.WriteLine("Archer starting ammo and Flying3 spawn, shields, defeat and restore passed in solo and co-op.");
    }

    private static void CheckRegularArrowFlight()
    {
        const int s = CoopWorld.Scale;
        var tuning = GameplayConfiguration.Current;
        CoopWorld Arena() => new(tuning, solo: true) { Seeking = false };
        CoopWorld.Arrow Shot(int x, int y, int vx, int vy, int owner = 0) =>
            new() { Mode = 1, X = x * s, Y = y * s, Vx = vx * s, Vy = vy * s, Owner = owner, Cleared = 1 };
        static void Require(bool condition, string description)
        {
            if (!condition)
                throw new InvalidOperationException("Regular arrow check failed: " + description);
        }

        var world = Arena();
        world.Arrows[0] = Shot(160, 207, 0, 7, CoopWorld.GroundEnemy);
        world.Arrows[1] = Shot(171, 213, 0, -7);
        world.Step(0, 0);
        Require(world.Arrows[0].Mode == 2 && world.Arrows[1].Mode == 1, "one-way terrain and enemy arrow persistence");
        Require((world.Sounds & WorldSound.Terrain) != 0, "terrain impact sound");
        world.Actors[0].X = 160 * s;
        world.Actors[0].Y = 205 * s;
        world.Actors[0].Ammo = tuning.ArrowInventoryCapacity;
        for (int tick = 0; tick < 15; tick++)
            world.Step(0, 0);
        Require(world.Arrows[0].Mode == 2, "full quiver leaves an embedded arrow in the world");
        world.Actors[0].Ammo--;
        world.Step(0, 0);
        Require(world.Actors[0].Ammo == tuning.ArrowInventoryCapacity && world.Arrows[0].Mode == 0,
            "recovering the embedded enemy arrow");

        world = Arena();
        world.Arrows[0] = Shot(154, 25, 7, 0);
        world.Arrows[1] = Shot(166, 25, -7, 0, CoopWorld.GroundEnemy);
        world.Arrows[2] = Shot(144, 25, 7, 0);
        world.Step(0, 0);
        Require(world.Stats.Tinks == 1 && world.Arrows[0].Vx < 0 && world.Arrows[1].Vx > 0 &&
            world.Arrows[2].Ricochet == 0, "swept head-on tink and independent follow-up shot");
        Require((world.Sounds & WorldSound.Tink) != 0, "tink sound");
        Require(world.Arrows[0].DeflectUntil > world.Tick, "harmless grace after tink");
        var tink = new ArenaFeedback(new GameFeelTuning());
        tink.Apply(FeedbackFrame.Capture(world));
        var heldArrow = tink.DrawnArrow(0, world.Arrows[0]);
        Require(heldArrow.Vx > 0 && world.Arrows[0].Vx < 0 && tink.Particles.Count == 10,
            "tink holds the incoming sprite while physics deflects the live arrow and emits sparks");
        for (int frame = 0; frame < new GameFeelTuning().ClashHoldFrames; frame++)
            tink.Advance();
        Require(tink.DrawnArrow(0, world.Arrows[0]).Vx < 0, "tink pose hold expires");
        int leftBounce = world.Arrows[0].Vx, rightBounce = world.Arrows[1].Vx;
        for (int tick = 0; tick < 14; tick++)
        {
            leftBounce = leftBounce * (100 - tuning.ArrowBounceHorizontalDragPercent) / 100;
            rightBounce = rightBounce * (100 - tuning.ArrowBounceHorizontalDragPercent) / 100;
            world.Step(0, 0);
        }
        Require(world.Arrows[0].Vx == leftBounce && world.Arrows[1].Vx == rightBounce &&
            world.Arrows[0].Vy > 0 && world.Arrows[1].Vy > 0, "both tink arrows lose horizontal speed and fall");
        for (int tick = 0; tick < 60 && world.Arrows[0].Harmless > 0 && world.Arrows[0].Mode == 1; tick++)
            world.Step(0, 0);
        Require(world.Arrows[0].Mode == 1 && world.Arrows[0].Harmless == 0 &&
            world.Arrows[0].Vy * 60 >= tuning.ArrowDeflectionLethalFallSpeed * s, $"gravity naturally rearms a high tink ({world.Arrows[0].Mode}, {world.Arrows[0].X / s}, {world.Arrows[0].Y / s}, {world.Arrows[0].Harmless}, {world.Arrows[0].Vy})");
        // Use the same deflection state on a clear falling approach to a living target.
        var falling = Arena();
        falling.Actors[0].Respawn = int.MaxValue;
        falling.Step(CoopInput.SpawnFlyer, 0);
        ref var flyer = ref falling.Actors[CoopWorld.FirstFlyer];
        flyer.X = flyer.PatrolX = 150 * s;
        flyer.Y = flyer.PatrolY = 202 * s;
        var spent = world.Arrows[0];
        spent.X = (150 + 7) * s;
        spent.Y = 174 * s;
        spent.Vx = -s;
        spent.Vy = 3 * s;
        spent.DeflectUntil = falling.Tick;
        falling.Arrows[0] = spent;
        for (int tick = 0; tick < 10 && flyer.Respawn == 0; tick++)
            falling.Step(0, 0);
        Require(flyer.Respawn != 0, "a rearmed falling tink can kill");

        world = Arena();
        world.Step(CoopInput.SpawnFlyer, 0);
        world.Step(0, 0);
        world.Step(CoopInput.SpawnFlyer, 0);
        for (int id = CoopWorld.FirstFlyer; id < CoopWorld.Flying3; id++)
        {
            ref var light = ref world.Actors[id];
            light.X = light.PatrolX = (143 + (id - CoopWorld.FirstFlyer) * 20) * s;
            light.Y = light.PatrolY = 37 * s;
        }
        world.Arrows[0] = Shot(133, 31, 7, 0);
        for (int tick = 0; tick < 6; tick++)
            world.Step(0, 0);
        Require(world.Stats.Hits == 2 && world.Arrows[0].Mode == 1 && world.Arrows[0].Vx == 7 * s,
            "two light flyers pierced by the same arrow");

        world = Arena();
        world.Step(CoopInput.SpawnFlying3, 0);
        ref var boss = ref world.Actors[CoopWorld.Flying3];
        boss.X = boss.PatrolX = 161 * s;
        boss.Y = boss.PatrolY = 42 * s;
        boss.Shield = 0;
        boss.ProtectedUntil = world.Tick + tuning.ShieldProtectionTicks + 2;
        world.Arrows[1] = Shot(boss.X / s - 20, boss.Y / s - 6, 7, 0);
        world.Step(0, 0);
        Require(world.Arrows[1].Ricochet != 0 && boss.Respawn == 0 && world.Stats.Hits == 0,
            "post-shield protection blocks body hits");
        boss.ProtectedUntil = world.Tick;
        world.Arrows[2] = Shot(boss.X / s - 20, boss.Y / s - 6, 7, 0);
        world.Step(0, 0);
        Require(world.Arrows[2].Ricochet != 0 && boss.Respawn != 0 && world.Stats.Hits == 1,
            "a body hit defeats Flying3 after both shields break");
        foreach (var (direction, x, y) in new[]
        {
            (CoopInput.Up, 0, -1), (CoopInput.Down, 0, 1), (CoopInput.Left, -1, 0), (CoopInput.Right, 1, 0),
            (CoopInput.Up | CoopInput.Left, -1, -1), (CoopInput.Up | CoopInput.Right, 1, -1),
            (CoopInput.Down | CoopInput.Left, -1, 1), (CoopInput.Down | CoopInput.Right, 1, 1)
        })
        {
            foreach (int heldFrames in new[] { 1, 12 })
            {
                world = Arena();
                world.Actors[0].X = 160 * s;
                world.Actors[0].Y = 34 * s;
                for (int frame = 0; frame < heldFrames; frame++)
                    world.Step(direction | CoopInput.Shoot, 0);
                Require(world.Stats.Shots == 0, "holding aim does not fire");
                world.Step(0, 0);
                var launch = world.Arrows[0];
                int speed = tuning.ArrowLaunchSpeed * s / 60;
                if (x != 0 && y != 0)
                    speed = speed * 181 / 256;
                Require(launch.Vx == speed * x && launch.Vy == speed * y &&
                    launch.Cleared != 0 && world.Stats.Shots == 1 &&
                    world.Actors[0].Ammo == tuning.StartingArrows - 1, "eight-way, charge-independent muzzle launch");
                Require((world.Sounds & WorldSound.Bow) != 0, "bow release sound");
            }
        }

        foreach (bool blocked in new[] { true, false })
        {
            world = Arena();
            world.Seeking = true;
            world.Step(CoopInput.SpawnFlyer, 0);
            ref var seekTarget = ref world.Actors[CoopWorld.FirstFlyer];
            seekTarget.X = seekTarget.PatrolX = (blocked ? 125 : 161) * s;
            seekTarget.Y = seekTarget.PatrolY = (blocked ? 65 : 45) * s;
            world.Arrows[0] = blocked ? Shot(90, 44, 3, 0) : Shot(130, 25, 3, 0);
            world.Arrows[0].Age = tuning.ArrowBurstTicks;
            world.Step(0, 0);
            Require((world.Arrows[0].SeekTarget == CoopWorld.FirstFlyer + 1) == !blocked,
                "seeking acquires a nearby target only with a clear path");
        }
        Console.WriteLine("Regular arrow launch, seeking, terrain, full inventory, tinks, rearming, light pierce and Flying3 body hits passed.");
    }

    private static CoopInput Script(int slot, int tick)
    {
        if (tick < 140)
        {
            if (slot == 0 && tick == 18)
                return CoopInput.SpawnArcher;
            if (slot == 1 && tick == 25)
                return CoopInput.SpawnFlyer;
            if (slot == 1 && tick == 125)
                return CoopInput.SpawnFlying3;
            // The first archer starts over the falling platform. Embed a shot before it releases.
            if (slot == 0 && tick < 3)
                return CoopInput.Down | CoopInput.Shoot;
            if (slot == 0 && tick is >= 4 and < 9)
                return CoopInput.Right | (tick == 4 ? CoopInput.Dodge : 0);
            if (slot == 1 && tick is >= 5 and < 16)
                return CoopInput.Right | CoopInput.Shoot;
            if (slot == 0 && tick is >= 9 and < 14)
                return CoopInput.Right | CoopInput.Up | CoopInput.Shoot;
            if (slot == 1 && tick is >= 67 and < 87)
                return CoopInput.Left | CoopInput.Jump;
            return 0;
        }

        int phase = (tick + slot * 27) % 125;
        CoopInput direction = ((tick + slot * 117) / 110) % 2 == 0 ? CoopInput.Right : CoopInput.Left;
        if (phase is >= 21 and < 32 or >= 85 and < 100)
            return direction | CoopInput.Shoot | (phase < 32 ? CoopInput.Up : 0);
        if (phase is >= 2 and < 18 or >= 65 and < 78)
            return direction | CoopInput.Jump;
        if (phase is 46 or 107)
            return direction | CoopInput.Dodge;
        if (phase is 47 or 108)
            return direction | CoopInput.DodgeAlt | (phase == 47 ? CoopInput.Jump : 0);
        return phase < 112 ? direction : 0;
    }

    private static void Verify(string input, string output, bool requireCoverage)
    {
        byte[] bytes = File.ReadAllBytes(input);
        if (PracticeReplay.IsPractice(bytes))
        {
            PracticeReplay.Verify(bytes, output);
            return;
        }
        using var replay = GekkoSession.Replay(bytes);
        using var log = new StreamWriter(output);
        int expectedFrame = 0;
        int platformArrowDrops = 0;
        var previousSupports = new int[CoopWorld.ArrowCapacity];
        var confirmedWorld = new CoopWorld(GameplayConfiguration.Current, arena: replay.World.Arena);
        while (!replay.Finished)
        {
            replay.Update(0, (frame, state) =>
            {
                if (frame != expectedFrame++)
                    throw new InvalidOperationException($"Missing confirmed checksum before frame {frame}.");
                confirmedWorld.Load(state);
                for (int i = 0; i < previousSupports.Length; i++)
                {
                    var arrow = confirmedWorld.Arrows[i];
                    int previousSupport = previousSupports[i];
                    if (previousSupport != 0 && arrow.Mode == 1 && arrow.SupportTile == 0 &&
                        confirmedWorld.Tiles[previousSupport - 1].Mode == 3)
                        platformArrowDrops++;
                    previousSupports[i] = arrow.SupportTile;
                }
                log.WriteLine(frame.ToString(CultureInfo.InvariantCulture) + " " +
                    Convert.ToHexString(SHA256.HashData(state)) + " " + Convert.ToHexString(state));
            });
            if (replay.Failure != null)
                throw new InvalidOperationException(replay.Failure);
            if (replay.World.Tick > 1_000_000)
                throw new InvalidOperationException("Unexpectedly long replay.");
        }
        var s = confirmedWorld.Stats;
        Console.WriteLine(JsonSerializer.Serialize(new {
            verified = expectedFrame, platformArrowDrops, s.Hits, s.Shots, s.EnemyShots, s.BrokenTiles, s.FallenTiles, s.Wraps,
            s.Respawns, s.Stomps, s.Catches, s.Tinks, s.Pickups, s.Crushed, s.Spawned
        }));
        if (expectedFrame == 0 || expectedFrame != confirmedWorld.Tick)
            throw new InvalidOperationException("Replay has no usable confirmed checksum history.");
        if (requireCoverage && (expectedFrame < 200 || s.Shots == 0 || s.Spawned < 2 ||
            s.BrokenTiles == 0 || s.FallenTiles == 0 || s.Wraps == 0 || platformArrowDrops == 0))
            throw new InvalidOperationException("Replay did not exercise the required co-op events.");
    }
}
