using System;
using Tower.Simulation;

namespace Tower.Session.Playback;

// Absolute samples. All channels can be drawn immediately after restoring a checkpoint.
internal static class EncounterAnimation
{
    public static int Swing(in BossState b, int tick, int offset, bool still)
    {
        if (b.Motion.Step == BossStep.Crash) return 13 + b.Motion.Frame(tick, 4);
        if (b.Phase != 2) return -1;
        if (still) return 2;
        return b.Motion.Step switch
        {
            BossStep.Warning => 5 + b.Motion.Frame(tick, 4),
            BossStep.Rest => 9 + Math.Min(3, b.Motion.Age(tick) / 3),
            _ => Math.Clamp(2 + (int)MathF.Round(offset / 4f), 0, 4)
        };
    }

    public static int Core(in BossState b, int tick, VolleySettings volley, int finale)
    {
        if (b.Stage == EncounterStage.Finishing)
            return 36 + Math.Clamp(14 * (tick + finale - b.FinishUntil) / Math.Max(1, finale), 0, 13);
        int age = tick - b.PhaseStart;
        if (age is >= 0 and < 20) return age / 2;
        int hurt = tick - b.RecoveryStart + 1;
        if (b.RecoveryStart > 0 && hurt is >= 0 and < 8) return 32 + hurt / 2;
        int pulse = b.Emitter.Age(tick) % volley.IntervalTicks;
        return b.Emitter.Step switch
        {
            BossStep.Warning => 20 + b.Emitter.Frame(tick, 6),
            BossStep.Fire when pulse < 9 => 26 + pulse * 6 / 9,
            _ => 10 + tick / 5 % 10
        };
    }

    // During fire show only the NEXT fan. Its gaps alternate at each release.
    public static int NextFan(in BossChannel channel, VolleySettings volley, int tick)
    {
        if (channel.Step == BossStep.Warning) return 0;
        if (channel.Step != BossStep.Fire) return -1;
        int age = channel.Age(tick);
        int next = age / volley.IntervalTicks + 1;
        return next < volley.Pulses && next * volley.IntervalTicks - age <= volley.WarningTicks ? next : -1;
    }

    public static int Recovery(in BossPart hand, int tick)
    {
        if (hand.Attack == HandAttack.Offering) return -1;
        if (hand.Attack is HandAttack.Sweep or HandAttack.Clap && hand.Step == PartStep.Rest && hand.Age(tick) < 13)
            return -1;
        return hand.Step switch
        {
            PartStep.Impact when hand.Attack is not (HandAttack.Sweep or HandAttack.Clap) =>
                Math.Min(3, 4 * hand.Age(tick) / Math.Max(1, hand.Duration)),
            PartStep.Rest => 4 + hand.Age(tick) / 6 % 4,
            PartStep.Lift => 8 + Math.Min(3, 4 * hand.Age(tick) / Math.Max(1, hand.Duration)),
            _ => -1
        };
    }
}
