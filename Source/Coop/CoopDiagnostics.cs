using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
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
                    Array.IndexOf(args, "--ready-check") >= 0);
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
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
        CheckHostInput();
        CheckPlaygroundTools();
        CheckArrowTuning();
        CheckArrowSupports();
        CheckFallingPlatformRetrigger();
        CheckFallingPlatformCrush();
        CheckMovingTerrainAndSpawning();
        CheckFlying3();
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
            archer.Ammo != 5 || archer.CatchStop != tuning.CatchStopTicks)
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
        if (pickup.Stats.Pickups != 1 || pickup.Actors[0].Ammo != 5)
            throw new InvalidOperationException("Pickup failed at its expanded wrap boundary.");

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
        if (dodge.Stats.Catches != 1 || dodge.Stats.Hits != 0 || dodge.Actors[0].Ammo != 5)
            throw new InvalidOperationException("Active dodge did not catch an arrow on the pickup boundary.");

        var dashPickup = AtSeam();
        ArrowAt(dashPickup, halfPickup - 1, 2);
        dashPickup.Step(CoopInput.Right | CoopInput.Dodge, 0);
        if (dashPickup.Stats.Pickups != 1 || dashPickup.Actors[0].Ammo != 5)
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
        if (world.Tiles[0].Mode != 1 || world.Stats.Pickups != 1 || enemy.Ammo != 4)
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

    private static void CheckFallingPlatformRetrigger()
    {
        const int scale = CoopWorld.Scale;
        foreach (bool solo in new[] { true, false })
        {
            var world = new CoopWorld(GameplayConfiguration.Current, solo);
            for (int i = 1; i < world.Actors.Length; i++)
                world.Actors[i].Respawn = int.MaxValue;

            for (int landing = 1; landing <= 2; landing++)
            {
                ref var player = ref world.Actors[0];
                player.X = 46 * scale;
                player.Y = 96 * scale + 1;
                player.Vx = player.Vy = 0;
                for (int tick = 0; tick < 30 && world.Tiles[0].Mode == 0; tick++)
                    world.Step(0, 0);
                if (world.Tiles[0].Mode != 1 || player.Y >= world.Tiles[0].Y)
                    throw new InvalidOperationException("A fractional landing did not arm the falling platform.");

                // Stand on a different platform while the activated tile completes its cycle.
                player.X = 160 * scale;
                player.Y = 130 * scale;
                for (int tick = 0; tick < 300 && world.Tiles[0].Mode != 0; tick++)
                    world.Step(0, 0);
                if (world.Tiles[0].Mode != 0 || world.Stats.FallenTiles != landing ||
                    world.Stats.Respawns != 0 || player.Respawn != 0)
                    throw new InvalidOperationException("Falling platform did not reset during the same life.");
            }
        }
        Console.WriteLine("Falling platform triggered twice in one life in solo and co-op.");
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
            world.Arrows[0] = new CoopWorld.Arrow { Mode = 1, Owner = 0, X = 107 * scale, Y = 90 * scale, Vx = 4 * scale };
            world.Step(0, 0);
            if (world.Tiles[1].Mode != 3 || world.Arrows[0].Mode != 1 || world.Arrows[0].Vx != 0)
                throw new InvalidOperationException("Arrow failed to drop when it broke terrain.");
            world.Step(0, 0);
            if (world.Arrows[0].Vy <= 0)
                throw new InvalidOperationException("Arrow stayed in the air after breaking terrain.");
        }
        Console.WriteLine("Solo and co-op platform attachment, drop, and rollback restore checks passed.");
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

    private static void Peer(int slot, ushort port, string remote, int ticks, string output, bool managed, int delayMs, byte inputDelay, byte prediction, bool negotiate)
    {
        ReadyCheck check = null;
        GekkoSession OpenAfterReady()
        {
            ulong peer = (ulong)(2 - slot);
            IRollbackTransport wire = new LocalUdpDatagrams(port, remote, delayMs);
            if (managed)
                wire = new MatchDatagrams(wire, new Guid("14ff1b9b-628a-4731-9c3b-29d2f9570e2b"));
            check = new ReadyCheck(wire);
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
                true, check.Profile.Delay, check.Profile.Window);
        }

        using var session = negotiate ? OpenAfterReady() : managed
            ? GekkoSession.ConnectTransport(slot, (ulong)(2 - slot),
                new MatchDatagrams(new LocalUdpDatagrams(port, remote, delayMs),
                    new Guid("14ff1b9b-628a-4731-9c3b-29d2f9570e2b")), true, inputDelay, prediction)
            : delayMs > 0
                ? GekkoSession.ConnectTransport(slot, (ulong)(2 - slot),
                    new LocalUdpDatagrams(port, remote, delayMs), true, inputDelay, prediction)
                : GekkoSession.Connect(slot, port, remote, true, inputDelay, prediction);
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
                world.BodyHeight(id, flyer) != 30 || world.Actors[CoopWorld.GroundEnemy].Ammo != 3)
                throw new InvalidOperationException("Flying3 spawn or archer ammo was incorrect.");

            for (int hit = 1; hit <= 3; hit++)
            {
                world.Arrows[0] = new CoopWorld.Arrow { Mode = 3, Owner = 0, PendingTarget = id, PendingUntil = world.Tick + 1 };
                var restored = new CoopWorld(tuning, solo);
                restored.Load(world.InitialSnapshot());
                world.Step(0, 0);
                restored.Step(0, 0);
                if (flyer.Shield != Math.Max(0, 2 - hit) || (flyer.Respawn != 0) != (hit == 3) ||
                    (world.Arrows[0].Ricochet != 0) != (hit < 3) ||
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
            for (int frame = 0; frame < 14; frame++)
                world.Step(0, 0);
            if (arrow.Mode == 0 || (impactX - arrow.X) * direction < 18 * scale || world.Stats.Hits != 1)
                throw new InvalidOperationException("Flying3's deflected arrow did not visibly travel away without a second hit.");
        }
        Console.WriteLine("Archer starting ammo and Flying3 spawn, shields, defeat and restore passed in solo and co-op.");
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
        var confirmedWorld = new CoopWorld(GameplayConfiguration.Current);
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
