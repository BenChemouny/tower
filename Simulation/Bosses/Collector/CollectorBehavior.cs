using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    // Phase changes follow projectile contacts. Through v73 a charge threshold
    // opened the glass here. New encounters wait for the final launch.
    private void ResolveCollector(ref BossState boss)
    {
        int id = boss.ActorSlot;
        var c = Tuning.Boss.Collector;
        int percent = actors[id].Health * 100;
        int phase = percent <= boss.MaxHealth * c.LastPhasePercent ? 3 :
            percent <= boss.MaxHealth * Tuning.Boss.PhaseTwoPercent ? 2 : 1;
        if (phase > boss.Phase)
        {
            boss.Phase = phase;
            if (SnapshotVersion >= 74) boss.AttackNumber = 0;
            Cue(id, BossMoment.Phase, detail: phase);
            boss.PhaseStart = ActionTick;
            Sounds |= WorldSound.BossPhase;
        }
        if (SnapshotVersion >= 74) return;
        if (boss.Emitter.Step == BossStep.Recover || boss.Counter < c.Threshold(PlayerCount)) return;
        Cue(id, BossMoment.Expose);
        EjectRack(id);
        boss.Counter = boss.OpeningHits = 0;
        boss.Emitter.Begin(BossStep.Recover, ActionTick, Tuning.Boss.Party(PlayerCount).Recovery);
        Sounds |= WorldSound.BossPhase;
        ReportImpact(ImpactKind.EnemyHurt, id, actors[id].X, actors[id].Y - 18 * Scale, 0, -Scale);
    }

    private void MoveCollector(ref BossState boss)
    {
        if (SnapshotVersion >= 74)
        {
            MoveLantern(ref boss);
            return;
        }
        ref var actor = ref actors[boss.ActorSlot];
        if (boss.Emitter.Step == BossStep.Recover)
        {
            if (!boss.Emitter.Finished(ActionTick) && boss.OpeningHits < Tuning.Boss.Collector.HitLimit) return;
            boss.Emitter = default;
            boss.OpeningHits = 0;
        }
        // Pause on commitment. Do not silently slide a locked shot across the player.
        foreach (ref readonly var s in sockets.AsSpan())
            if (s.Occupied && s.Target != 0) return;
        int duration = Tuning.Boss.Hover.Duration;
        int age = (boss.Motion.Start + duration / 2) % (2 * duration);
        var pos = HoverPoint(boss.ActorSlot, age % duration, age >= duration);
        actor.X = Wrap(actor.X + Math.Clamp(Difference(actor.X, pos.X, Width), -3 * Scale, 3 * Scale), Width * Scale);
        actor.Y = Wrap(actor.Y + Math.Clamp(Difference(actor.Y, pos.Y, Height), -Scale, Scale), Height * Scale);
        boss.Motion.Start = (boss.Motion.Start + 1) % (2 * duration);
    }

    private ComponentResponse HitCollectorCore(ref BossState boss, int part, in Strike hit)
    {
        int id = boss.ActorSlot;
        bool outer = parts[part].Role == PartRole.Rack;
        if (Tuning.BossInvincible || boss.OpeningHits >= CollectorHitLimit(boss) || outer && boss.Phase < 3)
            return ComponentResponse.Deflect;
        Cue(id, BossMoment.Hit, hit.X, hit.Y, hit.Source, part, hit.Kind);
        boss.OpeningHits++;
        counters.Hits++;
        Sounds |= WorldSound.Hit;
        if (--actors[id].Health == 0)
            Kill(id, hit.Vx, hit.Vy, hit.Source);
        else
            ReportImpact(ImpactKind.EnemyHurt, id, hit.X, hit.Y, hit.Vx, hit.Vy, hit.Source);
        return ComponentResponse.Damage;
    }
}
