using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Session.Steam;
using Tower.Simulation;

namespace Tower.Diagnostics;

internal static partial class CoopDiagnostics
{
    public static int Run(string[] args)
    {
        try
        {
            if (args[0] == "--check-simulation")
            {
                CheckSimulation();
                int wallJumpReplay = Array.IndexOf(args, "--wall-jump-replay");
                if (wallJumpReplay >= 0)
                    CheckWallJumpReplay(args[wallJumpReplay + 1]);
            }
            else if (args[0] == "--check-steam")
                return CheckSteam(args);
            else if (args[0] == "--verify-replay")
                Verify(args[1], args[2], Array.IndexOf(args, "--require-coverage") >= 0);
            else
                Peer(int.Parse(args[1]), ushort.Parse(args[2]), args[3], int.Parse(args[4]), args[5], Array.IndexOf(args, "--managed-adapter") >= 0, ReadOption(args, "--outbound-delay-ms", 0),
                    checked((byte)ReadOption(args, "--input-delay", GekkoSession.DefaultLocalDelay)),
                    checked((byte)ReadOption(args, "--rollback-window", GekkoSession.DefaultPrediction)),
                    Array.IndexOf(args, "--ready-check") >= 0, ReadLevel(args),
                    ReadOption(args, "--players", 2), Array.IndexOf(args, "--wave-fixture") >= 0,
                    Array.IndexOf(args, "--boss-fixture") >= 0);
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
        if (Array.IndexOf(args, "--boss-fixture") >= 0)
        {
            var editor = new Session.Tools.LevelEditor(Session.Tools.LevelEditor.NewBossLevel("world1", "world1-1"));
            var settings = editor.BossSettings;
            editor.Select(new ArenaPoint(172, 180), p => p.Kind == ArenaPieceKind.Player1Spawn);
            editor.MoveSelected(new ArenaPoint(38, 0));
            editor.SetBossSettings(settings with
            {
                Duo = settings.Duo with { Health = 3 }, Hover = new() { Amplitude = 0, Lift = 0 },
                Toll = settings.Toll with { SwingTicks = 90 },
                Targeting = new() { Policy = TargetPolicy.Farthest, AvoidRepeat = false },
                Volley = settings.Volley with { Rays = 3, Speed = 24 }
            });
            return LevelFiles.Decode(LevelFiles.Encode(editor.Validate()));
        }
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
        CheckGlassAndCrusher();
        CheckHostInput();
        CheckSoundTimeline();
        CheckJumpAndCatchRollback();
        CheckDodgeAndBowRollback();
        CheckArenaFeedback();
        CheckArenaLightWrap();
        CheckContactShadows();
        CheckChakramColor();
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
}
