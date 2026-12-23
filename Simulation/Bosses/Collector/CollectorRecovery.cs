using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private void RetireCollector(int id)
    {
        EjectRack(id);
        RetireParts(id);
    }

    private void EjectRack(int id, int part = -1)
    {
        for (int i = 0; i < sockets.Length; i++)
        {
            var s = sockets[i];
            if (s.Occupied && s.Owner == id && (part < 0 || part == s.Part)) ReleaseStored(i);
        }
    }

    // Detach before any projectile stepping. The same slot always leaves the socket.
    private void ReleaseStored(int index, int vx = 0, int vy = 0)
    {
        var s = sockets[index];
        sockets[index] = default;
        int key = s.Weapon - 1;
        bool safe = vx == 0 && vy == 0;
        links[key] = new WeaponLink { Launcher = s.Owner + 1, RecoverAt = ActionTick + Tuning.Boss.Collector.RecoveryTicks };
        if (SnapshotVersion >= 74)
        {
            var c = Tuning.Boss.Collector;
            int rescue = safe ? 60 : c.Duel().RescueTicks;
            var boss = Boss(s.Owner);
            if (!safe && boss.ReturnStyle == CollectorShot.Wrapped)
                rescue = Math.Max(rescue, Math.Abs(boss.LockX) / Math.Max(1, Math.Abs(vx)) + 8);
            links[key].RecoverAt = ActionTick + Math.Min(c.RecoveryTicks, rescue);
        }
        if (key < ArrowCapacity)
        {
            ref var a = ref arrows[key];
            a = new Arrow
            {
                Mode = 1, OriginalOwner = a.OriginalOwner, Owner = s.Owner, OwnerGeneration = s.Generation,
                Kind = a.Kind, X = a.X, Y = a.Y, Vx = vx, Vy = vy, Cleared = 1, SeekTarget = -1,
                Ricochet = safe ? SafeReturn : 0
            };
            Sounds |= safe ? WorldSound.Tink : IsSpear(a) ? WorldSound.SpearRelease : WorldSound.Bow;
        }
        else
        {
            ref var r = ref chakrams[key - ArrowCapacity];
            r.Mode = safe ? ChakramMode.Exhausted : ChakramMode.Flying;
            r.Controller = s.Owner;
            r.Vx = vx;
            r.Vy = vy;
            r.Cleared = 1;
            r.ContactMask = 0;
            r.LaunchTick = r.BounceTick = ActionTick;
            r.Energy = safe ? 0 : ChakramEnergy;
            Sounds |= safe ? WorldSound.Tink : WorldSound.ChakramRelease;
        }
        if (!safe)
        {
            counters.EnemyShots++;
            var at = WeaponPosition(key);
            Cue(s.Owner, BossMoment.Release, at.X, at.Y, s.Target - 1, s.Part, Weapon(key).Kind);
        }
    }

    private (int X, int Y) LanternReturn(int key, int player, int x, int y, int speedPercent)
    {
        var c = Tuning.Boss.Collector;
        links[key].RecoverAt = ActionTick + Math.Min(c.RecoveryTicks, c.Duel().RescueTicks);
        if ((uint)player >= PlayerCount || !IsTangible(player)) return (0, Scale);
        var target = actors[player];
        int dx = Difference(x, target.X, Width);
        int dy = Difference(y, target.Y - ArrowOriginHeight(player, target) * Scale, Height);
        return ReturnVelocity(dx, dy, c.Duel().ReturnSpeed * speedPercent / 100);
    }

    // The last resort moves a stranded weapon to a live compatible user. It
    // never credits ammo directly or bypasses normal recovery capacity checks.
    private void StepRecovery()
    {
        for (int i = 0; i < sockets.Length; i++)
        {
            var s = sockets[i];
            if (!s.Occupied) continue;
            if (ActionTick >= s.Deadline || s.Part >= partCount || parts[s.Part].Health <= 0 ||
                parts[s.Part].Generation != s.Generation || parts[s.Part].Owner != s.Owner || !Boss(s.Owner).Pending)
                ReleaseStored(i);
        }
        for (int key = 0; key < links.Length; key++)
        {
            ref var link = ref links[key];
            if (link.RecoverAt == 0 || ActionTick < link.RecoverAt) continue;
            if (key < ArrowCapacity)
            {
                ref var a = ref arrows[key];
                if (a.Mode == 0) { link = default; continue; }
                if (a.Mode == 3 || corpses[key].Phase != CorpsePhase.None) continue;
                for (int i = 0; i < PlayerCount; i++)
                {
                    int player = (a.OriginalOwner + i) % PlayerCount;
                    if (!IsTangible(player) || !CanCollect(player, a)) continue;
                    DropArrow(ref a);
                    a.Ricochet = SafeReturn;
                    a.PickupDelay = 0;
                    a.Cleared = 1;
                    a.X = actors[player].X;
                    a.Y = Wrap(actors[player].Y - 4 * Scale, Height * Scale);
                    link.RecoverAt = ActionTick + 60;
                    break;
                }
            }
            else
            {
                int slot = key - ArrowCapacity;
                int player = ChakramOwner(slot);
                if (!IsTangible(player)) continue;
                ref var r = ref chakrams[slot];
                if (r.Mode == ChakramMode.Held) { link = default; continue; }
                r.Mode = ChakramMode.Exhausted;
                r.Energy = r.Vx = r.Vy = 0;
                r.X = actors[player].X;
                r.Y = Wrap(actors[player].Y - 4 * Scale, Height * Scale);
                chakramSupports[slot] = default;
                link.RecoverAt = ActionTick + 60;
            }
        }
    }
}
