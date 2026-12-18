using Tower.Simulation;

namespace Tower.Session.Playback;

// A presentation cache, never read by Step. Every resimulated tick replaces
// the prediction at that tick, even when Gekko advances a whole batch at once.
internal sealed class RoundClip
{
    // Leave room for an 18-frame rewind across the end of the round.
    private const int Capacity = CoopWorld.ReplayFrames + 24;
    private readonly byte[][] frames = new byte[Capacity][];
    private readonly int[] ticks = new int[Capacity];
    private CoopWorld view;

    public void Capture(CoopWorld world)
    {
        if (!world.InRelay || world.Phase == CoopWorld.RunPhase.Victory ||
            world.RunTicks <= world.RoundIntroTicks || world.RunEnded && world.Tick > world.ReplayLastTick)
            return;
        int slot = world.Tick % Capacity;
        ticks[slot] = world.Tick;
        world.Save(frames[slot] ??= new byte[world.SnapshotSize]);
    }

    public CoopWorld Frame(CoopWorld live)
    {
        if (!live.WatchingRound) return live;
        int tick = live.ReplayTick;
        int slot = tick % Capacity;
        if (ticks[slot] != tick) return live;
        view ??= new CoopWorld(live.Tuning, arena: live.Arena, playerCount: live.PlayerCount);
        view.Load(frames[slot]);
        return view;
    }
}
