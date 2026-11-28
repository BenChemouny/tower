using System;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private void StartDodge(int id, ref Actor a, bool ground, ref int dx, ref int dy)
    {
        a.DodgeBuffer = 0;
        Sounds |= WorldSound.Dash;
        a.Aiming = 0;
        a.Dash = Tuning.Player.DodgeTicks;
        a.DashStarted = ActionTick;
        a.JumpHold = 0;
        a.Ledge = 0;
        a.LedgeGraceTicks = a.LedgeJumpDir = a.LedgeJumpSupport = 0;
        bool slide = ground && dy > 0;
        a.Slide = slide ? 1 : 0;
        if (slide)
        {
            a.Duck = 1;
            dy = 0;
        }
        if (dx == 0 && dy == 0)
            dx = a.Facing;
        int speed = slide ? Tuning.Player.SlideSpeed : Tuning.Player.DodgeSpeed;
        if (dx != 0 && dy != 0)
            speed = speed * 181 / 256;
        int dodgeVx = dx * speed;
        if (id >= PlayerCapacity || (long)a.Vx * dx <= speed)
            a.Vx = dodgeVx;
        a.Vy = dy * speed;
        (a.DodgeDirX, a.DodgeDirY) = (dx, dy);
        a.WallRetentionTicks = 0;
        if (ground && dy >= 0)
            a.Coyote = Tuning.Player.DodgeCoyoteTicks;
        CatchPending(id);
    }

    private void EndDodge(ref Actor a, bool preserve)
    {
        a.Dash = a.Slide = 0;
        a.Cooldown = Tuning.Player.DodgeCooldownTicks;
        if (preserve)
            a.Boost = Tuning.Player.BoostTicks;
        else
            a.Vx = a.Vy = 0;
    }
}
