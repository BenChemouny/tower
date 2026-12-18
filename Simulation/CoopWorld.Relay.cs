using System;
using System.Runtime.InteropServices;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    public const int LastShotTicks = 30, ReadyTicks = 54, OpeningTicks = 96;
    public const int ReplayFrames = 100, ReplayTail = 16, ResultDelay = 48;
    public const CoopInput ContinueRound = CoopInput.SpawnArcher | CoopInput.SpawnBellEye;
    public const CoopInput ReplayRound = CoopInput.SpawnArcher | CoopInput.SpawnFlyingEye;

    [StructLayout(LayoutKind.Sequential)]
    private struct RelayState
    {
        public int Round, LastStanding, Winner, ReplayStart;
    }

    public bool InRelay => relay.Round != 0;
    public int Round => relay.Round;
    public int RoundWinner => relay.Winner - 1;
    public ReadOnlySpan<int> Points => points.AsSpan(0, PlayerCount);
    public int RoundIntroTicks => ReadyTicks + (Round == 1 ? OpeningTicks : 0);
    public bool WatchingRound => relay.ReplayStart != 0;
    public int ReplayFirstTick => Math.Max(run.Started + RoundIntroTicks + 1, run.Finished + ReplayTail - ReplayFrames + 1);
    public int ReplayLastTick => run.Finished + ReplayTail;
    public int ReplayTick => ReplayFirstTick + (Tick - relay.ReplayStart) / 2;

    private void StartRound(bool rematch)
    {
        if (rematch) Array.Clear(points);
        relay = new RelayState { Round = rematch ? 1 : Round + 1 };
        RestartRun();
        // Keep controller, equipment and host slots stable for spectators and rematches.
        for (int i = 0; i < PlayerCount; i++)
            if (!PlaysRound(i))
                actors[i].Respawn = int.MaxValue;
    }

    public bool PlaysRound(int slot)
    {
        if (SnapshotVersion < 57 || Round <= RoundLimit) return true;
        // Compare the scores at entry, including when viewing a completed round.
        int EntryScore(int i) => points[i] - (RunEnded && RoundWinner == i ? 1 : 0);
        for (int i = 0; i < PlayerCount; i++)
            if (EntryScore(i) > EntryScore(slot)) return false;
        return true;
    }

    private void ResolveRound()
    {
        int survivor = -1;
        for (int i = 0; i < PlayerCount; i++)
        {
            if (actors[i].Respawn != 0) continue;
            if (survivor >= 0) return;
            survivor = i;
        }

        // Keep the arena live briefly so a final shot, fall or trade can deny the point.
        if (survivor >= 0)
        {
            if (relay.LastStanding == 0) relay.LastStanding = Tick;
            if (Tick - relay.LastStanding < LastShotTicks) return;
            points[survivor]++;
        }
        relay.Winner = survivor + 1;
        run.Phase = RunPhase.RoundOver;
        run.Finished = Tick;
    }

    private int MatchWinner()
    {
        if (SnapshotVersion < 56)
            return RoundWinner >= 0 && points[RoundWinner] == 3 ? RoundWinner : -1;
        if (Round < RoundLimit) return -1;

        // Draws consume a round. A tie for first extends play until there is one leader.
        int best = -1, leader = -1;
        for (int i = 0; i < PlayerCount; i++)
        {
            if (points[i] > best)
            {
                best = points[i];
                leader = i;
            }
            else if (points[i] == best) leader = -1;
        }
        return leader;
    }

    private void StepRelayResult(CoopInput host)
    {
        if (WatchingRound)
        {
            if (ReplayTick > ReplayLastTick) relay.ReplayStart = 0;
            return;
        }
        if (Tick - run.Finished < ResultDelay)
        {
            StepCorpses();
            return;
        }

        // These commands use the existing input stream. A delayed continue cannot
        // trigger a rematch, even if Gekko predicts it for several more ticks.
        var command = host & SpawnCommands;
        if (Phase == RunPhase.Victory)
        {
            if (command == RetryRun) StartRound(true);
        }
        else if (command == ReplayRound)
            relay.ReplayStart = Tick;
        else if (command == ContinueRound)
        {
            int winner = MatchWinner();
            if (winner >= 0)
            {
                relay.Winner = winner + 1;
                run.Phase = RunPhase.Victory;
                run.Finished = Tick;
            }
            else StartRound(false);
        }
    }
}
