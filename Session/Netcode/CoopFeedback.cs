using System;

using Tower.Simulation;

namespace Tower.Session.Netcode;

internal readonly record struct FeedbackFrame(int Tick, WorldSound Sounds, WorldImpact[] Impacts)
{
    public static FeedbackFrame Capture(CoopWorld world)
    {
        var impacts = world.Impacts;
        var copy = impacts.Count == 0 ? Array.Empty<WorldImpact>() : new WorldImpact[impacts.Count];
        for (int i = 0; i < copy.Length; i++)
            copy[i] = impacts[i];
        return new FeedbackFrame(world.Tick, world.Sounds, copy);
    }
}

internal sealed class CoopFeedback
{
    // The prediction window is at most 18 ticks. Leave room for rewritten
    // frames and the newly advanced frame before playing stable ticks.
    private const int Capacity = 32;
    private readonly FeedbackFrame[] pending = new FeedbackFrame[Capacity];
    // Primary and alternate fire can each launch an arrow on the same tick.
    // Use launch order within that actor's tick; rollback can reassign arrow slots.
    private struct PlayedActions
    {
        public WorldSound Singles;
        public int BowReleases;
        public int PerfectBlockActors;
    }
    private readonly PlayedActions[] localActionsPlayed = new PlayedActions[Capacity];
    private int playedThrough;

    public void Record(FeedbackFrame frame)
    {
        if (frame.Tick > playedThrough)
            pending[frame.Tick % pending.Length] = frame;
    }

    public void Present(int visibleTick, int confirmedTick, int localSlot, Action<FeedbackFrame> play, int localActorMask = 0)
    {
        // Only inspect the final timeline after all loads and advances in the update.
        for (int tick = playedThrough + 1; tick <= visibleTick; tick++)
        {
            int index = tick % pending.Length;
            var frame = pending[index];
            bool confirmed = tick <= confirmedTick;
            if (frame.Tick == tick)
                PresentFrame(frame, confirmed, localSlot, localActorMask | (1 << localSlot), ref localActionsPlayed[index], play);
            if (confirmed)
            {
                playedThrough = tick;
                pending[index] = default;
                localActionsPlayed[index] = default;
            }
        }
    }

    private static void PresentFrame(FeedbackFrame frame, bool confirmed, int localSlot, int localActorMask,
        ref PlayedActions played, Action<FeedbackFrame> play)
    {
        int localReleases = 0;
        WorldSound actionSounds = WorldSound.None;
        foreach (var impact in frame.Impacts)
        {
            var sound = LocalActionSound(impact);
            if (sound == WorldSound.None)
                continue;
            actionSounds |= sound;
            // A volley produces one cue per defender. Remember predicted cues across
            // rewrites at this tick, including a second controller on the same peer.
            if (sound == WorldSound.PerfectBlock)
            {
                int defender = 1 << impact.Target;
                if ((!confirmed && (localActorMask & defender) == 0) ||
                    (played.PerfectBlockActors & defender) != 0) continue;
                played.PerfectBlockActors |= defender;
            }
            else if (impact.Target == localSlot)
            {
                if (sound == WorldSound.Bow)
                {
                    if (++localReleases <= played.BowReleases)
                        continue;
                    played.BowReleases = localReleases;
                }
                else
                {
                    if ((played.Singles & sound) != 0)
                        continue;
                    played.Singles |= sound;
                }
            }
            else if (!confirmed)
                continue;
            play(new FeedbackFrame(frame.Tick, sound, [impact]));
        }

        if (!confirmed)
            return;
        if (actionSounds != WorldSound.None)
            frame = frame with
            {
                Sounds = frame.Sounds & ~actionSounds,
                Impacts = Array.FindAll(frame.Impacts, impact => LocalActionSound(impact) == WorldSound.None)
            };
        if (frame.Sounds != WorldSound.None || frame.Impacts.Length > 0)
            play(frame);
    }

    // Other impacts (including catches) stay with their sounds in the confirmed batch.
    private static WorldSound LocalActionSound(WorldImpact impact) => impact.Kind switch
    {
        ImpactKind.Jump or ImpactKind.WallJump => WorldSound.Jump,
        ImpactKind.PerfectBlock => WorldSound.PerfectBlock,
        ImpactKind.DodgeStart => WorldSound.Dash,
        ImpactKind.BowRelease or ImpactKind.ArcherRelease => WorldSound.Bow,
        _ => WorldSound.None
    };

    public void Reset()
    {
        Array.Clear(pending);
        Array.Clear(localActionsPlayed);
        playedThrough = 0;
    }
}
