using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    // Both hands share one attack selection. Their channels advance after the physical
    // stroke so a blocked landing and its recovery always start at the actual impact.
    private void StepColossus(int id)
    {
        ActivateBoss(id);
        ref var boss = ref bosses[id - PlayerCapacity];
        if (boss.Stage != EncounterStage.Active) return;
        ref var head = ref parts[HeadIndex(id)];
        if (SnapshotVersion >= 65 && head.Armor == 255 && head.Age(ActionTick) == head.Duration)
            head.Armor = 0;
        if (ActionTick < boss.RecoveryStart) return;
        int first = HeadIndex(id) + 1;
        if (parts[first].Step != PartStep.Idle || parts[first + 1].Step != PartStep.Idle) return;
        var c = Tuning.Boss.Colossus;
        int beat = boss.AttackNumber % 5;
        var score = c.Sequence(SnapshotVersion >= 68 ? boss.Phase : 1);
        var attack = score.Attack(beat);
        if (SnapshotVersion >= 68 && attack == HandAttack.Offering) attack = HandAttack.Hammer;
        bool right = score.Lead(beat) switch
        {
            LeadHand.Left => false, LeadHand.Right => true, _ => (boss.AttackNumber & 1) != 0
        };
        int lead = first + (right ? 1 : 0), other = first + (right ? 0 : 1);
        boss.AttackNumber++;
        boss.Motion.Begin(BossStep.Track, ActionTick, Tuning.Boss.Hand.Track);
        StartStroke(lead, attack);
        if (attack == HandAttack.Clap) StartStroke(other, attack);
        if (attack == HandAttack.Alternating)
        {
            parts[other].Attack = attack;
            BeginStroke(other, PartStep.Delay, c.OffsetTicks);
        }
    }

    private static readonly StrokeSettings DefaultStroke = new();

    public ArenaRect SweepLane(int slot)
    {
        var p = parts[slot];
        var c = Tuning.Boss.Colossus;
        int index = DynamicTileCount + slot;
        var tile = tiles[index];
        bool left = p.Role == PartRole.LeftHand;
        int center = (c.LeftX + c.RightX + c.Width) * Scale / 2;
        int stop = p.Attack == HandAttack.Clap ? center : left ? Width * Scale : 0;
        int edge = tile.X + (left ? p.Width * Scale : 0);
        int dx = HorizontalTravel(index, stop - edge);
        return new ArenaRect(Math.Min(edge, edge + dx) / Scale, tile.Y / Scale, Math.Abs(dx) / Scale, p.Height);
    }

    private void BeginStroke(int slot, PartStep step, int ticks, int? x = null, int? y = null)
    {
        ref var p = ref parts[slot];
        var tile = tiles[DynamicTileCount + slot];
        p.Start = ActionTick;
        p.Step = step;
        p.Duration = ticks;
        p.FromX = tile.X;
        p.FromY = tile.Y;
        p.ToX = x ?? tile.X;
        p.ToY = y ?? tile.Y;
        if (step == PartStep.Warning)
        {
            Cue(p.Owner, BossMoment.Windup, part: slot, detail: (int)p.Attack);
            Sounds |= WorldSound.CrusherWarning;
        }
    }

    private void StartStroke(int slot, HandAttack attack)
    {
        ref var p = ref parts[slot];
        p.Attack = attack;
        var timing = Tuning.Boss.Hand;
        if (attack is HandAttack.Hammer or HandAttack.Alternating or HandAttack.Crossing or HandAttack.Ascension)
        {
            BeginStroke(slot, PartStep.Track, timing.Track);
            p.Target = ChooseBossTarget(p.Owner, p.Target, hand: true, handSurface: DynamicTileCount + slot);
            TrackStroke(slot);
        }
        else
            BeginStroke(slot, PartStep.Warning, timing.Warning);
    }

    private void TrackStroke(int slot)
    {
        ref var p = ref parts[slot];
        if (p.Target == 0 || !IsTangible(p.Target - 1)) return;
        var c = Tuning.Boss.Colossus;
        var player = actors[p.Target - 1];
        int x = player.X + player.Vx * Tuning.Boss.Targeting.LeadTicks;
        if (Tuning.Boss.Targeting.Policy is TargetPolicy.Group or TargetPolicy.Region or TargetPolicy.Predicted)
        {
            int y = 0;
            TrackTarget(p.Target, ref x, ref y);
        }
        x -= p.Width * Scale / 2;
        p.ToX = Math.Clamp(x, c.LeftX * Scale, c.RightX * Scale);
    }

    private void FinishStroke(int slot, HandPlan plan)
    {
        ref var p = ref parts[slot];
        if (p.Step == PartStep.Track) TrackStroke(slot);
        if (p.Age(ActionTick) < p.Duration && !plan.Blocked) return;
        var c = Tuning.Boss.Colossus;
        var timing = Tuning.Boss.Hand;
        var tile = tiles[DynamicTileCount + slot];
        bool left = p.Role == PartRole.LeftHand;
        int home = (left ? c.LeftX : c.RightX) * Scale;
        int low = (c.FloorY - p.Height) * Scale;
        int center = (c.LeftX + c.RightX + c.Width) * Scale / 2;
        bool horizontal = p.Attack is HandAttack.Sweep or HandAttack.Clap;
        var stroke = c.Stroke ?? DefaultStroke;
        switch (p.Step)
        {
            case PartStep.Delay:
                StartStroke(slot, p.Attack);
                break;
            case PartStep.Track:
                BeginStroke(slot, PartStep.Warning, timing.Warning);
                break;
            case PartStep.Warning when SnapshotVersion >= 65 && p.Attack != HandAttack.Offering:
                int pull = stroke.PullPixels * Scale;
                if (horizontal && tile.Y > c.HomeY * Scale)
                    BeginStroke(slot, PartStep.Pull, stroke.PullTicks, x: tile.X + (left ? -pull : pull));
                else
                    BeginStroke(slot, PartStep.Pull, stroke.PullTicks, y: Math.Max(0, tile.Y - pull));
                break;
            case PartStep.Pull:
                BeginStroke(slot, PartStep.Hold, stroke.HoldTicks);
                break;
            case PartStep.Hold:
            case PartStep.Warning:
                if (horizontal && tile.Y > c.HomeY * Scale)
                {
                    if (p.Attack == HandAttack.Clap)
                        BeginStroke(slot, PartStep.Clap, c.ClapTicks, x: center - (left ? p.Width * Scale : 0));
                    else
                        BeginStroke(slot, PartStep.Sweep, c.SweepTicks, x: (left ? Width - p.Width : 0) * Scale);
                }
                else
                    BeginStroke(slot, p.Attack == HandAttack.Offering ? PartStep.Position : PartStep.Slam,
                        p.Attack == HandAttack.Offering ? timing.Raise : timing.Slam, y: low);
                break;
            case PartStep.Slam:
            case PartStep.Clap:
            case PartStep.Sweep:
                Cue(p.Owner, BossMoment.Impact, tile.X + p.Width * Scale / 2,
                    tile.Y + p.Height * Scale, part: slot, detail: (int)p.Step);
                Sounds |= WorldSound.CrusherImpact;
                impacts.Add(new WorldImpact(ImpactKind.CrusherImpact, tile.X + p.Width * Scale / 2,
                    tile.Y + p.Height * Scale, plan.Dx, plan.Dy, widthPixels: p.Width));
                if (p.Step == PartStep.Slam && horizontal && tile.Y > c.HomeY * Scale)
                    BeginStroke(slot, PartStep.Warning, timing.Warning);
                else if (SnapshotVersion >= 65)
                    BeginStroke(slot, PartStep.Impact, stroke.ImpactTicks);
                else
                    BeginStroke(slot, PartStep.Rest, timing.Rest);
                break;
            case PartStep.Impact:
                if (horizontal)
                    BeginStroke(slot, PartStep.Recoil, stroke.RecoilTicks, x: tile.X + (left ? -4 : 4) * Scale);
                else
                    BeginStroke(slot, PartStep.Recoil, stroke.RecoilTicks, y: tile.Y - 4 * Scale);
                break;
            case PartStep.Recoil:
                BeginStroke(slot, PartStep.Settle, stroke.ImpactTicks, p.FromX, p.FromY);
                break;
            case PartStep.Settle:
            case PartStep.Position:
                BeginStroke(slot, PartStep.Rest, timing.Rest);
                // Schedule from the actual landing, including an early stop against terrain.
                // Crossing clears the first hand before the sweep. Ascension locks onto
                // a target as the first hand starts carrying anyone who boarded it.
                if (p.Attack is HandAttack.Crossing or HandAttack.Ascension)
                {
                    int other = slot + (left ? 1 : -1);
                    parts[other].Attack = p.Attack == HandAttack.Crossing ? HandAttack.Sweep : HandAttack.Hammer;
                    BeginStroke(other, PartStep.Delay, p.Attack == HandAttack.Crossing
                        ? timing.Rest : Math.Max(1, timing.Rest - timing.Track));
                }
                break;
            case PartStep.Rest:
                if (horizontal) BeginStroke(slot, PartStep.Return, timing.Return, x: home);
                else BeginStroke(slot, PartStep.Lift, timing.Raise, y: c.HomeY * Scale);
                break;
            case PartStep.Lift when !horizontal:
                BeginStroke(slot, PartStep.Return, timing.Return, x: home);
                break;
            case PartStep.Return when horizontal:
                BeginStroke(slot, PartStep.Lift, timing.Raise, y: c.HomeY * Scale);
                break;
            default:
                BeginStroke(slot, PartStep.Idle, 0);
                ref var boss = ref bosses[p.Owner - PlayerCapacity];
                boss.RecoveryStart = ActionTick + Math.Max(1, Tuning.Boss.Party(PlayerCount).Recovery / boss.Phase);
                break;
        }
    }

    private void UpdateColossusPhase(ref BossState state)
    {
        int health = actors[state.ActorSlot].Health;
        int phase = health * 3 <= state.MaxHealth ? 3 : health * 100 <= state.MaxHealth * Tuning.Boss.PhaseTwoPercent ? 2 : 1;
        if (state.Phase >= phase) return;
        if (state.Phase == 1) ReleasePlatform(state.DropSlot);
        if (SnapshotVersion >= 68) state.AttackNumber = 0;
        state.Phase = phase;
        state.PhaseStart = ActionTick;
        Cue(state.ActorSlot, BossMoment.Phase, detail: phase);
        Sounds |= WorldSound.BossPhase;
    }
}
