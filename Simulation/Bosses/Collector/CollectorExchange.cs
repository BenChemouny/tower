using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    public int CollectorThreshold(int id)
    {
        var c = Tuning.Boss.Collector;
        if (SnapshotVersion < 74) return c.Threshold(PlayerCount);
        var boss = Boss(id);
        int players = boss.PartySize;
        if (c.Duel().AssistSurvivors && boss.Emitter.Step == BossStep.Idle)
            players = ExchangePlayers();
        return c.Overload + players / 2;
    }

    // Only a fully downed player leaves the count. Freeze the requirement at
    // first capture so deaths and revivals cannot change an incoming barrage.
    private int ExchangePlayers()
    {
        int players = PlayerCount;
        for (int slot = 0; slot < PlayerCount; slot++)
            if (actors[slot].Respawn == int.MaxValue) players--;
        return Math.Max(1, players);
    }

    public int CollectorHitLimit(in BossState boss) => SnapshotVersion >= 74 && boss.CoreHitLimit > 0
        ? boss.CoreHitLimit : Tuning.Boss.Collector.HitLimit;

    // The hover clock pauses at center and at both turns. Committing a return
    // freezes the muzzle. Resume the same point after the casing closes.
    private void MoveLantern(ref BossState boss)
    {
        if (boss.Emitter.Step == BossStep.Recover)
        {
            if (!boss.Emitter.Finished(ActionTick) && boss.OpeningHits < CollectorHitLimit(boss)) return;
            EndCollection(ref boss);
        }
        if (boss.Emitter.Step == BossStep.Track && boss.ReturnStyle == CollectorShot.Moving)
        {
            // Slide toward the next hover point before committing the aim.
            ref var moving = ref actors[boss.ActorSlot];
            int extent = Tuning.Boss.Hover.Amplitude * Scale;
            int offset = Difference(moving.PatrolX, moving.X, Width);
            if (boss.Emitter.Age(ActionTick) == 1) boss.OriginX = offset < 0 ? 1 : -1;
            moving.X = Wrap(moving.PatrolX + Math.Clamp(offset + boss.OriginX * Scale, -extent, extent), Width * Scale);
        }
        if (boss.Emitter.Step != BossStep.Idle) return;
        ref var actor = ref actors[boss.ActorSlot];
        int duration = Tuning.Boss.Hover.Duration;
        int pause = Tuning.Boss.Collector.Duel().PauseTicks;
        int leg = duration + pause;
        int age = boss.Motion.Start % leg;
        // Split the rests between center and the end of each traverse.
        int half = duration / 2;
        int travel = Math.Clamp(age - pause / 2, 0, half) + Math.Max(0, age - half - pause);
        int t = half + travel + (boss.Motion.Start >= leg ? duration : 0);
        t %= 2 * duration;
        var pos = HoverPoint(boss.ActorSlot, t % duration, t >= duration);
        actor.X = Wrap(actor.X + Math.Clamp(Difference(actor.X, pos.X, Width), -3 * Scale, 3 * Scale), Width * Scale);
        actor.Y = Wrap(actor.Y + Math.Clamp(Difference(actor.Y, pos.Y, Height), -Scale, Scale), Height * Scale);
        boss.Motion.Start = (boss.Motion.Start + 1) % (2 * leg);
    }

    private void QueueReturn(ref BossState boss, in Strike hit, int part, int free)
    {
        var c = Tuning.Boss.Collector;
        var rules = c.Duel();
        var style = PatternFor(boss, hit.Kind, boss.VolleySize);
        int warning = WarningFor(hit.Kind, style);
        if (boss.Emitter.Step == BossStep.Idle)
        {
            boss.PartySize = rules.AssistSurvivors ? ExchangePlayers() : PlayerCount;
            boss.ReturnStyle = style;
            int hold = c.HoldTicks * (5 - boss.Phase) / 4;
            if (boss.Phase > 1 && boss.AttackNumber % 4 == 1) hold += rules.GreedyTicks;
            bool empty = UsesChakram(hit.Source) ? HeldChakrams(hit.Source) == 0 : actors[hit.Source].Ammo == 0;
            if (boss.PartySize == 1 && empty) hold = Math.Min(hold, rules.EmptyHold);
            hold = Math.Clamp(hold, 1, Math.Max(1, c.Deadline - warning - 1));
            boss.Emitter.Begin(BossStep.Track, ActionTick, hold);
        }

        // FIFO. The first capture fixes the close tick. Each later weapon
        // reserves its own warning at the single muzzle, even after a long delay.
        int release = boss.Emitter.Start + boss.Emitter.Duration + warning;
        foreach (ref readonly var other in sockets.AsSpan())
            if (other.Occupied && other.Owner == boss.ActorSlot)
                release = Math.Max(release, other.Release + Math.Max(warning, ReleaseSpacing(boss.Phase)));
        sockets[free] = new WeaponSocket
        {
            Weapon = hit.Weapon + 1, Part = part, Owner = boss.ActorSlot, Generation = boss.Generation,
            Stored = ActionTick, Release = release,
            Deadline = boss.VolleySize == 0 ? ActionTick + c.Deadline : Math.Max(ActionTick + c.Deadline, release + 1)
        };
        boss.VolleySize++;
    }

    private static void EndCollection(ref BossState boss)
    {
        boss.Emitter = default;
        boss.OpeningHits = boss.CoreHitLimit = boss.RecoveryStart = boss.VolleySize = 0;
    }

    private void StepExchange(ref BossState boss)
    {
        if (boss.Emitter.Step is not (BossStep.Track or BossStep.Warning)) return;
        int next = -1;
        for (int i = 0; i < sockets.Length; i++)
        {
            ref readonly var pending = ref sockets[i];
            if (!pending.Occupied || pending.Owner != boss.ActorSlot) continue;
            PositionStored(i);
            if (next < 0) next = i;
        }
        if (next < 0)
        {
            // An unavailable target or a broken latch never awards a free hit.
            boss.Counter = Math.Min(boss.Counter, CollectorThreshold(boss.ActorSlot) - 1);
            EndCollection(ref boss);
            return;
        }
        if (boss.Emitter.Step == BossStep.Track && !boss.Emitter.Finished(ActionTick)) return;
        ref var shot = ref sockets[next];
        int key = shot.Weapon - 1;
        var weapon = Weapon(key);
        if (shot.Target == 0)
        {
            LockReturn(ref boss, ref shot, weapon);
            return;
        }
        if (ActionTick < shot.Release) return;

        var (vx, vy) = ReturnVelocity(boss.LockX, boss.LockY, LanternSpeed(weapon.Kind));
        ReleaseStored(next, vx, vy);
        boss.AttackNumber++;
        for (int i = next + 1; i < sockets.Length; i++)
        {
            ref var later = ref sockets[i];
            if (!later.Occupied || later.Owner != boss.ActorSlot) continue;
            var kind = Weapon(later.Weapon - 1).Kind;
            int ticks = WarningFor(kind, PatternFor(boss, kind));
            later.Release = Math.Max(later.Release, ActionTick + Math.Max(ticks, ReleaseSpacing(boss.Phase)));
            if (later.Release >= later.Deadline)
            {
                ReleaseStored(i);
                continue;
            }
            if (later.Release == ActionTick + ticks)
            {
                // Start the next full warning on this tick without firing twice.
                LockReturn(ref boss, ref later, Weapon(later.Weapon - 1));
            }
            return;
        }
        OpenLantern(ref boss);
    }

    private void LockReturn(ref BossState boss, ref WeaponSocket shot, WeaponInfo weapon)
    {
        var style = PatternFor(boss, weapon.Kind);
        int warning = WarningFor(weapon.Kind, style);
        boss.Emitter.Begin(BossStep.Warning, ActionTick, warning);
        if (ActionTick < shot.Release - warning || ActionTick + warning >= shot.Deadline) return;
        var origin = WeaponPosition(shot.Weapon - 1);
        int target = style == CollectorShot.Crossfire
            ? ChooseBossTarget(boss.ActorSlot, boss.Target, exclude: weapon.Source + 1, origin: origin) : 0;
        if (target == 0)
        {
            if (style == CollectorShot.Crossfire) style = CollectorShot.Direct;
            target = ChooseBossTarget(boss.ActorSlot, boss.Target, source: weapon.Source, origin: origin);
        }
        if (target == 0) return;
        TrackTarget(target, ref shot.LockX, ref shot.LockY);
        boss.Target = shot.Target = target;
        SetLanternAim(ref boss, origin, shot.LockX, shot.LockY, style, weapon.Kind);
        shot.Release = ActionTick + warning;
        Cue(shot.Owner, BossMoment.Lock, part: shot.Part, weapon: weapon.Kind);
        Sounds |= WorldSound.BossLock;
    }

    private void OpenLantern(ref BossState boss)
    {
        var c = Tuning.Boss.Collector;
        var rule = c.Duel();
        bool overloaded = boss.Counter >= CollectorThreshold(boss.ActorSlot);
        int bonus = Math.Max(0, boss.VolleySize - 1) * rule.ExtraTicks;
        int duration = overloaded ? Tuning.Boss.Party(PlayerCount).Recovery + rule.OverloadBonus : rule.RecoilTicks;
        boss.CoreHitLimit = overloaded ? c.HitLimit + PlayerCount - 1 : 1;
        boss.RecoveryStart = overloaded ? ActionTick : 0;
        boss.OpeningHits = 0;
        if (overloaded) boss.Counter = 0;
        boss.Emitter.Begin(BossStep.Recover, ActionTick, duration + bonus);
        Cue(boss.ActorSlot, BossMoment.Expose, detail: overloaded ? 1 : 0);
        if (overloaded) Sounds |= WorldSound.BossPhase;
    }

    private static (int X, int Y) ReturnVelocity(int dx, int dy, int pixelsPerSecond)
    {
        if (dx == 0 && dy == 0) dy = Scale;
        long length = IntegerSquareRoot((long)dx * dx + (long)dy * dy);
        int speed = SpeedPerTick(pixelsPerSecond);
        return ((int)(dx * (long)speed / length), (int)(dy * (long)speed / length));
    }
}
