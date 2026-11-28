using System;
using System.Collections.Generic;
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
                    Array.IndexOf(args, "--ready-check") >= 0, ReadLevel(args),
                    ReadOption(args, "--players", 2), Array.IndexOf(args, "--wave-fixture") >= 0);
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
        var start = new SteamStart(new Guid("14ff1b9b-628a-4731-9c3b-29d2f9570e2b"), new ulong[] { 10, 20, 30, 40 });
        if (!SteamStart.TryParse(start.ToString(), out var parsed) || parsed.Token != start.Token ||
            !parsed.Matches(start.Roster) || parsed.Matches(new ulong[] { 20, 10, 30, 40 }) ||
            SteamStart.TryParse($"{start.Token:N}:10:10", out _) || SteamStart.TryParse("invalid", out _))
            throw new InvalidOperationException("Steam start record did not validate slots.");
        CheckMatchToken(start.Token);
        CheckSteamLevelSelection();
        CheckLevelLayouts();
        CheckArenaPresentation();
        CheckWideArenaWrap();
        CheckSpawnFacing();
        CheckEnemyWaves();
        CheckFeatherPickup();
        CheckFlyerBullets();
        CheckMoonGlassAndCrusher();
        CheckHostInput();
        CheckSoundTimeline();
        CheckArenaFeedback();
        CheckPlaygroundTools();
        CheckArrowTuning();
        CheckArrowSupports();
        CheckPermanentTerrainRemoval();
        CheckFallingPlatformCrush();
        CheckMovingTerrainAndSpawning();
        CheckBellEye();
        CheckRegularArrowFlight();
        CheckArrowAssist();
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

    private static void CheckWideArenaWrap()
    {
        const int s = CoopWorld.Scale;
        var arena = new ArenaDefinition(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1, 100, 60, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2, 200, 60, 1, 1)
        });
        foreach (int direction in new[] { -1, 1 })
        {
            var world = new CoopWorld(GameplayConfiguration.Current, arena: arena) { Seeking = false };
            int edge = direction > 0 ? CoopWorld.Width * s - s : s;
            world.Actors[0].X = edge;
            world.Arrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 1, X = edge, Y = 130 * s, Vx = direction * 3 * s };
            var restored = new CoopWorld(GameplayConfiguration.Current, arena: arena) { Seeking = false };
            restored.Load(world.InitialSnapshot());
            CoopInput dodge = CoopInput.Dodge | (direction > 0 ? CoopInput.Right : CoopInput.Left);
            for (int tick = 0; tick < 24; tick++)
            {
                world.Step(tick == 0 ? dodge : 0, 0);
                restored.Step(tick == 0 ? dodge : 0, 0);
                if (tick == 0)
                {
                    bool Across(int x) => direction > 0 ? x < 8 * s : x >= (CoopWorld.Width - 8) * s;
                    if (world.Stats.Wraps == 0 || world.Arrows[0].Wrapped == 0 ||
                        !Across(world.Actors[0].X) || !Across(world.Arrows[0].X))
                        throw new InvalidOperationException("Player and arrow did not cross the new horizontal wrap seam.");
                }
                if (!world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
                    throw new InvalidOperationException($"Wide-arena rollback diverged on wrap step {tick + 1}.");
            }
        }
        Console.WriteLine("Players and arrows crossed the 420-pixel seam in both directions with byte-identical rollback.");
    }

    private static void CheckSteamLevelSelection()
    {
        var arena = ArenaDefinition.Default;
        var pve = new LevelFile("world1", "world1-1", arena);
        var pvp = pve with { Arena = new ArenaDefinition(arena.Pieces.ToArray(), pvp: true) };
        var edited = pve with { Arena = new ArenaDefinition(arena.Pieces.ToArray()
            .Append(new ArenaPiece(ArenaPieceKind.Solid, 40, 200, 10, 10))) };
        var guestCopy = pve with { Arena = LevelFiles.Decode(LevelFiles.Encode(arena)) };
        string host = SteamLevelSelection.Encode(pve);
        string lf = LevelFiles.Encode(arena).ReplaceLineEndings("\n");
        string crlf = lf.ReplaceLineEndings("\r\n");
        byte[] windowsHash = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(crlf));
        if (!LevelFiles.Fingerprint(LevelFiles.Decode(lf)).AsSpan().SequenceEqual(windowsHash) ||
            !LevelFiles.Fingerprint(LevelFiles.Decode(crlf)).AsSpan().SequenceEqual(windowsHash))
            throw new InvalidOperationException("The level fingerprint must match the Windows wire format on every platform.");
        if (SteamLevelSelection.Resolve(host, new[] { pvp, guestCopy }, out var matchingError) != guestCopy ||
            matchingError != null ||
            SteamLevelSelection.Resolve(host, new[] { edited }, out var changedError) != null ||
            !changedError.StartsWith("LEVEL FILE DIFFERS:", StringComparison.Ordinal) ||
            SteamLevelSelection.Resolve(host, new[] { pvp }, out var missingError) != null ||
            !missingError.StartsWith("LEVEL MISSING:", StringComparison.Ordinal))
            throw new InvalidOperationException("Steam level selection did not distinguish mode, key, and layout.");
        if (SteamLevelSelection.Resolve("", new[] { guestCopy }, out var waiting) != null ||
            waiting != "WAITING FOR THE HOST TO SELECT A LEVEL")
            throw new InvalidOperationException("An invite must wait until the host advertises a level.");
        Console.WriteLine("Steam guest level selection and missing or different level diagnostics passed.");
        foreach (var level in LevelFiles.List().Where(level => level.Arena != null))
            Console.WriteLine($"Steam level fingerprint: {SteamLevelSelection.Encode(level)}");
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

    private static void CheckArrowTuning()
    {
        var tuning = GameplayConfiguration.Current;
        var world = new CoopWorld(GameplayConfiguration.Current);
        world.Arrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 0, X = 130 * CoopWorld.Scale,
            Y = 225 * CoopWorld.Scale, Vx = 1 };
        for (int i = 0; i < tuning.Arrows.ArrowBurstTicks; i++)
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
            Y = archer.Y - 6 * CoopWorld.Scale, Vx = tuning.Arrows.ArrowLaunchSpeed * CoopWorld.Scale / 60 };
        world.Step(CoopInput.Right | CoopInput.Dodge, 0);
        archer = world.Actors[0];
        if (world.Stats.Catches != 1 || archer.Vx != 0 || archer.Vy != 0 ||
            archer.Ammo != tuning.Player.StartingArrows + 1 || archer.CatchStop != tuning.Player.CatchStopTicks)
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
                    if (arrow.Mode != 0 && CoopWorld.IsFlyer(patrol.Actors[arrow.Owner].Kind))
                        throw new InvalidOperationException("A flyer used the arrow pool.");
            }
            if (patrol.Stats.EnemyShots != 1 ||
                (patrol.Actors[CoopWorld.FirstFlyer].X == first.X && patrol.Actors[CoopWorld.FirstFlyer].Y == first.Y) ||
                (patrol.Actors[CoopWorld.FirstFlyer + 1].X == second.X && patrol.Actors[CoopWorld.FirstFlyer + 1].Y == second.Y))
                throw new InvalidOperationException("Expected two moving flyers and one Archer shot during the first 60 ticks.");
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
        int halfBody = tuning.Player.ActorWidthPixels * scale / 2;
        int halfDamage = halfBody - tuning.Arrows.ArrowDamageInsetPixels * scale;
        int halfPickup = halfBody + tuning.Arrows.ArrowPickupPaddingPixels * scale;
        const int seamX = (CoopWorld.Width - 1) * scale;
        int y = (floor - tuning.Player.ActorHeightPixels / 2) * scale;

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
        ArrowAt(pickup, halfPickup + tuning.Arrows.ArrowLengthPixels * scale / 2, 2);
        pickup.Step(0, 0);
        if (pickup.Stats.Pickups != 1 || pickup.Actors[0].Ammo != tuning.Player.StartingArrows + 1)
            throw new InvalidOperationException("Pickup failed at its expanded wrap boundary.");
        if ((pickup.Sounds & WorldSound.Pickup) == 0)
            throw new InvalidOperationException("Arrow pickup did not emit its sound cue.");

        var outside = AtSeam();
        ArrowAt(outside, halfPickup + tuning.Arrows.ArrowLengthPixels * scale, 2);
        outside.Step(0, 0);
        if (outside.Stats.Pickups != 0)
            throw new InvalidOperationException("An arrow outside pickup range was collected.");

        var miss = AtSeam();
        int fast = tuning.Arrows.ArrowLaunchSpeed * scale / 60;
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
        ArrowAt(dodge, halfPickup + tuning.Arrows.ArrowLengthPixels * scale / 2, 1, vx: fast);
        // Hold an active stationary dodge to check the hitbox rather than travel distance.
        dodge.Actors[0].Dash = tuning.Player.DodgeTicks;
        dodge.Actors[0].DashStarted = 0;
        dodge.Actors[0].Previous = (int)CoopInput.Dodge;
        dodge.Step(CoopInput.Dodge, 0);
        if (dodge.Stats.Catches != 1 || dodge.Stats.Hits != 0 || dodge.Actors[0].Ammo != tuning.Player.StartingArrows + 1)
            throw new InvalidOperationException("Active dodge did not catch an arrow on the pickup boundary.");
        if ((dodge.Sounds & WorldSound.Catch) == 0)
            throw new InvalidOperationException("Arrow catch did not emit its sound cue.");
        if (dodge.Impacts.Count != 1 || dodge.Impacts[0].Kind != ImpactKind.Catch || dodge.Impacts[0].Vx != fast)
            throw new InvalidOperationException("Arrow catch did not report its impact direction.");

        if (tuning.Player.CatchStopTicks > 1)
        {
            ArrowAt(dodge, 0, 1, vx: fast);
            int shield = dodge.Actors[0].Shield;
            int ammo = dodge.Actors[0].Ammo;
            var restored = AtSeam();
            restored.Load(dodge.InitialSnapshot());
            dodge.Step(0, 0);
            restored.Step(0, 0);
            if (dodge.Arrows[0].Ricochet == 0 || dodge.Arrows[0].Vx >= 0 ||
                dodge.Actors[0].Shield != shield || dodge.Actors[0].Ammo != ammo ||
                dodge.Stats.Catches != 1 || dodge.Stats.Hits != 0 ||
                !dodge.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
                throw new InvalidOperationException("An arrow during catch-stop did not ricochet safely after rollback.");
        }

        var fullDodge = AtSeam();
        fullDodge.Actors[0].Ammo = tuning.Player.ArrowInventoryCapacity;
        fullDodge.Actors[0].Dash = tuning.Player.DodgeTicks;
        ArrowAt(fullDodge, 0, 1, vx: fast);
        fullDodge.Step(0, 0);
        if (fullDodge.Arrows[0].Ricochet == 0 || fullDodge.Stats.Hits != 0 || fullDodge.Stats.Catches != 0)
            throw new InvalidOperationException("An arrow did not bounce off an active dash with a full quiver.");

        var volley = AtSeam();
        for (int i = 0; i < 2; i++)
            volley.Arrows[i] = new CoopWorld.Arrow
            {
                Mode = 3, Owner = CoopWorld.GroundEnemy, X = seamX, Y = y, Vx = fast,
                PendingTarget = 0, PendingUntil = volley.Tick + tuning.Player.HitGraceTicks + 1
            };
        var volleyRestored = AtSeam();
        volleyRestored.Load(volley.InitialSnapshot());
        volley.Step(CoopInput.Dodge, 0);
        volleyRestored.Step(CoopInput.Dodge, 0);
        if (volley.Stats.Catches != 1 || volley.Stats.Hits != 0 || volley.Actors[0].Shield != 1 ||
            volley.Arrows[0].Mode != 0 || volley.Arrows[1].Ricochet != 1 ||
            !volley.InitialSnapshot().AsSpan().SequenceEqual(volleyRestored.InitialSnapshot()))
            throw new InvalidOperationException("A late catch did not safely resolve the rest of its pending volley.");

        var returning = AtSeam();
        returning.Actors[0].X = 2 * scale;
        returning.Arrows[0] = new CoopWorld.Arrow
            { Mode = 1, Owner = 0, Cleared = 1, X = CoopWorld.Width * scale - 1, Y = y, Vx = fast };
        returning.Step(0, 0);
        if (returning.Arrows[0].Wrapped != 1 || tuning.Arrows.ArrowSelfDamage && returning.Arrows[0].Mode != 3)
            throw new InvalidOperationException("A returning arrow did not cross the seam with the expected self-hit rules.");

        var dashPickup = AtSeam();
        ArrowAt(dashPickup, halfPickup - 1, 2);
        dashPickup.Step(CoopInput.Right | CoopInput.Dodge, 0);
        if (dashPickup.Stats.Pickups != 1 || dashPickup.Actors[0].Ammo != tuning.Player.StartingArrows + 1)
            throw new InvalidOperationException("Dashing through a resting arrow did not pick it up.");
        var slow = AtSeam();
        ArrowAt(slow, halfPickup + tuning.Arrows.ArrowLengthPixels * scale / 2, 1, vx: 1);
        slow.Step(0, 0);
        if (slow.Stats.Pickups != 1 || slow.Stats.Hits != 0 || slow.Actors[0].Shield != 1)
            throw new InvalidOperationException("A slow arrow could not be collected by its shaft.");

        var ricochet = AtSeam();
        ArrowAt(ricochet, 0, 1, vx: fast);
        for (int i = 0; i <= tuning.Player.HitGraceTicks; i++)
            ricochet.Step(0, 0);
        if (ricochet.Actors[0].Shield != 0 || ricochet.Actors[0].Respawn != 0 ||
            ricochet.Arrows[0].Mode != 1 || ricochet.Arrows[0].Vx >= 0 ||
            Math.Abs(ricochet.Arrows[0].Vx) >= fast / 2 ||
            ricochet.Arrows[0].Vy != -tuning.Arrows.ArrowShieldHopSpeed * scale / 60 ||
            ricochet.Actors[0].Vx != fast * tuning.Player.ShieldRecoilPercent / 100 ||
            ricochet.Actors[0].Vy != -tuning.Player.ShieldRecoilLiftSpeed * scale / 60)
            throw new InvalidOperationException("A shield did not produce a weak ricochet.");
        if ((ricochet.Sounds & WorldSound.Shield) == 0 || (ricochet.Sounds & WorldSound.Hit) != 0)
            throw new InvalidOperationException("Shield absorption emitted the wrong sound cue.");

        if (ricochet.Actors[0].ProtectedUntil > ricochet.Tick + 1)
        {
            int hits = ricochet.Stats.Hits;
            ArrowAt(ricochet, 0, 1, vx: fast);
            ricochet.Step(0, 0);
            if (ricochet.Arrows[0].Ricochet != 1 || ricochet.Stats.Hits != hits ||
                ricochet.Actors[0].Respawn != 0)
                throw new InvalidOperationException("An arrow during shield grace did not ricochet immediately.");
        }

        var kill = AtSeam();
        kill.Actors[0].Shield = 0;
        ArrowAt(kill, 0, 1, vx: fast);
        for (int i = 0; i <= tuning.Player.HitGraceTicks; i++)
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
            var preset = GameplayConfiguration.Current;
            var tuning = preset with { Arrows = preset.Arrows with { TeammateDamage = teammateDamage } };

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
                    Vx = tuning.Arrows.ArrowLaunchSpeed * scale / 60, Cleared = 1, Wrapped = 1
                };
                return arena;
            }

            var hit = WithArrow(0);
            var self = WithArrow(1);
            for (int t = 0; t <= tuning.Player.HitGraceTicks; t++)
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
        enemy.SpawnUntil = 0;
        enemy.X = 46 * scale;
        enemy.Y = 99 * scale + 1;
        enemy.Vy = scale;
        world.Arrows[0] = new CoopWorld.Arrow { Mode = 2, Owner = 0, X = enemy.X, Y = enemy.Y - 8 * scale, Rest = 12 };
        world.Step(0, 0);
        if (world.Tiles[0].Mode != 1 || world.Stats.Pickups != 1 || enemy.Ammo != world.Tuning.Player.StartingArrows + 1)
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
        var world = new CoopWorld(tuning, solo: true, arena: MovementChecks.FixtureArena);
        for (int i = CoopWorld.GroundEnemy; i < world.Actors.Length; i++)
            if (world.Actors[i].Respawn == 0)
                throw new InvalidOperationException("An enemy spawned by default.");
        world.Step(CoopInput.SpawnFlyer, 0);
        var copy = new CoopWorld(tuning, solo: true, arena: MovementChecks.FixtureArena);
        copy.Load(world.InitialSnapshot());
        world.Step(CoopInput.SpawnFlyer, 0);
        copy.Step(CoopInput.SpawnFlyer, 0);
        if (world.Stats.Spawned != 1 || !world.InitialSnapshot().AsSpan().SequenceEqual(copy.InitialSnapshot()))
            throw new InvalidOperationException("A held spawn request repeated or diverged after restore.");

        world = new CoopWorld(tuning, solo: true, arena: MovementChecks.FixtureArena);
        world.Actors[0].X = 45 * scale;
        world.Actors[0].Y = 146 * scale;
        world.Arrows[0] = new CoopWorld.Arrow { Mode = 2, Owner = 0, X = 35 * scale, Y = 150 * scale,
            SupportTile = 3, SupportOffsetX = scale, SupportOffsetY = 4 * scale };
        for (int i = 0; i < 4; i++)
            world.Step(0, 0);
        if (world.Actors[0].X != 47 * scale || world.Arrows[0].X != 37 * scale)
            throw new InvalidOperationException("A moving platform did not carry its rider and arrow.");

        world = new CoopWorld(tuning, solo: true, arena: MovementChecks.FixtureArena);
        world.Stats.Tick = 140;
        world.Tiles[3].Y = 160 * scale;
        world.Actors[0].X = 160 * scale;
        world.Actors[0].Y = 160 * scale;
        for (int i = 0; i < 10; i++)
            world.Step(0, 0);
        if (world.Stats.Crushed != 1 || world.Actors[0].Respawn == 0)
            throw new InvalidOperationException("A moving platform did not crush its shielded rider against the ceiling.");

        world = new CoopWorld(tuning, solo: true, arena: MovementChecks.FixtureArena);
        world.Step(CoopInput.SpawnArcher, 0);
        ref var enemy = ref world.Actors[CoopWorld.GroundEnemy];
        enemy.SpawnUntil = 0;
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
            var world = new CoopWorld(GameplayConfiguration.Current, solo, MovementChecks.FixtureArena);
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
            var restored = new CoopWorld(GameplayConfiguration.Current, solo, MovementChecks.FixtureArena);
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
                var arena = new CoopWorld(GameplayConfiguration.Current, solo, MovementChecks.FixtureArena) { Seeking = false };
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

    private static void CheckFeatherPickup()
    {
        var pieces = new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1, 40, 100, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2, 60, 100, 1, 1),
            new ArenaPiece(ArenaPieceKind.Solid, 0, 100, CoopWorld.Width, 10),
            new ArenaPiece(ArenaPieceKind.Wings, 38, 86, 24, 14),
            new ArenaPiece(ArenaPieceKind.Wings, 100, 86, 15, 14, wave: 1),
            new ArenaPiece(ArenaPieceKind.Flyer, 130, 44, 1, 1),
            new ArenaPiece(ArenaPieceKind.Flyer, 140, 44, 1, 1, wave: 1)
        };
        var disabled = new ArenaDefinition(pieces, pvp: true);
        var enabled = new ArenaDefinition(pieces, pvp: true, wavesEnabled: true);
        if (LevelFiles.Decode(LevelFiles.Encode(disabled)).WavesEnabled ||
            !LevelFiles.Decode(LevelFiles.Encode(enabled)).WavesEnabled ||
            LevelFiles.Fingerprint(disabled).AsSpan().SequenceEqual(LevelFiles.Fingerprint(enabled)) ||
            new CoopWorld(GameplayConfiguration.Current, arena: disabled).Stats.Spawned != 0 ||
            new CoopWorld(GameplayConfiguration.Current, arena: enabled).Stats.Spawned != 1)
            throw new InvalidOperationException("PvP wave toggle did not round trip or control spawning.");
        foreach (bool solo in new[] { false, true })
        {
            var world = new CoopWorld(GameplayConfiguration.Current, solo, enabled);
            var saved = world.InitialSnapshot();
            world.Step(0, 0);
            world.Step(0, 0);
            if (world.HasFeather(0) || world.Actors[0].Wings != 1 || world.Actors[1].Wings != 0)
                throw new InvalidOperationException("The feather did not go to exactly one actor.");
            if ((world.Sounds & WorldSound.PowerUp) == 0 || (world.Sounds & WorldSound.Pickup) != 0)
                throw new InvalidOperationException("Collecting a feather did not play the power-up cue.");
            var consumed = world.InitialSnapshot();
            world.Load(saved);
            if (!world.HasFeather(0))
                throw new InvalidOperationException("Rollback did not restore the feather.");
            world.Step(0, 0);
            world.Step(0, 0);
            if (!world.InitialSnapshot().AsSpan().SequenceEqual(consumed))
                throw new InvalidOperationException("Replaying a feather pickup diverged.");

            while (world.WaveIntroRemaining > 0)
                world.Step(0, 0);
            if (world.HasFeather(1))
                throw new InvalidOperationException("A later-wave feather appeared too early.");
            world.Actors[CoopWorld.FirstFlyer].Respawn = int.MaxValue;
            world.Step(0, 0);
            if (world.Stats.Wave != 2 || world.HasFeather(0) || !world.HasFeather(1))
                throw new InvalidOperationException("Starting a new wave restored a collected feather or hid a newly available one.");

            world.Actors[0].Respawn = world.ActionTick + 1;
            world.Step(0, 0);
            world.Step(0, 0);
            if (world.Actors[0].Respawn != 0 || world.Actors[0].Wings != 0 || world.HasFeather(0) ||
                (world.Sounds & WorldSound.PowerUp) != 0)
                throw new InvalidOperationException("Respawning at a collected feather gave the player wings again.");
        }
        Console.WriteLine("Single-use feathers survived wave transitions, respawn, and rollback in solo and co-op.");
    }

    private static void CheckFlyerBullets()
    {
        const int s = CoopWorld.Scale, flyer = CoopWorld.FirstFlyer;
        var arena = new ArenaDefinition(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1, 100, 100, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2, 220, 100, 1, 1),
            new ArenaPiece(ArenaPieceKind.Solid, 0, 100, CoopWorld.Width, 10),
            new ArenaPiece(ArenaPieceKind.Solid, 110, 80, 10, 20)
        });
        foreach (bool solo in new[] { true, false })
        {
            CoopWorld Create() => new(GameplayConfiguration.Current, solo, arena);
            var world = Create();
            world.Actors[flyer] = new CoopWorld.Actor { Kind = ArenaPieceKind.Flyer, X = 70 * s, Y = 95 * s,
                Health = 1, Facing = -1, FlyerAttackTick = 1 };
            for (int tick = 1; tick <= 15; tick++)
            {
                world.Step(0, 0);
                if (world.Bullets.Any(b => b.Expires != 0))
                    throw new InvalidOperationException("A Flyer fired before the fourth shooting frame.");
            }
            var saved = world.InitialSnapshot();
            world.Step(0, 0);
            var shot = world.Bullets.Single(b => b.Expires != 0);
            if (world.FlyerShotFrame(world.Actors[flyer]) != 3 || shot.X / s != 73 || shot.Y / s != 90 ||
                shot.Vx <= 0 || world.Arrows.Any(a => a.Mode != 0))
                throw new InvalidOperationException("The fourth shooting frame did not release a bullet from the Flyer's eye.");
            var replayed = Create();
            replayed.Load(saved);
            replayed.Step(0, 0);
            if (!world.InitialSnapshot().AsSpan().SequenceEqual(replayed.InitialSnapshot()))
                throw new InvalidOperationException("Rolling back a Flyer shot changed the bullet state.");
            for (int i = 0; i < 12; i++)
                world.Step(0, 0);
            if (world.Bullets.Any(b => b.Expires != 0) || world.Actors[0].Shield != 0 || world.Actors[0].Respawn != 0)
                throw new InvalidOperationException("A shield did not absorb the bullet.");

            CoopWorld Incoming()
            {
                var test = Create();
                test.Bullets[0] = new CoopWorld.Bullet { X = 106 * s, Y = 90 * s, Vx = -3 * s, Expires = 100 };
                return test;
            }

            var dash = Incoming();
            int ammo = dash.Actors[0].Ammo;
            var incoming = dash.InitialSnapshot();
            dash.Step(CoopInput.Dodge | CoopInput.Right, 0);
            if (dash.Bullets[0].Expires != 0 || dash.Actors[0].Shield != 1 || dash.Actors[0].Ammo != ammo ||
                dash.Stats.Hits != 0 || dash.Stats.Catches != 0 || dash.Stats.Pickups != 0)
                throw new InvalidOperationException("Dashing did not destroy the bullet cleanly.");
            var destroyed = dash.InitialSnapshot();
            dash.Load(incoming);
            dash.Step(CoopInput.Dodge | CoopInput.Right, 0);
            if (!dash.InitialSnapshot().AsSpan().SequenceEqual(destroyed))
                throw new InvalidOperationException("Dash destruction changed after rollback.");

            var crossing = Incoming();
            crossing.Actors[0].Shield = 0;
            crossing.Step(CoopInput.Dodge | CoopInput.Up, 0);
            if (crossing.Bullets[0].Expires != 0 || crossing.Actors[0].Respawn != 0 || crossing.Stats.Hits != 0)
                throw new InvalidOperationException("A moving bullet hurt an unshielded player during a dash.");

            var preset = GameplayConfiguration.Current;
            var swept = new CoopWorld(preset with { Player = preset.Player with { ActorWidthPixels = 3, DodgeSpeed = 8 * s } }, solo, arena);
            swept.Bullets[0] = new CoopWorld.Bullet { X = 104 * s, Y = 90 * s, Vx = -s, Expires = 100 };
            swept.Step(CoopInput.Dodge | CoopInput.Right, 0);
            if (swept.Actors[0].X != 108 * s || swept.Bullets[0].Expires != 0 || swept.Stats.Hits != 0)
                throw new InvalidOperationException("A fast dash skipped a bullet between its start and end positions.");

            var damage = Incoming();
            damage.Actors[0].Shield = 0;
            damage.Step(0, 0);
            if (damage.Actors[0].Respawn == 0 || damage.Bullets[0].Expires != 0)
                throw new InvalidOperationException("A bullet did not damage an unshielded player and disappear.");
            if (damage.Impacts.Count(impact => impact.Kind == ImpactKind.BulletImpact) != 1)
                throw new InvalidOperationException("A player hit did not report one bullet impact.");

            var wall = Create();
            wall.Bullets[0] = new CoopWorld.Bullet { X = 109 * s, Y = 90 * s, Vx = 3 * s, Expires = 100 };
            wall.Step(0, 0);
            if (wall.Bullets[0].Expires != 0)
                throw new InvalidOperationException("A wall did not absorb the bullet.");
            var wallImpact = wall.Impacts.Single(impact => impact.Kind == ImpactKind.BulletImpact);
            if (wallImpact.X != 110 * s || wallImpact.Y != 90 * s)
                throw new InvalidOperationException("A wall burst was reported away from the contact point.");

            CheckBulletFeedback(FeedbackFrame.Capture(wall), Incoming());
        }
        CheckFlyerSightAndTuning(arena);
        CheckFlyerShotVariation();
        Console.WriteLine("Flyer fourth-frame release, variable intervals, shield and terrain impacts, dash destruction, and rollback passed.");
    }

    private static void CheckMoonGlassAndCrusher()
    {
        const int s = CoopWorld.Scale;
        const int warningTicks = 7;
        var tuning = GameplayConfiguration.Current with
        {
            Tiles = GameplayConfiguration.Current.Tiles with { Crusher = new CrusherTuning { WarningTicks = warningTicks } }
        };
        ArenaDefinition Layout(CrusherTrigger trigger, int travel = 80) => LevelFiles.Decode(LevelFiles.Encode(new ArenaDefinition(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1, 38, 120, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2, 250, 120, 1, 1),
            new ArenaPiece(ArenaPieceKind.Solid, 0, 120, CoopWorld.Width, 10),
            new ArenaPiece(ArenaPieceKind.MoonGlass, 60, 80, 10, 40),
            new ArenaPiece(ArenaPieceKind.Crusher, 110, 45, 20, 10, travel, trigger: trigger)
        })));
        foreach (bool solo in new[] { true, false })
        {
            var glass = new CoopWorld(GameplayConfiguration.Current, solo, Layout(CrusherTrigger.Both)) { Seeking = false };
            glass.Step(CoopInput.Shoot | CoopInput.Right, 0);
            glass.Step(CoopInput.Right, 0);
            for (int tick = 0; tick < 25; tick++)
                glass.Step(CoopInput.Right, 0);
            if (glass.Actors[0].X > 56 * s || !glass.Arrows.Any(a => a.Mode == 1 && a.X > 70 * s))
                throw new InvalidOperationException("Moon Glass did not stop the player and pass the arrow.");
            glass.Bullets[0] = new CoopWorld.Bullet { X = 59 * s, Y = 105 * s, Vx = 3 * s, Expires = 1000 };
            glass.Step(0, 0);
            if (glass.Bullets[0].Expires != 0)
                throw new InvalidOperationException("Moon Glass did not stop a Flyer bullet.");

            var arena = Layout(CrusherTrigger.Bodies);
            var crusher = new CoopWorld(tuning, solo, arena);
            if (arena.Dynamic[0].Trigger != CrusherTrigger.Bodies || crusher.CrusherLane(0).Bottom != 120)
                throw new InvalidOperationException("Crusher trigger mode or floor-limited lane did not survive level serialization.");
            crusher.Actors[0].X = 120 * s;
            crusher.Step(0, 0);
            if (crusher.Tiles[0].Crusher != CoopWorld.CrusherPhase.Warning || crusher.TileRect(0).Y != 45 ||
                crusher.Tiles[0].Timer != warningTicks)
                throw new InvalidOperationException("Crusher did not warn before dropping.");
            var copy = new CoopWorld(tuning, solo, arena);
            copy.Load(crusher.InitialSnapshot());
            bool crushed = false, reachedFloor = false;
            for (int tick = 0; tick < 100; tick++)
            {
                crusher.Step(0, 0);
                copy.Step(0, 0);
                if (!crusher.InitialSnapshot().AsSpan().SequenceEqual(copy.InitialSnapshot()))
                    throw new InvalidOperationException("Crusher changed during rollback resimulation.");
                if ((tick < warningTicks - 1 && crusher.TileRect(0).Y != 45) ||
                    (tick == warningTicks - 1 && crusher.TileRect(0).Y != 51))
                    throw new InvalidOperationException("Crusher did not start dropping at the configured warning tick.");
                crushed |= crusher.Stats.Crushed == 1 && crusher.Actors[0].Respawn != 0;
                reachedFloor |= crusher.TileRect(0).Bottom == 120 && crusher.Tiles[0].Crusher == CoopWorld.CrusherPhase.Holding;
            }
            if (!crushed || !reachedFloor || crusher.TileRect(0).Y != 45 || crusher.Tiles[0].Crusher != CoopWorld.CrusherPhase.Idle)
                throw new InvalidOperationException("Crusher did not crush, stop at the floor, and reset.");
        }

        foreach (var trigger in new[] { CrusherTrigger.Both, CrusherTrigger.Arrows, CrusherTrigger.Bodies })
        {
            var world = new CoopWorld(tuning, solo: true, arena: Layout(trigger)) { Seeking = false };
            if (trigger == CrusherTrigger.Arrows)
            {
                world.Actors[0].X = 120 * s;
                world.Step(0, 0);
                if (world.Tiles[0].Crusher != CoopWorld.CrusherPhase.Idle)
                    throw new InvalidOperationException("A body tripped an arrows-only crusher.");
                world.Actors[0].X = 38 * s;
            }
            world.Arrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 0, X = 109 * s, Y = 70 * s, Vx = 3 * s };
            world.Step(0, 0);
            bool warned = world.Tiles[0].Crusher == CoopWorld.CrusherPhase.Warning;
            if (warned != (trigger != CrusherTrigger.Bodies))
                throw new InvalidOperationException("The crusher ignored its configured arrow trigger.");
        }

        var immediate = new CoopWorld(tuning with { Tiles = tuning.Tiles with
            { Crusher = tuning.Tiles.Crusher with { WarningTicks = 0 } } }, solo: true, arena: Layout(CrusherTrigger.Bodies));
        immediate.Actors[0].X = 120 * s;
        immediate.Step(0, 0);
        if (immediate.Tiles[0].Crusher != CoopWorld.CrusherPhase.Slamming || immediate.Tiles[0].Timer != 0 ||
            (immediate.Sounds & WorldSound.CrusherWarning) != 0)
            throw new InvalidOperationException("A zero-tick warning still entered the warning phase.");
        immediate.Step(0, 0);
        if (immediate.TileRect(0).Y != 51)
            throw new InvalidOperationException("A zero-tick warning stalled the Crusher.");
        CheckCrusherFeedback(tuning, Layout(CrusherTrigger.Bodies), reachesTerrain: true);
        CheckCrusherFeedback(tuning, Layout(CrusherTrigger.Bodies, travel: 30), reachesTerrain: false);
        Console.WriteLine("Moon Glass collision, configurable Crusher timing, triggers, and rollback passed.");
        Console.WriteLine("Crusher warning and both stopping effects survived resimulation and played once on confirmation.");
    }

    private static void CheckCrusherFeedback(GameplayTuning tuning, ArenaDefinition arena, bool reachesTerrain)
    {
        const int s = CoopWorld.Scale;
        var world = new CoopWorld(tuning, arena: arena);
        var viewSettings = new GameFeelTuning();
        var view = new ArenaFeedback(viewSettings, tuning);
        var timeline = new CoopFeedback();
        int warnings = 0, impacts = 0;
        var stopCue = reachesTerrain ? WorldSound.CrusherImpact : WorldSound.CrusherTravelStop;
        var stopKind = reachesTerrain ? ImpactKind.CrusherImpact : ImpactKind.CrusherTravelStop;
        void Present(FeedbackFrame frame)
        {
            if ((frame.Sounds & WorldSound.CrusherWarning) != 0)
                warnings++;
            if ((frame.Sounds & stopCue) != 0)
                impacts++;
            view.Apply(frame, world);
        }

        world.Actors[0].X = 120 * s;
        world.Actors[0].Y = 80 * s;
        var beforeWarning = world.InitialSnapshot();
        world.Step(0, 0);
        var warning = FeedbackFrame.Capture(world);
        if ((warning.Sounds & WorldSound.CrusherWarning) == 0)
            throw new InvalidOperationException("Arming the Crusher did not report its warning cue.");
        timeline.Record(warning);
        world.Load(beforeWarning);
        world.Actors[0].X = 38 * s;
        world.Step(0, 0);
        timeline.Record(FeedbackFrame.Capture(world));
        timeline.PlayThrough(world.Tick, Present);
        if (warnings != 0)
            throw new InvalidOperationException("A canceled Crusher warning was presented.");

        timeline.Reset();
        world.Load(beforeWarning);
        world.Step(0, 0);
        timeline.Record(FeedbackFrame.Capture(world));
        timeline.Record(warning);
        timeline.PlayThrough(world.Tick, Present);
        timeline.Record(warning);
        timeline.PlayThrough(world.Tick, Present);
        if (warnings != 1)
            throw new InvalidOperationException("A regenerated Crusher warning played more than once.");

        world.Actors[0].X = 38 * s;
        for (int i = 0; i < 30; i++)
        {
            var beforeStep = world.InitialSnapshot();
            world.Step(0, 0);
            var stop = FeedbackFrame.Capture(world);
            if ((stop.Sounds & stopCue) == 0)
                continue;
            var contact = stop.Impacts.Single(impact => impact.Kind == stopKind);
            if (contact.Y != (reachesTerrain ? 120 : 85) * s || contact.WidthPixels != 20)
                throw new InvalidOperationException("Crusher feedback reported the wrong contact geometry.");
            var afterStep = world.InitialSnapshot();
            timeline.Record(stop);
            view.ApplyMotion(stop.Impacts);
            if (view.Particles.Count != 0 || view.Shake != Point.Zero)
                throw new InvalidOperationException("A predicted Crusher stop played its effect.");
            world.Load(beforeStep);
            world.Step(0, 0);
            timeline.Record(FeedbackFrame.Capture(world));
            timeline.PlayThrough(world.Tick, Present);
            timeline.Record(stop);
            timeline.PlayThrough(world.Tick, Present);
            int dust = reachesTerrain ? 2 * viewSettings.CrusherDustPerSide : 0;
            if (impacts != 1 || warnings != 1 || view.Particles.Count != dust ||
                view.Particles.Any(p => p.Size != 1 || p.Dust) || view.Shake.X != 0 || view.Shake.Y <= 0 ||
                !world.InitialSnapshot().AsSpan().SequenceEqual(afterStep))
                throw new InvalidOperationException("A replayed Crusher stop produced duplicate or incorrect effects.");
            return;
        }
        throw new InvalidOperationException("The Crusher never reported its stop.");
    }

    private static void CheckBulletFeedback(FeedbackFrame wall, CoopWorld world)
    {
        var view = new ArenaFeedback(new GameFeelTuning(), world.Tuning);
        var timeline = new CoopFeedback();
        void Present(FeedbackFrame frame) => view.Apply(frame, world);
        int PinkPixels() => view.Particles.Count(p => p.Color == ArenaView.BulletColor && p.Size == 1 && !p.Dust);

        // A dash prediction destroys the bullet, but the corrected input never touches it.
        world.Bullets[0].Vx = Math.Abs(world.Bullets[0].Vx);
        var saved = world.InitialSnapshot();
        world.Step(CoopInput.Dodge | CoopInput.Right, 0);
        var dash = FeedbackFrame.Capture(world);
        if (dash.Impacts.Count(impact => impact.Kind == ImpactKind.BulletImpact) != 1)
            throw new InvalidOperationException("A dash did not report exactly one bullet impact.");
        view.ApplyMotion(dash.Impacts);
        timeline.Record(dash);
        timeline.PlayThrough(0, Present);
        if (PinkPixels() != 0)
            throw new InvalidOperationException("A predicted bullet burst played before confirmation.");
        world.Load(saved);
        world.Step(0, 0);
        timeline.Record(FeedbackFrame.Capture(world));
        timeline.PlayThrough(dash.Tick, Present);
        if (PinkPixels() != 0)
            throw new InvalidOperationException("A rolled-back bullet burst was still presented.");

        timeline.Reset();
        timeline.Record(dash);
        world.Load(saved);
        world.Step(CoopInput.Dodge | CoopInput.Right, 0);
        timeline.Record(FeedbackFrame.Capture(world));
        timeline.PlayThrough(dash.Tick, Present);
        timeline.Record(dash);
        timeline.PlayThrough(dash.Tick, Present);
        if (PinkPixels() != 5)
            throw new InvalidOperationException("A regenerated dash impact did not present exactly one pink burst.");

        timeline.Record(wall with { Tick = dash.Tick + 1 });
        timeline.PlayThrough(dash.Tick + 1, Present);
        if (PinkPixels() != 10)
            throw new InvalidOperationException("A later bullet impact did not add its own burst.");
    }

    private static void CheckFlyerShotVariation()
    {
        const int s = CoopWorld.Scale, variation = 12, interval = 120, frameTicks = 5;
        var tuning = GameplayConfiguration.Current with { Enemies = new EnemyTuning
        {
            Flyer = new FlyerTuning { MovementSpeedPixelsPerSecond = 0, ShotIntervalTicks = interval,
                ShotIntervalVariationTicks = variation, ShootingFrameTicks = frameTicks }
        } };
        var arena = new ArenaDefinition(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1, 160, 180, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2, 250, 180, 1, 1),
            new ArenaPiece(ArenaPieceKind.Solid, 0, 180, CoopWorld.Width, 10)
        });
        var world = new CoopWorld(tuning, arena: arena);
        const int first = CoopWorld.FirstFlyer;
        for (int i = 0; i < 2; i++)
            world.Actors[first + i] = new CoopWorld.Actor { Kind = ArenaPieceKind.Flyer, Facing = 1, Health = 1,
                X = (110 + 14 * i) * s, Y = 175 * s, FlyerAttackTick = 1, Generation = 1 };
        world.Actors[0].ProtectedUntil = 1000;
        while (world.Tick < 30)
            world.Step(0, 0);
        var restored = new CoopWorld(tuning, arena: arena);
        restored.Load(world.InitialSnapshot());
        world.Step(0, 0);
        restored.Step(0, 0);
        int left = world.Actors[first].FlyerAttackTick, right = world.Actors[first + 1].FlyerAttackTick;
        if (left == right || new[] { left, right }.Any(tick => Math.Abs(tick - 1 - interval) > variation) ||
            !world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
            throw new InvalidOperationException("Flyer intervals did not vary by spawn identity or survive restore.");
        int before = world.Stats.EnemyShots;
        int release = Math.Min(left, right) + 3 * frameTicks;
        while (world.Tick < release - 1)
            world.Step(0, 0);
        if (world.Stats.EnemyShots != before)
            throw new InvalidOperationException("A varied Flyer interval fired before its fourth frame.");
        world.Step(0, 0);
        int shooter = left < right ? first : first + 1;
        if (world.Stats.EnemyShots != before + 1 || world.FlyerShotFrame(world.Actors[shooter]) != 3)
            throw new InvalidOperationException("A varied Flyer interval did not fire on its fourth frame.");
    }

    private static void CheckFlyerSightAndTuning(ArenaDefinition arena)
    {
        const int s = CoopWorld.Scale, flyer = CoopWorld.FirstFlyer;
        CoopWorld Create(int targetX, int range)
        {
            var tuning = GameplayConfiguration.Current with { Enemies = new EnemyTuning
            {
                Flyer = new FlyerTuning { BulletSpeedPixelsPerSecond = 90, MovementSpeedPixelsPerSecond = 0,
                    ShootingFrameTicks = 2, ShootingRangePixels = range, ShotIntervalTicks = 24,
                    ShotIntervalVariationTicks = 0, ReactionTicks = 4 }
            } };
            var world = new CoopWorld(tuning, solo: true, arena: arena);
            world.Actors[0].X = targetX * s;
            world.Actors[flyer] = new CoopWorld.Actor { Kind = ArenaPieceKind.Flyer, Facing = 1, Health = 1,
                X = 70 * s, Y = 96 * s, FlyerAttackTick = 1 };
            return world;
        }

        foreach (var scenario in new[] { Create(130, 80), Create(100, 20) })
        {
            for (int tick = 0; tick < 15; tick++)
            {
                scenario.Step(0, 0);
                if (scenario.FlyerShotFrame(scenario.Actors[flyer]) != -1 || scenario.Stats.EnemyShots != 0)
                    throw new InvalidOperationException("A Flyer wound up for a blocked or out-of-range target.");
            }
        }

        var blockedAtRelease = Create(100, 80);
        blockedAtRelease.Step(0, 0);
        blockedAtRelease.Actors[0].X = 130 * s;
        while (blockedAtRelease.Tick < 7)
            blockedAtRelease.Step(0, 0);
        if (blockedAtRelease.Stats.EnemyShots != 0)
            throw new InvalidOperationException("A Flyer fired after its target moved behind a wall.");

        var clear = Create(100, 80);
        while (clear.Tick < 6) clear.Step(0, 0);
        if (clear.Stats.EnemyShots != 0)
            throw new InvalidOperationException("Custom shooting frames did not control the windup.");
        clear.Step(0, 0);
        if (clear.FlyerShotFrame(clear.Actors[flyer]) != 3 || clear.Bullets.Single(b => b.Expires != 0).Vx != 384)
            throw new InvalidOperationException("Custom frame or bullet speed was ignored.");
        while (clear.Tick < 30) clear.Step(0, 0);
        if (clear.Stats.EnemyShots != 1)
            throw new InvalidOperationException("The Flyer fired again before its configured interval.");
        clear.Step(0, 0);
        if (clear.Stats.EnemyShots != 2)
            throw new InvalidOperationException("The Flyer did not fire again at its configured interval.");
    }

    private static ArenaDefinition WaveFixture() => new(new[]
    {
        new ArenaPiece(ArenaPieceKind.Player1, 40, 100, 1, 1, flipped: true),
        new ArenaPiece(ArenaPieceKind.Player2, 240, 100, 1, 1, flipped: true),
        new ArenaPiece(ArenaPieceKind.Solid, 0, 100, CoopWorld.Width, 10),
        new ArenaPiece(ArenaPieceKind.Flyer, 68, 99, 1, 1, flipped: true),
        new ArenaPiece(ArenaPieceKind.Flyer, 75, 98, 1, 1, wave: 1, flipped: true),
        new ArenaPiece(ArenaPieceKind.Wings, 120, 86, 15, 14),
        new ArenaPiece(ArenaPieceKind.Wings, 130, 86, 15, 14, wave: 1),
        new ArenaPiece(ArenaPieceKind.JumpPad, 190, 97, 20, 3),
        new ArenaPiece(ArenaPieceKind.JumpPad, 210, 97, 20, 3, wave: 1),
        new ArenaPiece(ArenaPieceKind.MovingX, 270, 200, 10, 10, 20, flipped: true),
        new ArenaPiece(ArenaPieceKind.MovingY, 290, 160, 10, 10, 20, flipped: true)
    });

    private static void CheckSpawnFacing()
    {
        var pieces = WaveFixture().Pieces.ToArray().Concat(new[]
        {
            new ArenaPiece(ArenaPieceKind.Player3, 200, 180, 1, 1, flipped: true),
            new ArenaPiece(ArenaPieceKind.Player4, 100, 180, 1, 1, flipped: true),
            new ArenaPiece(ArenaPieceKind.Archer, 110, 85, 1, 1, flipped: true),
            new ArenaPiece(ArenaPieceKind.BellEye, 150, 80, 1, 1, flipped: true)
        });
        var arena = LevelFiles.Decode(LevelFiles.Encode(new ArenaDefinition(pieces)));
        foreach (bool solo in new[] { true, false })
        {
            var world = new CoopWorld(GameplayConfiguration.Current, solo, arena, playerCount: 4);
            for (int slot = 0; slot < world.PlayerCount; slot++)
                if (world.Actors[slot].Facing != ((slot & 1) == 0 ? -1 : 1))
                    throw new InvalidOperationException("A player ignored the authored spawn facing.");
            if (world.Actors[CoopWorld.GroundEnemy].Facing != -1 ||
                world.Actors[CoopWorld.FirstFlyer].Facing != -1 ||
                world.Actors[CoopWorld.BellEye].Facing != -1)
                throw new InvalidOperationException("An enemy ignored the authored spawn facing.");

            world.Actors[0].Facing = 1;
            world.Actors[0].Respawn = 1;
            var snapshot = world.InitialSnapshot();
            var inputs = new CoopInput[world.PlayerCount];
            for (int i = 0; i < 4; i++)
                world.Step(inputs);
            if (world.Actors[0].Facing != -1 || world.Actors[0].Respawn != 0)
                throw new InvalidOperationException("A respawning player lost the authored spawn facing.");
            var respawned = world.InitialSnapshot();
            world.Load(snapshot);
            for (int i = 0; i < 4; i++)
                world.Step(inputs);
            if (!world.InitialSnapshot().AsSpan().SequenceEqual(respawned))
                throw new InvalidOperationException("Player spawn facing diverged after rollback.");
        }
        if (ArenaDefinition.Default.SpawnFacing(0) != 1 || ArenaDefinition.Default.SpawnFacing(1) != -1 ||
            ArenaDefinition.Default.SpawnFacing(2) != 1 || ArenaDefinition.Default.SpawnFacing(3) != -1)
            throw new InvalidOperationException("A level without authored facing lost its default directions.");
        Console.WriteLine("Player and enemy spawn facing survived level serialization, respawn, and rollback in solo and co-op.");
    }

    private static void CheckEnemyWaves()
    {
        var tuning = GameplayConfiguration.Current;
        var pieces = WaveFixture().Pieces.ToArray().Where(p => !ArenaDefinition.IsEnemySpawn(p.Kind)).ToList();
        for (int i = 0; i < CoopWorld.EnemyCapacity; i++)
            pieces.Add(new ArenaPiece(ArenaPieceKind.Archer, 18 + i * 24, 60, 1, 1));
        pieces.Add(new ArenaPiece(ArenaPieceKind.BellEye, 160, 80, 1, 1, wave: 1));
        var arena = LevelFiles.Decode(LevelFiles.Encode(new ArenaDefinition(pieces)));
        var world = new CoopWorld(tuning, arena: arena, playerCount: 4);
        if (world.WaveEnemiesRemaining != CoopWorld.EnemyCapacity || world.HasSpawnSlot(CoopInput.SpawnFlyer) ||
            world.Actors.Take(4).Any(a => a.Respawn != 0 || a.Ammo != tuning.Player.StartingArrows) ||
            world.Actors.Skip(4).Any(a => a.Kind != ArenaPieceKind.Archer))
            throw new InvalidOperationException("Wave did not fill the shared enemy pool with four active players.");

        if (world.WaveIntroRemaining != CoopWorld.WaveIntroTicks || world.IsTangible(CoopWorld.GroundEnemy))
            throw new InvalidOperationException("Wave one did not start with an intangible introduction.");
        if (!world.HasFeather(0) || world.HasFeather(1) || !world.HasJumpPad(0) || world.HasJumpPad(1) ||
            world.TileRect(0).X != 290 || world.TileRect(1).Y != 180)
            throw new InvalidOperationException("Level round-trip lost wave items or platform direction.");
        world.Arrows[1] = new CoopWorld.Arrow
        {
            Mode = 3, Owner = 0, PendingTarget = CoopWorld.GroundEnemy, PendingUntil = 1
        };
        for (int tick = 0; tick < CoopWorld.WaveIntroTicks; tick++)
            world.Step(new CoopInput[4]);
        if (world.ActionTick != 60 || world.Stats.Hits != 0 || !world.IsTangible(CoopWorld.GroundEnemy))
            throw new InvalidOperationException("The two-second intro did not advance at half speed or let arrows through fading enemies.");
        if (world.TileRect(0).X != 280 || world.TileRect(1).Y != 170)
            throw new InvalidOperationException("Flipped moving platforms did not traverse their paths in reverse.");

        var blockedSpawn = new CoopWorld(tuning, arena: arena, playerCount: 2);
        blockedSpawn.Stats.Tick = CoopWorld.WaveIntroTicks - 1;
        blockedSpawn.Stats.SlowTicks = CoopWorld.WaveIntroTicks / 2;
        blockedSpawn.Actors[0].X = blockedSpawn.Actors[CoopWorld.GroundEnemy].X;
        blockedSpawn.Actors[0].Y = blockedSpawn.Actors[CoopWorld.GroundEnemy].Y;
        blockedSpawn.Step(0, 0);
        if (blockedSpawn.IsTangible(CoopWorld.GroundEnemy))
            throw new InvalidOperationException("An enemy materialized inside a player.");
        blockedSpawn.Actors[0].Y += 30 * CoopWorld.Scale;
        blockedSpawn.Step(0, 0);
        if (!blockedSpawn.IsTangible(CoopWorld.GroundEnemy))
            throw new InvalidOperationException("An enemy did not materialize after the player cleared its spawn.");

        for (int slot = CoopWorld.PlayerCapacity; slot < world.Actors.Length; slot++)
            world.Actors[slot].Respawn = int.MaxValue;
        const int reused = CoopWorld.BellEye;
        world.Arrows[0] = new CoopWorld.Arrow { Mode = 3, Owner = 0, PendingTarget = reused,
            PendingUntil = 20, SeekTarget = reused + 1, HitMask = 1 << reused, X = 200 * CoopWorld.Scale };
        world.Tiles[0].HitMask = 1 << reused;
        var restored = new CoopWorld(tuning, arena: arena, playerCount: 4);
        restored.Load(world.InitialSnapshot());
        var inputs = new CoopInput[] { 0, 0, CoopInput.Right, CoopInput.Left };
        world.Step(inputs);
        restored.Step(inputs);
        var boss = world.Actors[reused];
        if (world.Stats.Wave != 2 || world.WaveEnemiesRemaining != 1 ||
            boss.Kind != ArenaPieceKind.BellEye || boss.Health != tuning.Enemies.BellEye.Health || boss.Generation != 2 ||
            world.Arrows[0].Mode == 3 || world.Arrows[0].SeekTarget > 0 ||
            (world.Arrows[0].HitMask & (1 << reused)) != 0 || (world.Tiles[0].HitMask & (1 << reused)) != 0 ||
            !world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
            throw new InvalidOperationException("Reused enemy slot retained stale state or diverged after restore.");
        if (world.WaveIntroRemaining != CoopWorld.WaveIntroTicks || world.IsTangible(reused))
            throw new InvalidOperationException("Later waves must use the same introduction.");
        if (!world.HasFeather(0) || !world.HasFeather(1) || !world.HasJumpPad(0) || !world.HasJumpPad(1))
            throw new InvalidOperationException("The second wave did not keep first-wave items and add its own.");
        for (int tick = 0; tick < CoopWorld.WaveIntroTicks; tick++)
        {
            world.Step(inputs);
            restored.Step(inputs);
        }
        if (!world.IsTangible(reused) || !world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
            throw new InvalidOperationException("Wave fade or slow motion diverged after restore.");
        world.Actors[reused].Respawn = int.MaxValue;
        world.Step(inputs);
        if (!world.WavesCleared || !world.HasJumpPad(0) || !world.HasJumpPad(1))
            throw new InvalidOperationException("Clearing the final wave did not complete the encounter.");
        Console.WriteLine("Four player starts, 12 shared enemy slots, wave completion, and slot reuse after restore passed.");
    }

    private static void Peer(int slot, ushort port, string remote, int ticks, string output, bool managed, int delayMs, byte inputDelay, byte prediction, bool negotiate, ArenaDefinition arena, int players, bool waveFixture)
    {
        if (waveFixture)
            arena = LevelFiles.Decode(LevelFiles.Encode(WaveFixture()));
        ReadyCheck check = null;
        GekkoSession OpenMesh()
        {
            if (players is < 2 or > CoopWorld.PlayerCapacity || slot < 0 || slot >= players)
                throw new ArgumentException("Invalid local mesh roster.");
            var roster = Enumerable.Range(1, players).Select(i => (ulong)i).ToArray();
            var peers = new Dictionary<ulong, IRollbackTransport>();
            try
            {
                for (int peer = 0; peer < players; peer++)
                    if (peer != slot)
                        peers.Add(roster[peer], new LocalUdpDatagrams(checked((ushort)(port + slot * 4 + peer)),
                            $"127.0.0.1:{port + peer * 4 + slot}", delayMs));
                return GekkoSession.ConnectRoster(slot, roster, peers, true, inputDelay, prediction, arena);
            }
            catch
            {
                foreach (var wire in peers.Values)
                    wire.Dispose();
                throw;
            }
        }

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

        using var session = players > 2 ? OpenMesh() : negotiate ? OpenAfterReady() : managed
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
            // Let the first Flyer fire before the script tries to clear the waves.
            CoopInput input = waveFixture ? session.World.WaveIntroRemaining > 0 || before < 215 ? 0 : slot == 0
                ? CoopInput.Right | (before % 18 < 6 ? CoopInput.Shoot : 0)
                : (before + slot) % 29 == 0 ? CoopInput.Jump : 0
                : Script(slot, before);
            session.Update(input);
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
            session.World.Stats.Wave, WavesCleared = session.World.WavesCleared,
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
        var enemyLevel = new ArenaDefinition(source.Pieces.ToArray().Concat(new[]
        {
            new ArenaPiece(ArenaPieceKind.Archer, 55, 155, 1, 1),
            new ArenaPiece(ArenaPieceKind.Flyer, 65, 42, 1, 1),
            new ArenaPiece(ArenaPieceKind.BellEye, 164, 50, 1, 1),
            new ArenaPiece(ArenaPieceKind.Flyer, 240, 42, 1, 1)
        }));
        var savedEnemies = LevelFiles.Decode(LevelFiles.Encode(enemyLevel));
        foreach (bool solo in new[] { true, false })
        {
            var arena = new CoopWorld(tuning, solo, savedEnemies);
            var enemyRestore = new CoopWorld(tuning, solo, enemyLevel);
            int[] x = { 55, 65, 240, 164 };
            int[] y = { 155, 42, 42, 50 };
            for (int i = 0; i < x.Length; i++)
            {
                var enemy = arena.Actors[CoopWorld.PlayerCapacity + i];
                if (enemy.Respawn != 0 || enemy.X != x[i] * scale || enemy.Y != y[i] * scale)
                    throw new InvalidOperationException("An enemy did not load at its authored position.");
            }
            enemyRestore.Load(arena.InitialSnapshot());
            for (int i = 0; i < 90; i++)
            {
                arena.Step(0, 0);
                enemyRestore.Step(0, 0);
                if (!arena.InitialSnapshot().AsSpan().SequenceEqual(enemyRestore.InitialSnapshot()))
                    throw new InvalidOperationException("Authored enemies diverged after restore.");
            }
        }
        Console.WriteLine("PvE enemy positions survived level serialization and snapshot restore in solo and co-op.");
        Console.WriteLine("Custom level JSON, player spawns, multiple moving platforms and rollback restore passed.");
    }

    private static void CheckBellEye()
    {
        var tuning = GameplayConfiguration.Current;
        var bell = tuning.Enemies.BellEye;
        const int s = CoopWorld.Scale, id = CoopWorld.BellEye;
        const int bellX = 160, bellY = 80, floorY = 160;
        CoopWorld Create(bool solo, int playerX, bool blocked = false, int secondX = 370, bool walled = false)
        {
            var pieces = new List<ArenaPiece>
            {
                new(ArenaPieceKind.Player1, playerX, floorY, 1, 1),
                new(ArenaPieceKind.Player2, secondX, floorY, 1, 1),
                new(ArenaPieceKind.Solid, 0, floorY, CoopWorld.Width, 10),
            };
            if (blocked)
                pieces.Add(new ArenaPiece(ArenaPieceKind.MoonGlass, 100, 108, 120, 10));
            if (walled)
                pieces.Add(new ArenaPiece(ArenaPieceKind.Solid, bellX + 18, bellY - 50, 10, 60));
            var world = new CoopWorld(tuning, solo, new ArenaDefinition(pieces)) { Seeking = false };
            world.Actors[0].ProtectedUntil = world.Actors[1].ProtectedUntil = int.MaxValue;
            world.Actors[id] = new CoopWorld.Actor
            {
                Kind = ArenaPieceKind.BellEye, Health = bell.Health, Generation = 1,
                X = bellX * s, Y = bellY * s, PatrolX = bellX * s, PatrolY = bellY * s
            };
            return world;
        }

        var clear = Create(true, bellX);
        var encoded = LevelFiles.Encode(new ArenaDefinition(clear.Arena.Pieces.ToArray().Append(
            new ArenaPiece(ArenaPieceKind.BellEye, bellX, bellY, 1, 1))));
        if (!LevelFiles.Encode(LevelFiles.Decode(encoded.Replace("BellEye", "Flying5"))).Equals(encoded, StringComparison.Ordinal))
            throw new InvalidOperationException("A legacy Flying5 level did not migrate to BellEye.");

        foreach (bool solo in new[] { true, false })
        {
            var world = Create(solo, 320);
            ref var enemy = ref world.Actors[id];
            enemy.FlyerAttackTick = enemy.StaggerUntil = 100;
            var armoredHits = new (int X, int Y, int Vx, int Vy)[]
            {
                (bellX - 19, bellY - 15, 4, 0), // Left wall
                (bellX + 19, bellY - 15, -4, 0), // Right wall
                (bellX, bellY - 31, 0, 4), // Crown
                (bellX + 11, bellY + 1, 0, -4), // Underside outside the eye
            };
            foreach (var (x, y, vx, vy) in armoredHits)
            {
                enemy.X = bellX * s;
                enemy.Y = bellY * s;
                world.Arrows[0] = new CoopWorld.Arrow
                    { Mode = 1, Owner = 0, Cleared = 1, X = x * s, Y = y * s, Vx = vx * s, Vy = vy * s };
                world.Step(0, 0);
                if (enemy.Health != bell.Health || world.Stats.Hits != 0 || world.Arrows[0].Ricochet != 4 ||
                    world.Arrows[0].Vx != -Math.Sign(vx) * Math.Max(Math.Abs(vx) * s * 40 / 100, 72 * s / 60) ||
                    Math.Sign(world.Arrows[0].Vy) != (y > bellY ? 1 : -1) ||
                    (world.Sounds & WorldSound.Shield) == 0)
                    throw new InvalidOperationException("BellEye armor took damage or failed to deflect a shot.");

                var restored = Create(solo, 320);
                restored.Load(world.InitialSnapshot());
                var heldArmorArrow = world.Arrows[0];
                for (int tick = 0; tick < 10; tick++)
                {
                    world.Step(0, 0);
                    restored.Step(0, 0);
                    if ((tick == 0 && world.Arrows[0].Y != heldArmorArrow.Y) ||
                        (tick == 1 && world.Arrows[0].Y == heldArmorArrow.Y))
                        throw new InvalidOperationException("BellEye armor ricochet did not pause and rebound.");
                    if (!world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
                        throw new InvalidOperationException("BellEye armor shove diverged after rollback.");
                }
                int dx = enemy.X - bellX * s, dy = enemy.Y - bellY * s;
                if (vx != 0 && Math.Abs(world.Arrows[0].X - heldArmorArrow.X) < 9 * s)
                    throw new InvalidOperationException("BellEye armor rebound lost its horizontal travel too quickly.");
                int distance = Math.Max(Math.Abs(dx), Math.Abs(dy));
                if (Math.Sign(dx) != Math.Sign(vx) || Math.Sign(dy) != Math.Sign(vy) ||
                    distance < 3 * s || distance > 4 * s || enemy.Vx != 0 || enemy.Vy != 0)
                    throw new InvalidOperationException("BellEye armor shove did not move and settle in the hit direction.");
            }
            enemy.StaggerUntil = 0;

            for (int hit = 1; hit <= bell.Health; hit++)
            {
                // Keep the eye fixed for a contact test, including an entry across the vertical seam.
                enemy.Y = enemy.PatrolY = hit == 1 ? 0 : bellY * s;
                enemy.X = enemy.PatrolX = bellX * s;
                enemy.StaggerUntil = world.ActionTick + 2;
                world.Arrows[0] = new CoopWorld.Arrow
                    { Mode = 1, Owner = 0, Cleared = 1, X = enemy.X, Y = enemy.Y + s, Vy = -4 * s };
                var restored = Create(solo, 320);
                restored.Load(world.InitialSnapshot());
                world.Step(0, 0);
                restored.Step(0, 0);
                bool defeated = hit == bell.Health;
                var arrow = world.Arrows[0];
                if (enemy.Health != bell.Health - hit || (enemy.Respawn != 0) != defeated ||
                    arrow.Ricochet != (defeated ? 0 : 3) ||
                    (defeated ? arrow.Vy != -4 * s : arrow.Vy <= 0) ||
                    (world.Sounds & WorldSound.BellEyeWeakHit) == 0 || arrow.ImpactHoldUntil != world.ActionTick + 3 ||
                    (world.Sounds & WorldSound.Shield) != 0 ||
                    (defeated ? world.BellEyeDeathFrame(enemy) != 0 : world.BellEyeHurtFrame(enemy) != 0) ||
                    !world.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
                    throw new InvalidOperationException($"BellEye underside hit {hit} diverged or resolved incorrectly.");
            }
            int deathTicks = CoopWorld.BellEyeDeathFrames * CoopWorld.BellEyeFrameTicks;
            var heldArrow = world.Arrows[0];
            var holdReplay = Create(solo, 320);
            holdReplay.Load(world.InitialSnapshot());
            for (int age = 1; age <= deathTicks; age++)
            {
                world.Step(0, 0);
                holdReplay.Step(0, 0);
                if (!world.InitialSnapshot().AsSpan().SequenceEqual(holdReplay.InitialSnapshot()) ||
                    (age <= 2 && world.Arrows[0].Y != heldArrow.Y) || (age == 3 && world.Arrows[0].Y == heldArrow.Y))
                    throw new InvalidOperationException("Lethal BellEye shot did not hold and resume deterministically.");
                if (world.BellEyeDeathFrame(enemy) != (age == deathTicks ? -1 : age / CoopWorld.BellEyeFrameTicks))
                    throw new InvalidOperationException("BellEye death clip did not advance and expire.");
            }
        }

        foreach (var (entry, vx, side, weak) in new[]
        {
            (0, 0, false, true), (0, 4, false, true), (0, -4, false, true),
            (9, 4, false, true), (-9, -4, false, true),
            (11, 4, false, false), (-11, -4, false, false),
            (-19, 4, true, false), (19, -4, true, false)
        })
        {
            var moving = Create(true, 320);
            moving.Actors[id].Vx = s;
            moving.Actors[id].StaggerUntil = 100;
            int x = bellX + 1 + entry - (side ? 0 : Math.Sign(vx));
            moving.Arrows[0] = new CoopWorld.Arrow
            {
                Mode = 1, Cleared = 1, X = x * s, Y = (bellY + (side ? -8 : 1)) * s,
                Vx = vx * s, Vy = -4 * s
            };
            var restored = Create(true, 320);
            restored.Load(moving.InitialSnapshot());
            for (int tick = 0; tick < 6; tick++)
            {
                moving.Step(0, 0);
                restored.Step(0, 0);
                if (tick == 0 && (moving.Actors[id].X != (bellX + 1) * s ||
                    moving.Actors[id].Health != bell.Health - (weak ? 1 : 0) ||
                    moving.Arrows[0].Ricochet != (weak ? 3 : 4) ||
                    (moving.Sounds & WorldSound.BellEyeWeakHit) != (weak ? WorldSound.BellEyeWeakHit : WorldSound.None)))
                    throw new InvalidOperationException($"BellEye moving angle hit misclassified at entry {entry}, vx {vx}.");
                if (!moving.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()))
                    throw new InvalidOperationException("BellEye moving angle hit diverged after rollback.");
            }
        }

        var walled = Create(true, 320, walled: true);
        walled.Actors[id].StaggerUntil = 100;
        walled.Arrows[0] = new CoopWorld.Arrow
            { Mode = 1, Cleared = 1, X = (bellX - 19) * s, Y = (bellY - 15) * s, Vx = 4 * s };
        walled.Step(0, 0);
        walled.Step(0, 0);
        if (walled.Actors[id].X != bellX * s || walled.Arrows[0].Ricochet != 4)
            throw new InvalidOperationException("BellEye's armor shove clipped into a wall.");

        foreach (var hidden in new[] { Create(true, 320), Create(true, bellX, blocked: true) })
        {
            byte[] start = hidden.InitialSnapshot();
            var positions = new HashSet<(int, int)>();
            for (int i = 0; i < 200; i++)
            {
                hidden.Step(0, 0);
                var enemy = hidden.Actors[id];
                positions.Add((enemy.X, enemy.Y));
                if (enemy.FlyerTarget != 0 || hidden.Stats.EnemyShots != 0 ||
                    Math.Abs(enemy.X - bellX * s) > 12 * s || Math.Abs(enemy.Y - bellY * s) > 5 * s)
                    throw new InvalidOperationException("BellEye fired through cover, out of range, or drifted outside its patrol.");
            }
            byte[] end = hidden.InitialSnapshot();
            hidden.Load(start);
            for (int i = 0; i < 200; i++)
                hidden.Step(0, 0);
            if (!hidden.InitialSnapshot().AsSpan().SequenceEqual(end) ||
                bell.MovementSpeedPixelsPerSecond != 0 && (positions.Count < 10 || !positions.Any(p => p.Item1 % s != 0)))
                throw new InvalidOperationException("BellEye's fixed-point noise patrol did not reproduce after rollback.");
        }

        clear.Step(0, 0);
        int windup = clear.ActionTick;
        int nextAttack = windup + CoopWorld.BellEyeLastPulse + bell.CooldownTicks;
        for (int i = 0; i < 26; i++)
            clear.Step(0, 0);
        byte[] checkpoint = clear.InitialSnapshot();
        var replayed = Create(true, bellX);
        replayed.Load(checkpoint);
        for (int i = 0; i < 12; i++)
            replayed.Step(CoopInput.Right | CoopInput.Dodge, 0);
        if (replayed.Stats.EnemyShots != 5 || !replayed.Bullets.Any(b => b.Expires != 0 && b.Vx == 0))
            throw new InvalidOperationException("BellEye changed its committed cone after predicted player movement.");
        replayed.Load(checkpoint);
        while (clear.ActionTick < nextAttack)
        {
            int before = clear.Stats.EnemyShots;
            clear.Step(0, 0);
            replayed.Step(0, 0);
            int age = clear.ActionTick - windup;
            bool pulse = age is 36 or 51 or 66;
            if ((clear.Stats.EnemyShots - before) != (pulse ? 5 : 0) ||
                !clear.InitialSnapshot().AsSpan().SequenceEqual(replayed.InitialSnapshot()))
                throw new InvalidOperationException("BellEye pulse, projectile state, or cooldown diverged on corrected replay.");
            if (pulse)
            {
                var rays = clear.Bullets.Where(b => b.Born == clear.ActionTick).Select(b => b.Vx).Order().ToArray();
                if (rays.Length != 5 || rays[2] != 0 || rays[0] >= rays[1] || rays[0] != -rays[4] || rays[1] != -rays[3])
                    throw new InvalidOperationException("BellEye did not emit a symmetric five-shot cone.");
            }
        }
        if (clear.Actors[id].FlyerAttackTick != nextAttack || clear.BellEyeShootFrame(clear.Actors[id]) != 0)
            throw new InvalidOperationException("BellEye did not reacquire after cooldown.");

        var lostTarget = Create(false, bellX, secondX: 210);
        lostTarget.Step(0, 0);
        lostTarget.Actors[0].X = 320 * s;
        for (int age = 1; age <= CoopWorld.BellEyeLastPulse; age++)
        {
            lostTarget.Step(0, 0);
            int pulses = age < 36 ? 0 : age < 51 ? 1 : age < 66 ? 2 : 3;
            if (lostTarget.Stats.EnemyShots != pulses * 5 || lostTarget.Actors[id].FlyerTarget != 1 ||
                lostTarget.Bullets.Count(b => b.Born == lostTarget.ActionTick && b.Vx == 0) !=
                    (age is 36 or 51 or 66 ? 1 : 0))
                throw new InvalidOperationException("BellEye dropped or redirected a committed volley after losing its target.");
        }
        Console.WriteLine("BellEye armor and shove, wrapped weak point, death, noise patrol, visibility, cone pulses, cooldown, and corrected rollback passed.");
    }

    private static void CheckRegularArrowFlight()
    {
        const int s = CoopWorld.Scale;
        var tuning = GameplayConfiguration.Current;
        CoopWorld Arena() => new(tuning, solo: true, arena: MovementChecks.FixtureArena) { Seeking = false };
        CoopWorld.Arrow Shot(int x, int y, int vx, int vy, int owner = 0) =>
            new() { Mode = 1, X = x * s, Y = y * s, Vx = vx * s, Vy = vy * s, Owner = owner, Cleared = 1 };
        static void Require(bool condition, string description)
        {
            if (!condition)
                throw new InvalidOperationException("Regular arrow check failed: " + description);
        }

        var skims = Arena();
        skims.Arrows[0] = Shot(148, 59, 7, 1);
        skims.Arrows[1] = Shot(79, 58, 1, -7, CoopWorld.GroundEnemy);
        skims.Arrows[2] = Shot(163, 56, 0, 7);
        var restoredSkims = Arena();
        restoredSkims.Load(skims.InitialSnapshot());
        skims.Step(0, 0);
        restoredSkims.Step(0, 0);
        bool canSkim = tuning.Arrows.ArrowTerrainSkimPercent * 7 >= 100;
        Require(skims.Arrows[0].Mode == (canSkim ? 1 : 2) && skims.Arrows[1].Mode == (canSkim ? 1 : 2) &&
            skims.Arrows[2].Mode == 2, "shallow floor and wall shots skim, direct shot sticks");
        if (canSkim)
            Require(skims.Arrows[0].Vy == 0 && skims.Arrows[0].Vx == 7 * s &&
                skims.Arrows[1].Vx == 0 && skims.Arrows[1].Vy == -7 * s, "skim removes only the blocked component");
        Require(skims.InitialSnapshot().AsSpan().SequenceEqual(restoredSkims.InitialSnapshot()), "terrain skim survives restore");

        var world = Arena();
        world.Arrows[0] = Shot(160, 207, 0, 7, CoopWorld.GroundEnemy);
        world.Arrows[1] = Shot(171, 213, 0, -7);
        world.Step(0, 0);
        Require(world.Arrows[0].Mode == 2 && world.Arrows[1].Mode == 1, "one-way terrain and enemy arrow persistence");
        Require((world.Sounds & WorldSound.Terrain) != 0, "terrain impact sound");
        world.Actors[0].X = 160 * s;
        world.Actors[0].Y = 205 * s;
        world.Actors[0].Ammo = tuning.Player.ArrowInventoryCapacity;
        for (int tick = 0; tick < 15; tick++)
            world.Step(0, 0);
        Require(world.Arrows[0].Mode == 2, "full quiver leaves an embedded arrow in the world");
        world.Actors[0].Ammo--;
        world.Step(0, 0);
        Require(world.Actors[0].Ammo == tuning.Player.ArrowInventoryCapacity && world.Arrows[0].Mode == 0,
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
        Require(world.Arrows[0].Vy == -tuning.Arrows.ArrowTinkHopSpeed * s / 60 &&
            world.Arrows[1].Vy == world.Arrows[0].Vy, "both tink arrows get the configured upward hop");
        var nearWall = Arena();
        nearWall.Arrows[0] = Shot(85, 48, 7, 0);
        nearWall.Arrows[1] = Shot(97, 48, -7, 0, CoopWorld.GroundEnemy);
        var wallRestored = Arena();
        wallRestored.Load(nearWall.InitialSnapshot());
        nearWall.Step(0, 0);
        wallRestored.Step(0, 0);
        Require(nearWall.Stats.Tinks == 1 && nearWall.InitialSnapshot().AsSpan().SequenceEqual(wallRestored.InitialSnapshot()),
            "head-on clash near terrain survives rollback");

        var parallel = Arena();
        parallel.Arrows[0] = Shot(85, 48, 7, 0);
        parallel.Arrows[1] = Shot(86, 48, 7, 0, CoopWorld.GroundEnemy);
        parallel.Step(0, 0);
        Require(parallel.Stats.Tinks == 0, "parallel arrows pass without deflecting");

        var separating = Arena();
        separating.Arrows[0] = Shot(85, 48, -7, 0);
        separating.Arrows[1] = Shot(86, 48, 7, 0, CoopWorld.GroundEnemy);
        separating.Step(0, 0);
        Require(separating.Stats.Tinks == 0, "arrows already moving apart do not deflect");
        var tink = new ArenaFeedback(new GameFeelTuning(), tuning);
        tink.Apply(FeedbackFrame.Capture(world));
        var heldArrow = tink.DrawnArrow(0, world.Arrows[0]);
        Require(heldArrow.Vx > 0 && world.Arrows[0].Vx < 0 && tink.Particles.Count == 10,
            "tink holds the incoming sprite while physics deflects the live arrow and emits sparks");
        for (int frame = 0; frame < new GameFeelTuning().ClashHoldFrames; frame++)
            tink.Advance();
        Require(tink.DrawnArrow(0, world.Arrows[0]).Vx < 0, "tink pose hold expires");
        int leftBounce = world.Arrows[0].Vx, rightBounce = world.Arrows[1].Vx;
        int fallTick = 1 - world.Arrows[0].Vy / ((tuning.Arrows.ArrowGravity * s + 1800) / 3600);
        for (int tick = 0; tick < fallTick; tick++)
        {
            leftBounce = leftBounce * (100 - tuning.Arrows.ArrowBounceHorizontalDragPercent) / 100;
            rightBounce = rightBounce * (100 - tuning.Arrows.ArrowBounceHorizontalDragPercent) / 100;
            world.Step(0, 0);
        }
        Require(world.Arrows[0].Vx == leftBounce && world.Arrows[1].Vx == rightBounce &&
            world.Arrows[0].Vy > 0 && world.Arrows[1].Vy > 0, "both tink arrows lose horizontal speed and fall");
        for (int tick = 0; tick < 60 && world.Arrows[0].Harmless > 0 && world.Arrows[0].Mode == 1; tick++)
            world.Step(0, 0);
        Require(world.Arrows[0].Mode == 1 && world.Arrows[0].Harmless == 0 &&
            world.Arrows[0].Vy * 60 >= tuning.Arrows.ArrowDeflectionLethalFallSpeed * s, $"gravity naturally rearms a high tink ({world.Arrows[0].Mode}, {world.Arrows[0].X / s}, {world.Arrows[0].Y / s}, {world.Arrows[0].Harmless}, {world.Arrows[0].Vy})");
        // Use the same deflection state on a clear falling approach to a living target.
        var falling = Arena();
        falling.Actors[0].Respawn = int.MaxValue;
        falling.Step(CoopInput.SpawnFlyer, 0);
        ref var flyer = ref falling.Actors[CoopWorld.FirstFlyer];
        flyer.SpawnUntil = 0;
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
        for (int id = CoopWorld.FirstFlyer; id < CoopWorld.BellEye; id++)
        {
            ref var light = ref world.Actors[id];
            light.SpawnUntil = 0;
            light.X = light.PatrolX = (143 + (id - CoopWorld.FirstFlyer) * 20) * s;
            light.Y = light.PatrolY = 37 * s;
        }
        world.Arrows[0] = Shot(133, 31, 7, 0);
        for (int tick = 0; tick < 6; tick++)
            world.Step(0, 0);
        Require(world.Stats.Hits == 2 && world.Arrows[0].Mode == 1 && world.Arrows[0].Vx == 7 * s,
            "two light flyers pierced by the same arrow");

        world = Arena();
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
                int speed = tuning.Arrows.ArrowLaunchSpeed * s / 60;
                if (x != 0 && y != 0)
                    speed = speed * 181 / 256;
                Require(launch.Vx == speed * x && launch.Vy == speed * y &&
                    launch.Cleared != 0 && world.Stats.Shots == 1 &&
                    world.Actors[0].Ammo == tuning.Player.StartingArrows - 1, "eight-way, charge-independent muzzle launch");
                Require((world.Sounds & WorldSound.Bow) != 0, "bow release sound");
            }
        }

        Console.WriteLine("Regular arrow launch, seeking, terrain, full inventory, tinks, rearming, light pierce passed.");
    }

    private static void CheckArrowAssist()
    {
        var tuning = GameplayConfiguration.Current;
        const int scale = CoopWorld.Scale;
        const int flyer = CoopWorld.FirstFlyer;
        const CoopInput aim = CoopInput.Right | CoopInput.Shoot;
        void Require(bool value, string message)
        {
            if (!value)
                throw new InvalidOperationException("Arrow assist: " + message);
        }

        CoopWorld Arena(int startX, int targetX, int targetY, bool seeking, ArenaPiece? obstacle, int startY = 90)
        {
            var pieces = new List<ArenaPiece>
            {
                new(ArenaPieceKind.Player1, startX, startY, 1, 1),
                new(ArenaPieceKind.Player2, 250, 160, 1, 1)
            };
            if (obstacle is { } piece)
                pieces.Add(piece);
            var world = new CoopWorld(tuning, solo: true, arena: new ArenaDefinition(pieces)) { Seeking = seeking };
            world.Actors[flyer] = new CoopWorld.Actor
                { Kind = ArenaPieceKind.Flyer, X = targetX * scale, Y = targetY * scale, PatrolX = targetX * scale, PatrolY = targetY * scale };
            return world;
        }

        foreach (var (name, startX, startY, targetX, targetY, obstacle, expectedTurn) in new[]
        {
            ("open", 100, 90, 124, 97, (ArenaPiece?)null, 1),
            ("solid wall", 100, 90, 124, 97, new ArenaPiece(ArenaPieceKind.Solid, 113, 78, 2, 20), 0),
            ("one-way from above", 100, 90, 124, 98, new ArenaPiece(ArenaPieceKind.OneWay, 111, 85, 18, 3), 0),
            ("one-way from below", 100, 90, 124, 79, new ArenaPiece(ArenaPieceKind.OneWay, 111, 77, 18, 3), -1),
            ("horizontal wrap", CoopWorld.Width - 10, 90, 16, 97, (ArenaPiece?)null, 1),
            ("vertical wrap", 100, 6, 124, 10, (ArenaPiece?)null, 1)
        })
        {
            var enabled = Arena(startX, targetX, targetY, true, obstacle, startY);
            var disabled = Arena(startX, targetX, targetY, false, obstacle, startY);
            enabled.Step(aim, 0);
            disabled.Step(aim, 0);
            Require(enabled.Stats.Shots == 0, name + " fired while held");
            var restored = Arena(startX, targetX, targetY, true, obstacle, startY);
            restored.Load(enabled.InitialSnapshot());
            enabled.Step(CoopInput.Right, 0);
            restored.Step(CoopInput.Right, 0);
            disabled.Step(CoopInput.Right, 0);
            if (tuning.Arrows.ArrowLaunchAssistRange == 28 && tuning.Arrows.ArrowLaunchAssistTurn == 128)
                Require(Math.Sign(enabled.Arrows[0].Vy) == expectedTurn, name + " launch correction");
            Require(enabled.Stats.Shots == 1 && disabled.Arrows[0].Vy == 0 &&
                enabled.InitialSnapshot().AsSpan().SequenceEqual(restored.InitialSnapshot()),
                name + " release, toggle, or rollback");
            var flight = Arena(startX, targetX, targetY, true, obstacle, startY);
            flight.Arrows[0] = new CoopWorld.Arrow
            {
                Mode = 1, Age = 1, Vx = 3 * scale, X = (startX + 5) * scale,
                Y = ((startY - 9 + CoopWorld.Height) % CoopWorld.Height) * scale
            };
            flight.Step(0, 0);
            if (tuning.Arrows.ArrowBurstTicks > 1 && tuning.Arrows.ArrowSeekTurn == 32 && tuning.Arrows.ArrowSeekingRange == 72)
                Require(Math.Sign(flight.Arrows[0].Vy) == expectedTurn, name + " early-flight steering");
            Console.WriteLine($"Assist {name}: release Vy {enabled.Arrows[0].Vy / (double)scale:0.000}, " +
                $"early-flight Vy {flight.Arrows[0].Vy / (double)scale:0.000} px/tick.");
        }

        var versusPieces = new[]
        {
            new ArenaPiece(ArenaPieceKind.Player1, 100, 90, 1, 1),
            new ArenaPiece(ArenaPieceKind.Player2, 124, 97, 1, 1)
        };
        var pvp = new ArenaDefinition(versusPieces, pvp: true);
        var pve = new ArenaDefinition(versusPieces);
        Require(LevelFiles.Decode(LevelFiles.Encode(pvp)).PvP &&
            !LevelFiles.Decode(LevelFiles.Encode(pve)).PvP &&
            !LevelFiles.Fingerprint(pvp).AsSpan().SequenceEqual(LevelFiles.Fingerprint(pve)),
            "level mode survives replay serialization and distinguishes peer fingerprints");
        foreach (var arena in new[] { pvp, pve })
        {
            var launch = new CoopWorld(tuning, arena: arena);
            launch.Step(aim, 0);
            launch.Step(CoopInput.Right, 0);
            if (tuning.Arrows.ArrowLaunchAssistRange == 28 && tuning.Arrows.ArrowLaunchAssistTurn == 128)
                Require((launch.Arrows[0].Vy > 0) == arena.PvP, "launch assist against another player follows level mode");

            var flight = new CoopWorld(tuning, arena: arena);
            flight.Arrows[0] = new CoopWorld.Arrow
                { Mode = 1, X = 105 * scale, Y = 81 * scale, Vx = 3 * scale, Age = 1 };
            flight.Step(0, 0);
            if (tuning.Arrows.ArrowBurstTicks > 1 && tuning.Arrows.ArrowSeekTurn == 32 && tuning.Arrows.ArrowSeekingRange == 72)
                Require((flight.Arrows[0].SeekTarget == 2 && flight.Arrows[0].Vy > 0) == arena.PvP,
                    "early seeking against another player follows level mode");
        }
        Console.WriteLine("PvP and PvE level fingerprints, replay mode, and player-to-player arrow assist passed.");

        var early = Arena(30, 156, 102, true, null);
        var off = Arena(30, 156, 102, false, null);
        foreach (var world in new[] { early, off })
            world.Arrows[0] = new CoopWorld.Arrow
                { Mode = 1, X = 110 * scale, Y = 80 * scale, Vx = 3 * scale, Age = 1 };
        early.Step(0, 0);
        off.Step(0, 0);
        if (tuning.Arrows.ArrowBurstTicks > 1 && tuning.Arrows.ArrowSeekTurn >= 2 && tuning.Arrows.ArrowSeekingRange >= 50)
            Require(early.Arrows[0].SeekTarget == flyer + 1 && early.Arrows[0].Vy > 0 && off.Arrows[0].Vy == 0,
                "early steering should turn before gravity");
        Console.WriteLine($"Assist flight tick 2: Vy {early.Arrows[0].Vy / (double)scale:0.000} px/tick (off: {off.Arrows[0].Vy / (double)scale:0.000}).");

        foreach (var world in new[] { early, off })
        {
            world.Arrows[0].Age = tuning.Arrows.ArrowBurstTicks;
            world.Arrows[0].Vy = 0;
            world.Step(0, 0);
        }
        Require(early.Arrows[0].SeekTarget == 0 && early.Arrows[0].Vy == off.Arrows[0].Vy && off.Arrows[0].Vy > 0,
            "gravity starts without seeking");
        Console.WriteLine($"Assist gravity tick {tuning.Arrows.ArrowBurstTicks + 1}: Vy {early.Arrows[0].Vy / (double)scale:0.000} px/tick, seeking off.");
    }

    private static CoopInput Script(int slot, int tick)
    {
        if (tick < 140)
        {
            if (slot == 0 && tick == 55)
                return CoopInput.SpawnArcher;
            if (slot == 1 && tick == 0)
                return CoopInput.Right | CoopInput.Down | CoopInput.Dodge;
            if (slot == 1 && tick == 25)
                return CoopInput.SpawnFlyer;
            if (slot == 1 && tick == 125)
                return CoopInput.SpawnBellEye;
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
        int platformArrowDrops = 0, slideFrames = 0;
        var previousSupports = new int[CoopWorld.ArrowCapacity];
        var confirmedWorld = new CoopWorld(GameplayConfiguration.Current, arena: replay.World.Arena, playerCount: replay.World.PlayerCount);
        while (!replay.Finished)
        {
            replay.Update(0, (frame, state) =>
            {
                if (frame != expectedFrame++)
                    throw new InvalidOperationException($"Missing confirmed checksum before frame {frame}.");
                confirmedWorld.Load(state);
                if (confirmedWorld.Actors[0].Slide != 0 || confirmedWorld.Actors[1].Slide != 0)
                    slideFrames++;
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
            verified = expectedFrame, platformArrowDrops, slideFrames, s.Wave, confirmedWorld.WavesCleared, s.Hits, s.Shots, s.EnemyShots, s.BrokenTiles, s.FallenTiles, s.Wraps,
            s.Respawns, s.Stomps, s.Catches, s.Tinks, s.Pickups, s.Crushed, s.Spawned
        }));
        if (expectedFrame == 0 || expectedFrame != confirmedWorld.Tick)
            throw new InvalidOperationException("Replay has no usable confirmed checksum history.");
        if (requireCoverage && (expectedFrame < 200 || s.Shots == 0 || s.Spawned < 2 ||
            s.BrokenTiles == 0 || s.FallenTiles == 0 || s.Wraps == 0 || platformArrowDrops == 0))
            throw new InvalidOperationException("Replay did not exercise the required co-op events.");
    }
}
