using System;
using System.Runtime.InteropServices;

namespace Tower.Simulation;

public enum EncounterStage { Inactive, Introduction, Active, Transition, Finishing, Completed, Failed }

[StructLayout(LayoutKind.Sequential)]
public struct BossState
{
    public int ActorSlot, Generation, MaxHealth, PartySize;
    public EncounterStage Stage;
    public int Phase, PhaseStart, FinishUntil;

    public BellEyeLock Classic;
    public BossMode Mode;
    public BossChannel Motion, Emitter, Hand;
    public BossAttack Attack, PreviousAttack;
    public int RecoveryStart, OpeningHits, Stagger, BankedHits, LastSource, Counter;
    public int HandSlot, DropSlot, HandTarget, HandX, OriginX, OriginY;
    public int SecondTarget, SecondX, SecondY;
    public int AttackNumber, Target, LockX, LockY;

    // Modes share the existing serialized words. No additional snapshot fields.
    public CollectorShot ReturnStyle { readonly get => (CollectorShot)SecondTarget; internal set => SecondTarget = (int)value; }
    public int VolleySize { readonly get => Stagger; internal set => Stagger = value; }
    public int CoreHitLimit { readonly get => BankedHits; internal set => BankedHits = value; }
    public readonly bool Overloaded => Mode == BossMode.Collector && Emitter.Step == BossStep.Recover && RecoveryStart != 0;

    public readonly bool Pending => Stage is EncounterStage.Introduction or EncounterStage.Active
        or EncounterStage.Transition or EncounterStage.Finishing;
    public readonly bool BackgroundBody => Mode is BossMode.Colossus or BossMode.Collector || FreeSwing;
    public readonly bool OpenCore => Mode == BossMode.Bell && Phase == 3;
    public readonly bool FreeSwing => Mode == BossMode.Bell && (Phase >= 2 || Stage == EncounterStage.Transition);
}

public sealed partial class CoopWorld
{
    // An encounter reserves its slot even when its body is absent. Never bind a
    // stale owner to a later spawn in the same slot.
    public BossState Boss(int id) => id >= PlayerCapacity && id < ActorCount &&
        bosses[id - PlayerCapacity].Generation == actors[id].Generation ? bosses[id - PlayerCapacity] : default;

    private bool EncounterPending(int id) => bosses[id - PlayerCapacity].Pending &&
        bosses[id - PlayerCapacity].Generation == actors[id].Generation;

    private void InitializeBoss(int id, BossMode mode, int link)
    {
        ref var state = ref bosses[id - PlayerCapacity];
        state = default;
        if (Tuning.LegacyBossActors || actors[id].Kind is not (ArenaPieceKind.BellEye or ArenaPieceKind.Colossus or ArenaPieceKind.Collector))
            return;
        // Preview filters leave the authored level and its terrain slots untouched.
        if (mode is not (BossMode.Classic or BossMode.Colossus or BossMode.Collector))
        {
            if (Tuning.BossPreview == BossPreviewMode.Classic) mode = BossMode.Classic;
            else if (Tuning.BossPreview == BossPreviewMode.Bell && mode != BossMode.Bell) mode = BossMode.Trial;
            else if (Tuning.BossPreview == BossPreviewMode.Hand && Arena.HandSlot(link) != 0) mode = BossMode.Hand;
        }
        state.Mode = mode;
        state.HandSlot = Tuning.BossPreview is BossPreviewMode.Bell or BossPreviewMode.Classic ? 0 : Arena.HandSlot(link);
        state.DropSlot = mode == BossMode.Classic ? 0 : Arena.DropSlot(link);
        state.ActorSlot = id;
        state.Generation = actors[id].Generation;
        if (mode != BossMode.Classic)
            actors[id].Health = Tuning.Boss.Party(PlayerCount).Health;
        // Imported v64 levels can contain arbitrary HP. Keep their old values only on playback.
        if (mode == BossMode.Colossus && SnapshotVersion >= 65)
            actors[id].Health = Math.Max(8, (actors[id].Health + 4) / 8 * 8);
        state.MaxHealth = actors[id].Health;
        state.PartySize = PlayerCount;
        state.Stage = EncounterStage.Introduction;
        Cue(id, BossMoment.Entrance);
    }

    private void ActivateBoss(int id)
    {
        ref var state = ref bosses[id - PlayerCapacity];
        if (state.Stage != EncounterStage.Introduction) return;
        // Players can jump into a hand's home during the wave intro. Wait for
        // clear space before making either hand solid or accepting attacks.
        if (state.Mode == BossMode.Colossus && !HandsCanEnter())
        {
            actors[id].SpawnUntil = Tick + 1;
            return;
        }
        state.Phase = state.Mode == BossMode.Classic ? 1 :
            Math.Clamp(Tuning.StartBossPhase, 1, state.Mode is BossMode.Bell or BossMode.Colossus or BossMode.Collector ? 3 : 2);
        if (state.HandSlot != 0) BeginHand(ref state, BossStep.Raise, Tuning.Boss.Hand.Raise);
        state.PhaseStart = ActionTick;
        state.Stage = EncounterStage.Active;
        Cue(id, BossMoment.Ready);
        if (state.Mode == BossMode.Collector) SpawnCollector(id);
        if (state.Mode == BossMode.Colossus)
        {
            SpawnColossus(id);
            state.AttackNumber = Tuning.PreviewBeat;
            if (state.Phase > 1)
            {
                actors[id].Health = Math.Max(1, state.Phase == 3 ? state.MaxHealth / 3 :
                    state.MaxHealth * Tuning.Boss.PhaseTwoPercent / 100);
                if (SnapshotVersion >= 65)
                    parts[HeadIndex(id)].Armor = (1 << ((state.MaxHealth - actors[id].Health) % 8)) - 1;
            }
        }
        if (state.Mode == BossMode.Bell && state.Phase > 1)
        {
            // Direct phase previews start with the same HP and pose as real play.
            actors[id].Health = BellGate(state, state.Phase);
            PlaceBellAtPhaseStart(id, state.Phase);
            if (state.Phase == 2 && Tuning.PreviewSwing != 0)
            {
                int swing = Tuning.Boss.Toll.SwingTicks;
                int progress = Tuning.PreviewSwing == 2 ? FixedEasing.One : FixedEasing.One / 2;
                var at = BellSwingPoint(id, progress);
                actors[id].X = at.X;
                actors[id].Y = at.Y;
                state.PhaseStart -= Tuning.PreviewSwing switch { 1 => swing / 2, 2 => swing, _ => swing + swing / 2 };
            }
        }
        if (Tuning.PreviewHP > 0 && state.Mode is BossMode.Bell or BossMode.Colossus or BossMode.Collector)
            actors[id].Health = Math.Clamp(Tuning.PreviewHP, 1, state.MaxHealth);
        if (state.Mode == BossMode.Colossus && Tuning.PreviewArmor >= 0)
            parts[HeadIndex(id)].Armor = Tuning.PreviewArmor;
    }

    private void EndBoss(int id)
    {
        ref var state = ref bosses[id - PlayerCapacity];
        if (!state.Pending) return;
        if (state.Mode == BossMode.Collector) RetireCollector(id);
        if (state.Mode == BossMode.Colossus) RetireParts(id);
        state.Emitter = state.Motion = default;
        state.FinishUntil = ActionTick + (state.Mode == BossMode.Classic ? 0 : Tuning.Boss.FinaleTicks);
        // Revivals inspect wave completion later in this same tick. A visual
        // death animation must never let a donor spend an unnecessary reserve.
        state.Stage = state.FinishUntil == ActionTick ? EncounterStage.Completed : EncounterStage.Finishing;
    }

    private void ResolveEncounters()
    {
        foreach (ref var state in bosses.AsSpan())
        {
            if (state.Stage == EncounterStage.Finishing && ActionTick >= state.FinishUntil)
                state.Stage = EncounterStage.Completed;
            if (state.Stage == EncounterStage.Active && state.Mode == BossMode.Collector)
                ResolveCollector(ref state);
            if (state.Stage == EncounterStage.Active && state.Mode == BossMode.Colossus)
                UpdateColossusPhase(ref state);
            if (state.Stage == EncounterStage.Active && state.Mode is not (BossMode.Classic or BossMode.Colossus or BossMode.Collector) &&
                (state.Phase == 1 || state.Mode == BossMode.Bell && state.Phase == 2) &&
                actors[state.ActorSlot].Health <= Threshold(state))
            {
                Sounds |= WorldSound.BossPhase;
                ReleasePlatform(state.DropSlot);
                Cue(state.ActorSlot, BossMoment.Phase, detail: state.Phase + 1);
                state.Stage = EncounterStage.Transition;
                state.PhaseStart = ActionTick;
                state.Motion = state.Emitter = default;
                if (state.Mode == BossMode.Bell)
                {
                    ref var actor = ref actors[state.ActorSlot];
                    state.OriginX = actor.X;
                    state.OriginY = actor.Y;
                    state.Motion.Begin(state.Phase == 1 ? BossStep.Swing : BossStep.Crash, ActionTick,
                        state.Phase == 1 ? Tuning.Boss.TransitionTicks : Tuning.Boss.Toll.CrashTicks);
                    state.RecoveryStart = state.OpeningHits = state.Stagger = state.Counter = 0;
                    state.Target = state.SecondTarget = 0;
                    state.Attack = state.PreviousAttack = BossAttack.Auto;
                    actor.Vx = actor.Vy = actor.StaggerUntil = 0;
                }
            }
        }
    }

    private void FailEncounters()
    {
        foreach (ref var state in bosses.AsSpan())
        {
            if (!state.Pending) continue;
            if (state.Mode == BossMode.Collector) RetireCollector(state.ActorSlot);
            if (state.Mode == BossMode.Colossus) RetireParts(state.ActorSlot);
            state.Stage = EncounterStage.Failed;
        }
    }
}
