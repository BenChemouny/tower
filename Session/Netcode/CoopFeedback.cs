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
    private readonly FeedbackFrame[] pending = new FeedbackFrame[32];
    private int playedThrough;

    public void Record(FeedbackFrame frame)
    {
        if (frame.Tick > playedThrough)
            pending[frame.Tick % pending.Length] = frame;
    }

    public void PlayThrough(int tick, Action<FeedbackFrame> play)
    {
        while (playedThrough < tick)
        {
            int index = ++playedThrough % pending.Length;
            var frame = pending[index];
            pending[index] = default;
            if (frame.Sounds != WorldSound.None || frame.Impacts is { Length: > 0 })
                play(frame);
        }
    }

    public void Reset()
    {
        Array.Clear(pending);
        playedThrough = 0;
    }
}
