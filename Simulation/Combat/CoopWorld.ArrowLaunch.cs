using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private const CoopInput ShootButtons = CoopInput.Shoot | CoopInput.ShootAlt;

    private void UpdateShot(int id, ref Actor a, CoopInput input, CoopInput before, int dx, int dy, bool seeking)
    {
        if (dx != 0 || dy != 0 || a.Aiming == 0)
        {
            a.AimX = dx == 0 && dy == 0 ? a.Facing : dx;
            a.AimY = dy;
        }
        int released = a.Aiming & ~(int)input;
        if ((released & (int)CoopInput.Shoot) != 0 && a.Ammo > 0 && Fire(id, a.AimX, a.AimY, seeking))
            a.Ammo--;
        if ((released & (int)CoopInput.ShootAlt) != 0 && a.Ammo > 0 && Fire(id, a.AimX, a.AimY, seeking))
            a.Ammo--;
        a.Aiming = a.Ammo > 0 ? (a.Aiming & (int)input) | (int)(input & ~before & ShootButtons) : 0;
    }

    private bool Fire(int owner, int dx, int dy, bool seeking)
    {
        if (dx == 0 && dy == 0)
            return false;
        int slot = Array.FindIndex(arrows, arrow => arrow.Mode == 0);
        if (slot < 0)
            return false;
        Actor a = actors[owner];
        int speed = Tuning.Arrows.ArrowLaunchSpeed * Scale / 60;
        if (dx != 0 && dy != 0)
            speed = speed * 181 / 256;
        arrows[slot] = new Arrow
        {
            Mode = 1,
            Owner = owner,
            OwnerGeneration = a.Generation,
            X = a.X,
            Y = Wrap(a.Y - ArrowOriginHeight(owner, a) * Scale, Height * Scale),
            Vx = dx * speed,
            Vy = dy * speed
        };
        ref Arrow shot = ref arrows[slot];
        // Move the tip to the muzzle in pixel steps. A point-blank target or wall
        // can stop this advance, and ordinary collision will handle that impact.
        int muzzleSteps = Math.Min(dx == 0 ? int.MaxValue : (BodyWidth(owner) + 1) / 2,
            dy == 0 ? int.MaxValue : dy < 0 ? BodyHeight(owner, a) - ArrowOriginHeight(owner, a) : ArrowOriginHeight(owner, a));
        for (int step = 0; step < muzzleSteps; step++)
        {
            int x = Wrap(shot.X + dx * Scale, Width * Scale);
            int y = Wrap(shot.Y + dy * Scale, Height * Scale);
            if (FindArrowTerrain(x, y, shot.Y) >= 0 || OtherActorContains(owner, x, y))
                break;
            TriggerCrushersFromArrow(x, y);
            shot.X = x;
            shot.Y = y;
        }
        shot.Cleared = ActorContains(owner, shot.X, shot.Y) ? 0 : 1;
        ApplySeeking(ref shot, seeking, launching: true);
        counters.Shots++;
        Sounds |= WorldSound.Bow;
        if (owner >= PlayerCapacity)
            counters.EnemyShots++;
        return true;
    }

    private bool OtherActorContains(int owner, int x, int y)
    {
        for (int id = 0; id < actors.Length; id++)
            if (id != owner && IsTangible(id) && ActorContains(id, x, y))
                return true;
        return false;
    }
}
