using System;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private int Threshold(in BossState state) => state.Mode == BossMode.Bell
        ? BellGate(state, state.Phase + 1) : Math.Max(1, state.MaxHealth * Tuning.Boss.PhaseTwoPercent / 100);

    // Reserve at least one hit for each phase, even at very low custom HP.
    public int BellGate(in BossState state, int phase)
    {
        int swing = Math.Max(2, state.MaxHealth * Tuning.Boss.PhaseTwoPercent / 100);
        return phase == 2 ? swing : Math.Clamp(state.MaxHealth * Tuning.Boss.Toll.LastTollPercent / 100, 1, swing - 1);
    }

    public int WeakWidth(int id) => Boss(id).Mode == BossMode.Classic ? BellEyeWeakWidth : Tuning.Boss.Defense.Width;

    public (BellEyeRecoveryPhase Phase, int Age) BossRecovery(int id)
    {
        ref var state = ref bosses[id - PlayerCapacity];
        if (state.Stage == EncounterStage.Inactive) return LegacyBellEyeRecovery(actors[id]);
        if (state.Mode == BossMode.Collector)
            return state.Emitter.Step == BossStep.Recover && state.OpeningHits < Tuning.Boss.Collector.HitLimit
                ? (BellEyeRecoveryPhase.Exposed, state.Emitter.Age(ActionTick))
                : (BellEyeRecoveryPhase.Armored, 0);
        if (state.Mode == BossMode.Classic)
        {
            if (state.RecoveryStart == 0 || actors[id].Respawn != 0) return (BellEyeRecoveryPhase.Exposed, 0);
            var settings = Tuning.Enemies.BellEye;
            return ShellPhase(ActionTick - state.RecoveryStart + 1, settings.EyeClosingTicks,
                settings.EyeClosedTicks, settings.EyeOpeningTicks);
        }
        if (state.Stage == EncounterStage.Transition)
            return (BellEyeRecoveryPhase.Armored, ActionTick - state.PhaseStart);
        if (state.OpenCore) return (BellEyeRecoveryPhase.Exposed, 0);
        if (state.RecoveryStart == 0) return (BellEyeRecoveryPhase.Exposed, 0);
        var defense = Tuning.Boss.Defense;
        return ShellPhase(ActionTick - state.RecoveryStart + 1, defense.Closing, defense.Armored, defense.Opening);
    }

    public bool BossVulnerable(int id)
    {
        ref var state = ref bosses[id - PlayerCapacity];
        if (Tuning.BossInvincible) return false;
        if (state.Mode == BossMode.Collector)
            return state.Stage == EncounterStage.Active && state.Emitter.Step == BossStep.Recover &&
                state.OpeningHits < Tuning.Boss.Collector.HitLimit;
        if (state.Mode == BossMode.Colossus) return state.Stage == EncounterStage.Active;
        if (state.Mode == BossMode.Classic)
            return BossRecovery(id).Phase is BellEyeRecoveryPhase.Exposed or BellEyeRecoveryPhase.Closing;
        if (state.Stage != EncounterStage.Active) return false;
        if (state.OpenCore) return true;
        var defense = Tuning.Boss.Defense;
        if ((state.Mode == BossMode.Bell || state.Phase == 1 && defense.Threshold == ThresholdRule.Stop) &&
            actors[id].Health <= Threshold(state))
            return false;
        var phase = BossRecovery(id).Phase;
        return phase == BellEyeRecoveryPhase.Exposed ||
            phase == BellEyeRecoveryPhase.Closing && state.OpeningHits < defense.HitLimit;
    }

    // The contact shape and policy are shared. Each weapon keeps its own bounce,
    // piercing, ownership and hit suppression rules.
    private bool SurviveBossHit(int id, int source)
    {
        ref var state = ref bosses[id - PlayerCapacity];
        ref var actor = ref actors[id];
        if (state.Mode == BossMode.Classic)
        {
            if (--actor.Health <= 0) return false;
            RecoverBellEye(id, ref actor, ref state);
            return true;
        }

        Cue(id, BossMoment.Hit, source: source);
        if (state.OpenCore)
        {
            state.RecoveryStart = ActionTick + 1;
            return --actor.Health > 0;
        }

        var defense = Tuning.Boss.Defense;
        int floor = defense.Threshold == ThresholdRule.Bank ? Threshold(state) : 1;
        if (state.Phase == 1 && actor.Health <= floor)
        {
            // Preserve the transition even when the last hit would kill.
            state.BankedHits++;
            state.LastSource = source;
        }
        else if (--actor.Health <= 0)
            return false;

        if (BossRecovery(id).Phase == BellEyeRecoveryPhase.Exposed)
        {
            state.RecoveryStart = ActionTick + 1;
            state.OpeningHits = 0;
        }
        state.OpeningHits++;
        state.Stagger++;
        bool cancel = defense.Interrupt switch
        {
            InterruptRule.Committed => false,
            InterruptRule.Stagger => state.Stagger >= defense.StaggerHits,
            _ => true
        };
        if (cancel)
        {
            state.Stagger = 0;
            state.Emitter.Begin(BossStep.Recover, ActionTick, defense.StaggerTicks);
            actor.StaggerUntil = ActionTick + defense.StaggerTicks;
            if (defense.Interrupt == InterruptRule.Counter) state.Counter = 1;
        }
        return true;
    }
}
