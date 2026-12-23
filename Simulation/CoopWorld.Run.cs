using System;
using System.Runtime.InteropServices;

namespace Tower.Simulation;

// Immutable for the lifetime of a match, including retries, replays and rollback.
internal readonly record struct MatchRules(int Respawns, int Rounds)
{
    public static MatchRules Default => new(3, 3);
    public bool Valid => Respawns is >= 0 and <= 9 && Rounds is >= 1 and <= 99;
}

public sealed partial class CoopWorld
{
    public enum RunPhase { None, Playing, Victory, Defeat, RoundOver }
    public int RoundLimit => Tuning.Rules.Rounds;
    public int RespawnsLeft(int slot)
    {
        int left = Tuning.Rules.Respawns;
        if (SnapshotVersion < 56)
        {
            foreach (var player in Results) left -= player.Deaths;
        }
        else left -= results[slot].Deaths + revivals[slot].Gifts;
        return Math.Max(0, left);
    }

    // During results the host can use the three debug-spawn bits together.
    // No controller action generates this combination, and runs disable debug spawning.
    public const CoopInput RetryRun = SpawnCommands;

    // Only meaningful in PvE results. In Relay the same two bits mean Continue.
    public const CoopInput RetryBoss = CoopInput.SpawnArcher | CoopInput.SpawnBellEye;
    public int BossCheckpoint
    {
        get
        {
            if (SnapshotVersion < 68 || InRelay || !RunEnded || !Arena.IsBossLevel) return 0;
            int wave = 0;
            foreach (var spawn in Arena.Enemies)
                if (spawn.Boss is BossMode.Bell or BossMode.Colossus or BossMode.Collector && spawn.Wave < counters.Wave)
                    wave = Math.Max(wave, spawn.Wave);
            return wave;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RunState
    {
        public RunPhase Phase;
        public int Started, Finished;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PlayerResult
    {
        public int Eliminations, Deaths;
    }

    public RunPhase Phase => run.Phase;
    public bool InRun => Phase != RunPhase.None;
    public bool RunEnded => Phase is RunPhase.Victory or RunPhase.Defeat or RunPhase.RoundOver;
    public int RunStartTick => run.Started;
    public int RunEndTick => run.Finished;
    public int RunTicks => (RunEnded ? run.Finished : Tick) - run.Started;
    public ReadOnlySpan<PlayerResult> Results => results.AsSpan(0, PlayerCount);

    private int PlayerRespawn(int slot)
    {
        if (!InRun)
            return ActionTick + Tuning.Player.Respawn.DelayTicks;

        if (InRelay) return int.MaxValue;
        bool reserved = RespawnsLeft(slot) > 0;
        if (UsesRevivals) revivals[slot].DeathTick = ActionTick;
        results[slot].Deaths++;
        return reserved ? ActionTick + Tuning.Player.Respawn.DelayTicks : int.MaxValue;
    }

    private void ResolveRun()
    {
        // Resolve the entire action tick before deciding. A simultaneous final kill wins.
        if (counters.Wave == Arena.WaveCount && WaveEnemiesRemaining == 0)
        {
            counters.Wave++;
            run.Phase = RunPhase.Victory;
        }
        else
        {
            // A finite timer (even a blocked spawn) is an already-paid return.
            for (int i = 0; i < PlayerCount; i++)
                if (actors[i].Respawn != int.MaxValue)
                    return;
            run.Phase = RunPhase.Defeat;
            FailEncounters();
        }
        run.Finished = Tick;
    }

    private void RestartRun(int firstWave = 0)
    {
        int weapons = WeaponMask;
        // Keep the Gekko frame clock monotonic. AI, movement and combat use attempt-relative time.
        counters = new Counters { Tick = Tick, Wave = firstWave };
        run = new RunState { Phase = RunPhase.Playing, Started = Tick };
        Array.Clear(actors);
        Array.Clear(arrows);
        Array.Clear(bullets);
        Array.Clear(tiles);
        Array.Clear(previousSpawnInputs);
        Array.Clear(introInputs);
        Array.Clear(collectedPickups);
        Array.Clear(corpses);
        Array.Clear(chakrams);
        Array.Clear(guards);
        Array.Clear(chakramSupports);
        Array.Clear(chakramThrowers);
        Array.Clear(results);
        Array.Clear(revivals);
        InitializeArena(weapons & 15, weapons >> 4);
    }
}
