using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    public const int HeadRadius = 20;

    // Clockwise octants from the right. The integer slope is tan(22.5 degrees).
    public static int ArmorSector(int dx, int dy)
    {
        int x = Math.Abs(dx), y = Math.Abs(dy);
        if (y * 1000 <= x * 414) return dx >= 0 ? 0 : 4;
        if (x * 1000 <= y * 414) return dy >= 0 ? 2 : 6;
        return dy >= 0 ? dx >= 0 ? 1 : 3 : dx >= 0 ? 7 : 5;
    }

    private int ContactSector(int id, int x, int y) => ArmorSector(
        Difference(actors[id].X, x, Width), Difference(actors[id].Y - HeadRadius * Scale, y, Height));

    private int HeadIndex(int owner)
    {
        for (int i = 0; i < partCount; i++)
            if (parts[i].Owner == owner && parts[i].Role == PartRole.Head &&
                parts[i].Generation == actors[owner].Generation) return i;
        return -1;
    }

    public bool HeadArmored(int owner, int sector)
    {
        int index = HeadIndex(owner);
        if (index < 0) return false;
        if (SnapshotVersion >= 65) return (parts[index].Armor & (1 << sector)) != 0;
        for (int plates = parts[index].Armor; plates != 0; plates >>= 4)
            if ((plates & 15) == sector + 1) return true;
        return false;
    }

    // The head stays passable from below and the sides. Test the point on the
    // player's feet nearest the center against the upper arc on each downward step.
    private bool StompSeal(int player, int x, int previousY, int delta)
    {
        const int radius = HeadRadius * Scale;
        int halfWidth = BodyWidth(player) * Scale / 2;
        foreach (ref readonly var part in Parts)
        {
            if (part.Role != PartRole.Head) continue;
            int id = part.Owner;
            ref readonly var head = ref actors[id];
            if (head.Kind != ArenaPieceKind.Colossus || !IsTangible(id) || Boss(id).Stage != EncounterStage.Active)
                continue;
            int centerY = head.Y - radius;
            int above = Difference(previousY, centerY, Height);
            if (above <= 0 || above > radius + delta) continue;
            int dx = Difference(head.X, x, Width);
            dx -= Math.Clamp(dx, -halfWidth, halfWidth);
            if (Math.Abs(dx) >= radius) continue;
            int arc = radius * radius - dx * dx;
            int next = Math.Max(0, above - delta);
            if (above * above < arc || next * next >= arc) continue;

            int contactX = Wrap(head.X + dx, Width * Scale);
            int contactY = Wrap(previousY + delta, Height * Scale);
            if (ContactSector(id, contactX, contactY) is not (5 or 6 or 7)) continue;
            if (!HitHead(id, contactX, contactY, 0, Scale, player))
            {
                Sounds |= WorldSound.Shield;
                ReportImpact(ImpactKind.Shield, id, contactX, contactY, 0, Scale, player);
            }
            counters.Stomps++;
            return true;
        }
        return false;
    }

    private bool HitHead(int id, int x, int y, int vx, int vy, int source)
    {
        int index = HeadIndex(id);
        int sector = ContactSector(id, x, y);
        if (index < 0 || Tuning.BossInvincible || HeadArmored(id, sector)) return false;

        ref var head = ref parts[index];
        if (SnapshotVersion < 65)
        {
            int mask = (1 << (4 * Tuning.Boss.Colossus.ArmorMemory)) - 1;
            head.Armor = ((head.Armor << 4) | (sector + 1)) & mask;
        }
        else
        {
            head.Armor |= 1 << sector;
            if (head.Armor == 255)
            {
                head.Start = ActionTick;
                head.Duration = Tuning.Boss.Colossus.Stroke?.ShatterTicks ?? 24;
                Cue(id, BossMoment.Shatter);
                Sounds |= WorldSound.BossPhase;
            }
        }
        counters.Hits++;
        Cue(id, BossMoment.Plate, x, y, source, detail: sector);
        Sounds |= WorldSound.Hit;
        if (--actors[id].Health == 0)
            Kill(id, vx, vy, source);
        else
            ReportImpact(ImpactKind.EnemyHurt, id, x, y, vx, vy, source);
        return true;
    }
}
