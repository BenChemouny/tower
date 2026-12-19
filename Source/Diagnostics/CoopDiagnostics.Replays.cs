using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Session.Playback;
using Tower.Simulation;

namespace Tower.Diagnostics;

internal static partial class CoopDiagnostics
{
    private sealed record ReplaySummary(
        [property: JsonPropertyName("verified")] int Verified,
        [property: JsonPropertyName("platformArrowDrops")] int PlatformArrowDrops,
        [property: JsonPropertyName("slideFrames")] int SlideFrames,
        [property: JsonPropertyName("dashShotFrames")] int DashShotFrames,
        int Wave, bool WavesCleared, int Hits, int Shots, int EnemyShots, int BrokenTiles,
        int FallenTiles, int Wraps, int Respawns, int Stomps, int Catches, int Tinks,
        int Pickups, int Crushed, int Spawned, int BossOverlapFrames, int BossSlamFrames, int BellWaves, int CoreFrames,
        int ArmoredFrames, int SweepFrames, int StoredFrames, int LockedFrames, int ExposedFrames);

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
        int armoredFrames = 0, sweepFrames = 0, storedFrames = 0, lockedFrames = 0, exposedFrames = 0;
        int expectedFrame = 0, overlapFrames = 0, slamFrames = 0, waves = 0, coreFrames = 0;
        int platformArrowDrops = 0, slideFrames = 0, dashShotFrames = 0, previousShots = 0;
        var previousSupports = new int[CoopWorld.ArrowCapacity];
        var confirmedWorld = new CoopWorld(replay.World.Tuning, arena: replay.World.Arena, playerCount: replay.World.PlayerCount);
        var previousPlayers = confirmedWorld.Actors[..confirmedWorld.PlayerCount].ToArray();
        while (!replay.Finished)
        {
            replay.Update(0, (frame, state) =>
            {
                if (frame != expectedFrame++)
                    throw new InvalidOperationException($"Missing confirmed checksum before frame {frame}.");
                confirmedWorld.Load(state);
                foreach (ref readonly var boss in confirmedWorld.Bosses)
                {
                    if (boss.Mode == BossMode.Collector)
                    {
                        bool stored = false, locked = false;
                        foreach (ref readonly var socket in confirmedWorld.Sockets)
                        {
                            stored |= socket.Occupied;
                            locked |= socket.Target != 0;
                        }
                        if (stored) storedFrames++;
                        if (locked) lockedFrames++;
                        if (boss.Emitter.Step == BossStep.Recover) exposedFrames++;
                    }
                    if (boss.Motion.Step != BossStep.Idle && (boss.Hand.Step != BossStep.Idle || boss.Phase == 2) &&
                        boss.Emitter.Step is BossStep.Warning or BossStep.Fire) overlapFrames++;
                    if (boss.Hand.Step == BossStep.Slam || boss.Motion.Step == BossStep.Slam) slamFrames++;
                    if (confirmedWorld.BellWaveDistance(boss) == 0) waves++;
                    if (boss.OpenCore && boss.Emitter.Step == BossStep.Fire) coreFrames++;
                }
                foreach (ref readonly var part in confirmedWorld.Parts)
                {
                    if (part.Role == PartRole.Head && part.Armor != 0) armoredFrames++;
                    if (part.Step == PartStep.Slam) slamFrames++;
                    if (part.Step is PartStep.Sweep or PartStep.Clap) sweepFrames++;
                }
                if (confirmedWorld.Stats.Shots > previousShots)
                    for (int slot = 0; slot < previousPlayers.Length; slot++)
                    {
                        var actor = confirmedWorld.Actors[slot];
                        var before = previousPlayers[slot];
                        if (before.Dash > 0 && actor.Dash == 0 && actor.Ammo < before.Ammo &&
                            actor.Generation == before.Generation)
                        {
                            dashShotFrames++;
                            break;
                        }
                    }
                previousShots = confirmedWorld.Stats.Shots;
                confirmedWorld.Actors[..confirmedWorld.PlayerCount].CopyTo(previousPlayers);
                if (confirmedWorld.Actors[0].Slide != 0 || confirmedWorld.Actors[1].Slide != 0)
                    slideFrames++;
                for (int i = 0; i < previousSupports.Length; i++)
                {
                    var arrow = confirmedWorld.Arrows[i];
                    int previousSupport = previousSupports[i];
                    if (previousSupport > 0 && previousSupport <= confirmedWorld.Tiles.Length && arrow.Mode == 1 && arrow.SupportTile == 0 &&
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
        var summary = new ReplaySummary(expectedFrame, platformArrowDrops, slideFrames, dashShotFrames,
            s.Wave, confirmedWorld.WavesCleared, s.Hits, s.Shots, s.EnemyShots, s.BrokenTiles, s.FallenTiles,
            s.Wraps, s.Respawns, s.Stomps, s.Catches, s.Tinks, s.Pickups, s.Crushed, s.Spawned, overlapFrames, slamFrames, waves, coreFrames,
            armoredFrames, sweepFrames, storedFrames, lockedFrames, exposedFrames);
        Console.WriteLine(JsonSerializer.Serialize(summary, DiagnosticsJson.Default.ReplaySummary));
        if (expectedFrame == 0 || expectedFrame != confirmedWorld.Tick)
            throw new InvalidOperationException("Replay has no usable confirmed checksum history.");
        if (requireCoverage && (expectedFrame < 200 || s.Shots == 0 || s.Spawned < 2 ||
            s.BrokenTiles == 0 || s.FallenTiles == 0 || s.Wraps == 0 || platformArrowDrops == 0))
            throw new InvalidOperationException("Replay did not exercise the required co-op events.");
    }

    private static void CheckWallJumpReplay(string path)
    {
        var playback = new PracticeReplay.Playback(File.ReadAllBytes(path));
        var fixedWorld = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: playback.World.Arena);
        bool checkedStraight = false, checkedDiagonal = false;
        while (playback.Position < playback.FrameCount)
        {
            var before = playback.World.Actors[0];
            int dashAge = playback.World.ActionTick - before.DashStarted + 1;
            if (before.Dash > 0)
                fixedWorld.Load(playback.World.InitialSnapshot());
            playback.Advance();
            if (before.Dash == 0 || before.DodgeDirY >= 0 || dashAge >= fixedWorld.Tuning.Player.DodgeTicks ||
                playback.World.Actors[0].Dash == 0)
                continue;
            var launch = playback.World.Impacts.SingleOrDefault(impact => impact.Kind == ImpactKind.WallJump && impact.Target == 0);
            if (launch.Kind != ImpactKind.WallJump)
                continue;

            fixedWorld.Step(playback.AppliedInput, 0, playback.Assist);
            int launchTick = fixedWorld.Tick;
            if (!fixedWorld.Impacts.Any(impact => impact.Kind == ImpactKind.WallJump && impact.Target == 0 &&
                    impact.Vx == launch.Vx && impact.Vy == launch.Vy) ||
                CoopWorld.IsCatchProtected(fixedWorld.Actors[0]) ||
                fixedWorld.Actors[0].Cooldown != fixedWorld.Tuning.Player.DodgeCooldownTicks)
                throw new InvalidOperationException($"Fixed wall jump at tick {launchTick} did not preserve its launch or cancel dodge.");

            int untilExpiry = fixedWorld.Tuning.Player.DodgeTicks - dashAge;
            for (int i = 0; i < untilExpiry; i++)
            {
                if (!playback.Advance())
                    throw new InvalidOperationException("Replay ended before the original dash expiry.");
                fixedWorld.Step(playback.AppliedInput, 0, playback.Assist);
            }

            var old = playback.World.Actors[0];
            var repaired = fixedWorld.Actors[0];
            if (old.Vx != 0 || old.Vy < 0 || repaired.Dash != 0 ||
                Math.Sign(repaired.Vx) != Math.Sign(launch.Vx) || repaired.Vy >= 0)
                throw new InvalidOperationException($"Fixed wall jump at tick {launchTick} did not outlast the original dash.");
            Console.WriteLine($"Wall jump at tick {launchTick}, dash age {dashAge}: " +
                $"at old expiry velocity ({old.Vx}, {old.Vy}) -> ({repaired.Vx}, {repaired.Vy}) fixed units/tick.");
            checkedStraight |= before.DodgeDirX == 0;
            checkedDiagonal |= before.DodgeDirX != 0;
        }
        if (!checkedStraight || !checkedDiagonal)
            throw new InvalidOperationException("Replay must reproduce both straight-up and diagonal dash wall jump cutoffs.");
    }
}
