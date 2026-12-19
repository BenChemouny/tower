using System;
using System.Runtime.InteropServices;

namespace Tower.Simulation;

public enum BossStep { Idle, Outbound, Inbound, Track, Warning, Fire, Recover, Raise, Slam, Rest, Return, Swing, Crash }

[StructLayout(LayoutKind.Sequential)]
public struct BossChannel
{
    public BossStep Step;
    public int Start, Duration;
    public readonly int Age(int tick) => Math.Clamp(tick - Start, 0, Duration);
    public readonly bool Finished(int tick) => tick - Start >= Duration;
    public readonly int Frame(int tick, int count) =>
        Duration <= 1 ? count - 1 : Math.Min(count - 1, Age(tick) * count / Duration);
    public void Begin(BossStep step, int tick, int duration) => (Step, Start, Duration) = (step, tick, duration);
}

internal static class BossSequence
{
    // Explicit stage entries are rollback-safe. An execution lasting N ticks
    // owns ages [0,N), including the first pulse on entry.
    internal static void AdvanceVolley(ref BossChannel channel, int now, VolleySettings tuning, int recovery)
    {
        if (!channel.Finished(now)) return;
        switch (channel.Step)
        {
            case BossStep.Track:
                channel.Begin(BossStep.Warning, now, tuning.WarningTicks);
                break;
            case BossStep.Warning:
                channel.Begin(BossStep.Fire, now, 1 + (tuning.Pulses - 1) * tuning.IntervalTicks);
                break;
            case BossStep.Fire:
                channel.Begin(BossStep.Recover, now, recovery);
                break;
            case BossStep.Recover:
                channel = default;
                break;
        }
    }

    internal static BossAttack Select(in BossState state, BossAttack forced, BossTuning tuning)
    {
        if (forced != BossAttack.Auto) return forced;
        if (state.Counter != 0) return BossAttack.Split;
        if (state.Phase == 1 || state.Mode == BossMode.Bell && state.Phase == 2) return BossAttack.Volley;
        if (tuning.Order == BossOrder.Alternate)
            return state.PreviousAttack == BossAttack.Split ? BossAttack.Volley : BossAttack.Split;

        // Shuffle draws one ordering per pair. Sampling by phase and attack
        // number keeps selection independent of failed target searches or seeks.
        bool shuffle = tuning.Order == BossOrder.Shuffle;
        int draw = shuffle ? state.AttackNumber / 2 : state.AttackNumber;
        int value = IntegerValueNoise.Sample((ulong)draw, 1, (uint)state.ActorSlot,
            unchecked((uint)(state.Generation * 31 + state.Phase)));
        int weight = shuffle ? 50 : tuning.SplitPercent;
        bool split = value * 100 < weight * (IntegerValueNoise.Scale + 1);
        if (shuffle && (state.AttackNumber & 1) != 0) split = !split;
        return split ? BossAttack.Split : BossAttack.Volley;
    }
}
