using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private int WarningFor(ProjectileKind kind) =>
        Tuning.Boss.Collector.WarningTicks + (kind == ProjectileKind.Spear ? Tuning.Boss.Collector.SpearWindup : 0);

    private int ReleaseSpacing(int phase) => Math.Max(1, Tuning.Boss.Collector.ReleaseGap / (phase == 3 ? 2 : 1));

    private void StepReleases(ref BossState boss)
    {
        var c = Tuning.Boss.Collector;
        for (int i = 0; i < sockets.Length; i++)
        {
            ref var socket = ref sockets[i];
            if (!socket.Occupied || socket.Owner != boss.ActorSlot || socket.Generation != boss.Generation ||
                socket.Part >= partCount || parts[socket.Part].Health <= 0 || ActionTick >= socket.Deadline) continue;
            PositionStored(i);
            int key = socket.Weapon - 1;
            var info = Weapon(key);
            if (socket.Target == 0)
            {
                int warning = WarningFor(info.Kind);
                if (ActionTick < socket.Release - warning || ActionTick + warning >= socket.Deadline) continue;
                // A delayed target can bring several shots due on the same tick.
                // Reserve the muzzle before committing the full aim warning.
                if (!Tuning.LegacyCollectorRacks)
                {
                    int gap = ReleaseSpacing(boss.Phase);
                    foreach (ref readonly var other in sockets.AsSpan())
                        if (other.Occupied && other.Owner == socket.Owner && other.Target != 0 &&
                            Math.Abs(other.Release - (ActionTick + warning)) < gap)
                            socket.Release = Math.Max(socket.Release, other.Release + gap);
                    if (ActionTick + warning < socket.Release) continue;
                }
                int chosen = ChooseBossTarget(boss.ActorSlot, boss.Target, source: info.Source, origin: WeaponPosition(key));
                if (chosen == 0) continue;
                TrackTarget(chosen, ref socket.LockX, ref socket.LockY);
                boss.Target = socket.Target = chosen;
                socket.Release = ActionTick + warning;
                Cue(socket.Owner, BossMoment.Lock, part: socket.Part, weapon: info.Kind);
                Sounds |= WorldSound.BossLock;
            }
            if (ActionTick < socket.Release) continue;
            var (x, y) = WeaponPosition(key);
            int dx = Difference(x, socket.LockX, Width), dy = Difference(y, socket.LockY, Height);
            if (dx == 0 && dy == 0) dy = Scale;
            int speed = SpeedPerTick(info.Kind switch
            {
                ProjectileKind.Spear => c.SpearSpeed, ProjectileKind.Chakram => c.RingSpeed, _ => c.ArrowSpeed
            });
            long length = IntegerSquareRoot((long)dx * dx + (long)dy * dy);
            ReleaseStored(i, (int)(dx * (long)speed / length), (int)(dy * (long)speed / length));
            if (!Tuning.LegacyCollectorRacks)
                foreach (ref var pending in sockets.AsSpan())
                    if (pending.Occupied && pending.Owner == boss.ActorSlot && pending.Target == 0)
                        pending.Release = Math.Max(pending.Release, ActionTick + ReleaseSpacing(boss.Phase));
            boss.AttackNumber++;
        }
    }

    public MotionPoint WeaponPosition(int key) => key < ArrowCapacity ? new(arrows[key].X, arrows[key].Y) :
        new(chakrams[key - ArrowCapacity].X, chakrams[key - ArrowCapacity].Y);
}
