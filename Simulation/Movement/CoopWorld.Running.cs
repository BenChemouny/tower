using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private void UpdateCrouch(ref Actor a, int dy, bool ground, bool dropping)
    {
        bool crouchBlocked = a.Duck != 0 && MovementWorld.BlocksActor(a.Y, a.X, a.Y, false, ActorHeight);
        bool liftFromSlideTap = a.SlideTapJump && a.JumpBuffer > 0 && a.Coyote > 0 && !dropping && !crouchBlocked;
        a.Duck = (ground && dy > 0 && a.Aiming == 0 && !liftFromSlideTap) || crouchBlocked ? 1 : 0;
    }

    private void ApplyRunSpeed(ref Actor a, int dx, bool ground, bool player)
    {
        int run = player ? SpeedPerTick(Tuning.Player.RunSpeedPixelsPerSecond) :
            SpeedPerTick(Tuning.Enemies.Archer.MovementSpeedPixelsPerSecond);
        int target = a.Aiming != 0 || a.Duck != 0 ? 0 : dx * run;
        if (a.Boost > 0 && Math.Abs(a.Vx) > run)
            a.Vx = Approach(a.Vx, target, ground ? Tuning.Player.GroundBoostDrag : Tuning.Player.AirBoostDrag);
        else if (a.Aiming == 0 || ground)
        {
            bool braking = target == 0 || a.Vx != 0 && Math.Sign(a.Vx) != Math.Sign(target);
            int rate = ground
                ? (braking ? Tuning.Player.GroundRunBraking : Tuning.Player.GroundRunAcceleration)
                : (braking ? Tuning.Player.AirRunBraking : Tuning.Player.AirRunAcceleration);
            a.Vx = Approach(a.Vx, braking ? 0 : target, rate);
        }
    }

    private void ApplyGravity(int id, ref Actor a, int dx, int dy, int wall, bool ground)
    {
        bool player = id < PlayerCapacity;
        int gravity = Tuning.Player.JumpGravity;
        if (a.JumpHold > 0)
        {
            a.JumpHold--;
            gravity = Tuning.Player.HeldJumpGravity;
        }
        int fallLimit = dy > 0 && a.Aiming == 0 ? Tuning.Player.FastFallSpeed : Tuning.Player.FallSpeed;
        bool wallSliding = player && !ground && a.Vy >= 0 && a.Aiming == 0 && a.Wings == 0 &&
            dx != 0 && dx == wall && dy <= 0 &&
            !MovementWorld.BlocksActor(a.Y, a.X, a.Y + Tuning.Player.WallSlideFloorClearancePixels * Scale, false, BodyHeight(id, a));
        if (wallSliding)
        {
            a.WallSlideDir = dx;
            int start = SpeedPerTick(Tuning.Player.WallSlideStartSpeedPixelsPerSecond);
            int max = SpeedPerTick(Tuning.Player.WallSlideMaxSpeedPixelsPerSecond);
            int rampTicks = Tuning.Player.WallSlideRampTicks;
            fallLimit = start + (int)((long)(max - start) * a.WallSlideTicks / rampTicks);
            if (a.WallSlideTicks < rampTicks)
                a.WallSlideTicks++;
        }
        else if (!player && dx == wall && wall != 0 && dy <= 0)
            fallLimit = 170;
        a.Vy = (wallSliding || a.Boost > 0) && a.Vy > fallLimit
            ? Approach(a.Vy, fallLimit, gravity)
            : Math.Min(fallLimit, a.Vy + gravity);
    }
}
