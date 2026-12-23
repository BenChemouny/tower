using System;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    // Local editor fixture. Invoked after frame one in the isolated preview
    // and on the same frame when seeking. Never scheduled by Step or a match.
    internal void FixtureRehearse(int id, BossMoment moment)
    {
        ref var b = ref bosses[id - PlayerCapacity];
        if (b.Stage != EncounterStage.Active) return;
        ref var a = ref actors[id];
        int part = -1;
        for (int i = 0; i < partCount; i++)
            if (parts[i].Owner == id && (parts[i].IsHand || parts[i].Role is PartRole.Rack or PartRole.Container)) { part = i; break; }
        switch (moment)
        {
            case BossMoment.Phase:
                a.Health = Math.Max(1, b.Mode == BossMode.Bell ? BellGate(b, b.Phase + 1) :
                    b.MaxHealth * (b.Phase == 1 ? Tuning.Boss.PhaseTwoPercent :
                        b.Mode == BossMode.Collector ? Tuning.Boss.Collector.LastPhasePercent : 33) / 100);
                ResolveEncounters();
                break;
            case BossMoment.Defeat:
                Kill(id, source: 0);
                break;
            case BossMoment.Shatter or BossMoment.Plate when b.Mode == BossMode.Colossus:
                ref var head = ref parts[HeadIndex(id)];
                head.Armor = moment == BossMoment.Shatter ? 254 : 0;
                HitHead(id, a.X + 18 * Scale, a.Y - HeadRadius * Scale, -Scale, 0, 0);
                break;
            case BossMoment.Windup when b.Mode == BossMode.Colossus && part >= 0:
                parts[part].Attack = HandAttack.Hammer;
                BeginStroke(part, PartStep.Warning, Tuning.Boss.Hand.Warning);
                break;
            case BossMoment.Lock or BossMoment.Release when b.Mode == BossMode.Collector:
                FixtureCollectorPreview(id, StoragePreview.Spear);
                for (int i = 0; i < sockets.Length; i++)
                {
                    ref var socket = ref sockets[i];
                    if (!socket.Occupied || socket.Owner != id) continue;
                    socket.Release = ActionTick;
                    if (moment == BossMoment.Release)
                    {
                        socket.Target = 1;
                        TrackTarget(1, ref socket.LockX, ref socket.LockY);
                        if (SnapshotVersion >= 74)
                            SetLanternAim(ref b, WeaponPosition(socket.Weapon - 1), socket.LockX, socket.LockY,
                                CollectorShot.Direct, Weapon(socket.Weapon - 1).Kind);
                    }
                    if (SnapshotVersion >= 74)
                    {
                        b.Emitter.Begin(BossStep.Warning, ActionTick, 1);
                        StepExchange(ref b);
                    }
                    else StepReleases(ref b);
                    break;
                }
                break;
            case BossMoment.Expose when b.Mode == BossMode.Collector:
                b.Counter = CollectorThreshold(id);
                if (SnapshotVersion >= 74) OpenLantern(ref b);
                else ResolveCollector(ref b);
                break;
            case BossMoment.Break when b.Mode == BossMode.Collector && part >= 0:
                parts[part].Health = 0;
                parts[part].Start = ActionTick;
                EjectRack(id, part);
                Cue(id, moment, part: part);
                break;
            case BossMoment.Capture when b.Mode == BossMode.Collector:
                FixtureCollectorPreview(id, StoragePreview.Spear);
                Cue(id, moment, part: part, detail: b.Counter);
                break;
            case BossMoment.Impact when b.Mode == BossMode.Bell:
                BellImpact(id);
                break;
            case BossMoment.Lock or BossMoment.Fire when b.Mode == BossMode.Bell:
                b.Attack = BossSequence.Select(b, BossAttack.Auto, Tuning.Boss);
                b.Target = 1;
                TrackTarget(1, ref b.LockX, ref b.LockY);
                b.Emitter.Begin(moment == BossMoment.Lock ? BossStep.Track : BossStep.Warning, ActionTick - 1, 1);
                StepVolley(id, ref b);
                break;
            case BossMoment.Hit:
                if (b.Mode == BossMode.Bell) SurviveBossHit(id, 0);
                else
                {
                    b.Emitter.Begin(BossStep.Recover, ActionTick, Tuning.Boss.Party(PlayerCount).Recovery);
                    a.Health = Math.Max(1, a.Health - 1);
                    Cue(id, BossMoment.Hit, source: 0);
                }
                break;
            default:
                Cue(id, moment, part: moment is BossMoment.Hit or BossMoment.Ready ? -1 : part);
                break;
        }
    }
}
