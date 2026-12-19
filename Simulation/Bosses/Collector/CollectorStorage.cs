using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    // The core and both racks are projectile targets, never moving solids.
    private void SpawnCollector(int id)
    {
        ref var boss = ref bosses[id - PlayerCapacity];
        ref var a = ref actors[id];
        if (boss.Phase > 1)
            a.Health = Math.Max(1, boss.MaxHealth * (boss.Phase == 2 ?
                Tuning.Boss.PhaseTwoPercent : Tuning.Boss.Collector.LastPhasePercent) / 100);
        var c = Tuning.Boss.Collector;
        AddPart(id, PartRole.Core, 0, 0, 30, 36);
        for (int side = -1; side <= 1; side += 2)
        {
            AddPart(id, PartRole.Rack, 0, 0, c.RackWidth, c.RackHeight);
            parts[partCount - 1].Target = side;
            parts[partCount - 1].Health = c.LockHealth;
        }
    }

    private void StepCollector(int id)
    {
        ActivateBoss(id);
        ref var boss = ref bosses[id - PlayerCapacity];
        if (boss.Stage != EncounterStage.Active) return;
        MoveCollector(ref boss);
        ref var actor = ref actors[id];
        var c = Tuning.Boss.Collector;
        for (int i = 0; i < partCount; i++)
        {
            ref var p = ref parts[i];
            if (p.Owner != id) continue;
            if (p.Role == PartRole.Rack && p.Health == 0 && ActionTick - p.Start >= c.RepairTicks)
                p.Health = c.LockHealth;
            ref var tile = ref tiles[DynamicTileCount + i];
            tile.X = Wrap(actor.X + (p.Target * c.RackOffset - p.Width / 2) * Scale, Width * Scale);
            tile.Y = Wrap(actor.Y - (18 + p.Height / 2) * Scale, Height * Scale);
        }
        StepReleases(ref boss);
    }

    private int CollectorPartAt(int id, int x, int y, int padding)
    {
        for (int i = 0; i < partCount; i++)
        {
            ref readonly var p = ref parts[i];
            if (p.Owner != id || p.Generation != actors[id].Generation) continue;
            var tile = tiles[DynamicTileCount + i];
            if (Math.Abs(Difference(tile.X + p.Width * Scale / 2, x, Width)) < (p.Width + 2 * padding) * Scale / 2 &&
                Math.Abs(Difference(tile.Y + p.Height * Scale / 2, y, Height)) < (p.Height + 2 * padding) * Scale / 2)
                return i;
        }
        return -1;
    }

    private int RackLoad(int part)
    {
        int count = 0;
        foreach (ref readonly var s in sockets.AsSpan()) if (s.Occupied && s.Part == part) count++;
        return count;
    }

    private ComponentResponse CollectorContact(int id, in Strike hit)
    {
        ref var b = ref bosses[id - PlayerCapacity];
        if (b.Stage != EncounterStage.Active || (uint)hit.Source >= PlayerCount || hit.Weapon < 0)
            return ComponentResponse.Deflect;
        int part = CollectorPartAt(id, hit.X, hit.Y, hit.Kind == ProjectileKind.Chakram ? ChakramRadius : 2);
        if (part < 0 || links[hit.Weapon].Socket != 0) return ComponentResponse.Deflect;
        if (hit.Weapon < ArrowCapacity && !CanInterceptProjectile(hit.Weapon))
            return ComponentResponse.Deflect;
        if (b.Emitter.Step == BossStep.Recover) return HitCollectorCore(ref b, part, hit);
        if (b.Counter >= Tuning.Boss.Collector.Threshold(PlayerCount)) return ComponentResponse.Deflect;
        ref var contact = ref parts[part];
        if (contact.Role == PartRole.Rack && b.Phase >= 2 && RackLoad(part) != 0 &&
            Math.Abs(Difference(actors[id].Y - 18 * Scale, hit.Y, Height)) <= 5 * Scale)
        {
            if (--contact.Health == 0)
            {
                contact.Start = ActionTick;
                EjectRack(id, part);
                Sounds |= WorldSound.Break;
            }
            return ComponentResponse.Eject;
        }
        int selected = -1, count = 0, free = -1;
        for (int i = 0; i < sockets.Length; i++)
        {
            if (sockets[i].Occupied) count++;
            else if (free < 0) free = i;
        }
        var c = Tuning.Boss.Collector;
        if (free < 0 || count >= c.CapacityFor(PlayerCount, b.Phase)) return ComponentResponse.Deflect;
        for (int i = 0; i < partCount; i++)
        {
            var p = parts[i];
            if (p.Owner != id || p.Role != PartRole.Rack || p.Health <= 0 || b.Phase == 1 && p.Target > 0) continue;
            if (selected < 0 || RackLoad(i) < RackLoad(selected)) selected = i;
            if (i == part) { selected = i; break; }
        }
        if (selected < 0) return ComponentResponse.Deflect;
        int warning = WarningFor(hit.Kind);
        int hold = Math.Max(1, c.HoldTicks * (5 - b.Phase) / 4);
        if (UsesChakram(hit.Source) ? HeldChakrams(hit.Source) == 0 : actors[hit.Source].Ammo == 0)
            hold = Math.Min(hold, 18);
        int release = ActionTick + Math.Min(hold + warning, c.Deadline - 1);
        foreach (ref readonly var other in sockets.AsSpan())
            if (other.Occupied && (other.Part == selected || Tuning.Boss.Party(PlayerCount).Targets == 1))
                release = Math.Max(release, other.Release + Math.Max(1, c.ReleaseGap / (b.Phase == 3 ? 2 : 1)));
        sockets[free] = new WeaponSocket
        {
            Weapon = hit.Weapon + 1, Part = selected, Owner = id, Generation = b.Generation,
            Stored = ActionTick, Release = release,
            Deadline = ActionTick + c.Deadline
        };
        links[hit.Weapon] = new WeaponLink { Socket = free + 1 };
        if (hit.Weapon < ArrowCapacity)
        {
            ref var a = ref arrows[hit.Weapon];
            a.Mode = StoredArrow;
            a.Vx = a.Vy = a.SupportTile = a.SeekTarget = 0;
        }
        else
        {
            int ring = hit.Weapon - ArrowCapacity;
            chakramSupports[ring] = default;
            chakrams[ring].Mode = ChakramMode.Stored;
            chakrams[ring].Vx = chakrams[ring].Vy = 0;
        }
        PositionStored(free);
        b.Counter++;
        Sounds |= WorldSound.Catch;
        ReportImpact(ImpactKind.Catch, id, hit.X, hit.Y, hit.Vx, hit.Vy, hit.Source);
        return ComponentResponse.Capture;
    }

    private void PositionStored(int index)
    {
        var s = sockets[index];
        int id = s.Weapon - 1, row = 0;
        for (int i = 0; i < index; i++)
            if (sockets[i].Occupied && sockets[i].Part == s.Part) row++;
        var p = parts[s.Part];
        var tile = tiles[DynamicTileCount + s.Part];
        int x = Wrap(tile.X + p.Width * Scale / 2, Width * Scale);
        int y = Wrap(tile.Y + (row + 1) * p.Height * Scale / (RackLoad(s.Part) + 1), Height * Scale);
        if (id < ArrowCapacity) (arrows[id].X, arrows[id].Y) = (x, y);
        else (chakrams[id - ArrowCapacity].X, chakrams[id - ArrowCapacity].Y) = (x, y);
    }
}
