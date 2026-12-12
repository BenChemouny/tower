using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private bool CanDashJump(Actor a, bool dropping) => !dropping && a.DodgeDirX != 0 && a.DodgeDirY == 0 &&
        ActionTick - a.DashStarted < Tuning.Player.DodgeTicks && (a.LastPad == 0 || !HasJumpPad(a.LastPad - 1));

    private static void AgeJumpWindows(ref Actor a, bool ground)
    {
        if (!ground) a.Coyote = Math.Max(0, a.Coyote - 1);
        a.JumpBuffer = Math.Max(0, a.JumpBuffer - 1);
        a.DodgeBuffer = Math.Max(0, a.DodgeBuffer - 1);
        a.Boost = Math.Max(0, a.Boost - 1);
        a.WallForce = Math.Max(0, a.WallForce - 1);
        a.LedgeGraceTicks = Math.Max(0, a.LedgeGraceTicks - 1);
    }

    private void Jump(int id, ref Actor a, int dx, int wall, bool wing, bool super = false, bool superWall = false,
        MovementAction action = MovementAction.None)
    {
        a.LedgeGraceTicks = a.LedgeJumpDir = a.LedgeJumpSupport = 0;
        bool hyper = super && a.Duck != 0;
        int incomingX = a.Vx;
        if (super)
        {
            EndDodge(ref a, true, keepShot: Tuning.DashCancelShots);
            if (Tuning.DashCancelShots)
                a.FollowupShotTicks = SuperShotFollowupTicks + 1;
            a.Duck = 0;
        }
        int jumpPad = !wing && a.Coyote > 0 && wall == 0 ? a.LastPad : 0;
        if (jumpPad > 0 && !HasJumpPad(jumpPad - 1))
            jumpPad = 0;
        a.JumpSpeed = superWall ? SpeedPerTick(Tuning.Player.SuperWallJumpVerticalSpeedPixelsPerSecond) :
            super ? SpeedPerTick(Tuning.Player.SuperJumpVerticalSpeedPixelsPerSecond) :
            wing ? Tuning.Player.WingJumpSpeed : jumpPad != 0 ? Tuning.Tiles.PadJumpSpeed : Tuning.Player.JumpSpeed;
        a.JumpHold = wing ? Tuning.Player.WingJumpHoldTicks : Tuning.Player.JumpHoldTicks;
        a.Vy = -a.JumpSpeed;
        int wallSpeed = superWall ? SpeedPerTick(Tuning.Player.SuperWallJumpHorizontalSpeedPixelsPerSecond) : Tuning.Player.WallJumpSpeed;
        a.Vx = wall == 0 ? a.Vx + dx * Tuning.Player.RunJumpBoost : -wall * wallSpeed;
        if (super)
            a.Vx = a.DodgeDirX * SpeedPerTick(Tuning.Player.SuperJumpHorizontalSpeedPixelsPerSecond);
        if (wall == 0 && !wing && a.Coyote > 0 && a.LiftTicks > 0)
        {
            int maxLiftX = SpeedPerTick(Tuning.Player.MaxLiftBoostXPixelsPerSecond);
            a.Vx += Math.Clamp(a.LiftVx, -maxLiftX, maxLiftX);
            a.Vy += Math.Clamp(a.LiftVy, -SpeedPerTick(Tuning.Player.MaxLiftBoostUpPixelsPerSecond), 0);
        }
        if (hyper)
        {
            a.Vx = a.Vx * Tuning.Player.HyperHorizontalSpeedPercent / 100;
            int direction = a.DodgeDirX;
            if (Math.Sign(incomingX) == direction)
            {
                int carried = Math.Min(Math.Abs(incomingX), SpeedPerTick(Tuning.Player.HyperCarryCapPixelsPerSecond));
                if (carried > a.Vx * direction)
                    a.Vx = carried * direction;
            }
            a.Vy = a.Vy * Tuning.Player.HyperVerticalSpeedPercent / 100;
            a.JumpSpeed = a.JumpSpeed * Tuning.Player.HyperVerticalSpeedPercent / 100;
        }
        a.LiftTicks = 0;
        if (wall != 0)
        {
            a.WallSlideTicks = 0;
            a.WallRetentionTicks = 0;
            a.DodgeDirX = a.DodgeDirY = 0;
        }
        a.WallForce = wall == 0 ? 0 : Tuning.Player.WallForceTicks;
        if (wing) a.WingUsed = 1;
        a.Coyote = a.JumpBuffer = 0;
        a.SlideTapJump = false;
        a.WallJumpCancelTicks = 0;
        Sounds |= WorldSound.Jump;
        ReportMovement(id, hyper ? MovementAction.SlideHop : action != MovementAction.None ? action :
            superWall ? MovementAction.DashWallJump : wall != 0 ? MovementAction.WallJump : MovementAction.Jump);
        ReportImpact(wall == 0 ? ImpactKind.Jump : ImpactKind.WallJump, id, a.X, a.Y, a.Vx, a.Vy, jumpPad: jumpPad);
    }
}
