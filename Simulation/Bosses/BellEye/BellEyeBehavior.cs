using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private void StepBoss(int id, uint seed)
    {
        ActivateBoss(id);
        ref var state = ref bosses[id - PlayerCapacity];
        if (state.Mode == BossMode.Classic)
        {
            StepBellEye(id, seed);
            return;
        }
        if (state.Stage == EncounterStage.Transition)
        {
            if (state.Mode == BossMode.Bell)
            {
                if (!StepChainBreak(id, ref state)) return;
            }
            else if (ActionTick - state.PhaseStart < Tuning.Boss.TransitionTicks) return;
            state.Phase++;
            state.AttackNumber = 0;
            state.PhaseStart = ActionTick;
            state.Stage = EncounterStage.Active;
            actors[id].Health -= state.BankedHits;
            state.BankedHits = 0;
            if (actors[id].Health <= 0)
            {
                Kill(id, source: state.LastSource);
                return;
            }
        }

        if (state.Mode == BossMode.Hand) return;
        if (state.Mode == BossMode.Bell && state.Phase == 2)
        {
            if (!StepPendulum(id, ref state)) return;
        }
        else if (!state.OpenCore && !StepBellEyePush(id) && ActionTick >= actors[id].StaggerUntil)
            Hover(id, ref state.Motion);
        StepVolley(id, ref state);
    }

    private void Hover(int id, ref BossChannel motion)
    {
        var settings = Tuning.Boss.Hover;
        ref var actor = ref actors[id];
        if (motion.Finished(ActionTick))
            motion.Begin(motion.Step == BossStep.Outbound ? BossStep.Inbound : BossStep.Outbound,
                ActionTick, settings.Duration);
        var destination = HoverPoint(id, motion.Age(ActionTick), motion.Step == BossStep.Inbound);
        int speed = Scale * 3;
        TryPushActor(id, Math.Clamp(Difference(actor.X, destination.X, Width), -speed, speed), true, -1, BodyHeight(id, actor), BodyWidth(id));
        TryPushActor(id, Math.Clamp(Difference(actor.Y, destination.Y, Height), -speed, speed), false, -1, BodyHeight(id, actor), BodyWidth(id));
    }

    public MotionPoint HoverPoint(int id, int elapsed, bool inbound)
    {
        var settings = Tuning.Boss.Hover;
        var center = new MotionPoint(actors[id].PatrolX, actors[id].PatrolY);
        int amplitude = settings.Amplitude * Scale;
        int t = new FixedTween(settings.Duration, settings.Curve).Progress(elapsed);
        return Trajectory.Quadratic(center with { X = center.X - amplitude },
            center with { Y = center.Y - 2 * settings.Lift * Scale }, center with { X = center.X + amplitude },
            inbound ? FixedEasing.One - t : t);
    }

    private void StepVolley(int id, ref BossState state)
    {
        ref var actor = ref actors[id];
        var tuning = Tuning.Boss.Volley;
        ref var channel = ref state.Emitter;
        var party = Tuning.Boss.Party(state.PartySize);
        // The exposed eye alternates open and split fans. Its resting time
        // shrinks as health falls or players leave it alive for more volleys.
        int recovery = party.Recovery;
        if (state.OpenCore)
        {
            int hp = BellGate(state, 3);
            int pressure = Math.Max(Math.Min(4, state.AttackNumber - 1), (hp - actor.Health) * 4 / hp);
            recovery = Math.Max(1, recovery * (6 - pressure) / 10);
        }
        BossSequence.AdvanceVolley(ref channel, ActionTick, tuning, recovery);
        if (channel.Step == BossStep.Warning && channel.Start == ActionTick)
        {
            Cue(id, BossMoment.Lock);
            Sounds |= WorldSound.BossLock;
        }
        var (x, y) = BellMuzzle(id);
        if (channel.Step == BossStep.Idle)
        {
            if (!state.OpenCore)
            {
                int target = ChooseBossTarget(id, state.Target);
                if (target == 0) return;
                state.Target = target;
                state.SecondTarget = party.Targets > 1 ? ChooseBossTarget(id, state.SecondTarget, target) : 0;
            }
            state.Attack = BossSequence.Select(state, Tuning.ForceAttack, Tuning.Boss);
            state.Counter = 0;
            state.PreviousAttack = state.Attack;
            state.AttackNumber++;
            channel.Begin(BossStep.Track, ActionTick, tuning.TrackTicks);
        }
        if (state.OpenCore)
        {
            int age = channel.Age(ActionTick);
            if (channel.Step != BossStep.Fire || age % tuning.IntervalTicks != 0) return;
            int shots = counters.EnemyShots;
            for (int ray = 0; ray < tuning.Rays; ray++)
            {
                var (dx, dy) = CoreRay(state.Attack, age / tuning.IntervalTicks, ray);
                FireBullet(id, x, y, dx, dy, (long)dx * dx + (long)dy * dy, tuning.Speed, muzzleOffsetPixels: 0);
            }
            if (counters.EnemyShots > shots)
            {
                Cue(id, BossMoment.Fire, x, y, detail: channel.Age(ActionTick) / tuning.IntervalTicks);
                Sounds |= WorldSound.BossPulse;
            }
            return;
        }
        if (channel.Step == BossStep.Track)
        {
            TrackTarget(state.Target, ref state.LockX, ref state.LockY);
            TrackTarget(state.SecondTarget, ref state.SecondX, ref state.SecondY);
        }
        actor.AimX = Difference(x, state.LockX, Width);
        actor.AimY = Difference(y, state.LockY, Height);
        if (channel.Step != BossStep.Fire || channel.Age(ActionTick) % tuning.IntervalTicks != 0) return;
        int before = counters.EnemyShots;
        FirePattern(id, x, y, actor.AimX, actor.AimY, state.Attack, tuning);
        if (state.SecondTarget != 0)
            FirePattern(id, x, y, Difference(x, state.SecondX, Width),
                Difference(y, state.SecondY, Height), state.Attack, tuning);
        if (counters.EnemyShots > before)
        {
            Cue(id, BossMoment.Fire, x, y, detail: channel.Age(ActionTick) / tuning.IntervalTicks);
            Sounds |= WorldSound.BossPulse;
        }
    }

    // Interleave fan gaps on successive pulses. The core can keep firing
    // above the platform even when no player is visible from ground level.
    public MotionPoint CoreRay(BossAttack attack, int pulse, int ray)
    {
        int count = Tuning.Boss.Volley.Rays;
        bool split = (attack == BossAttack.Split) ^ ((pulse & 1) != 0);
        int angle = count == 1 ? FixedEasing.One / 4 : split
            ? (ray * 2 + 1) * FixedEasing.One / (4 * count)
            : ray * FixedEasing.One / (2 * (count - 1));
        return Trajectory.Orbit(default, 4 * Scale, 4 * Scale, -angle);
    }

    private void FirePattern(int id, int x, int y, int dx, int dy, BossAttack attack, VolleySettings tuning)
    {
        if (dx == 0 && dy == 0) return;
        // Fire from the center out. Split leaves the locked aim line safe.
        for (int i = 0; i < tuning.Rays; i++)
        {
            int pulse = bosses[id - PlayerCapacity].Emitter.Age(ActionTick) / tuning.IntervalTicks;
            var ray = ProjectileFormation.Ray(new(x, y), new(dx, dy), i, pulse, attack, tuning, Tuning.Boss.Pattern);
            var (vx, vy) = ray.Direction;
            if (vx != 0 || vy != 0)
                FireBullet(id, ray.Origin.X, ray.Origin.Y, vx, vy, (long)vx * vx + (long)vy * vy, tuning.Speed, muzzleOffsetPixels: 0);
        }
    }
}
