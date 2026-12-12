using System;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private void StartDodge(int id, ref Actor a, bool ground, ref int dx, ref int dy)
    {
        a.DodgeBuffer = 0;
        a.SlideTapJump = false;
        a.WallJumpCancelTicks = 0;
        if (id < PlayerCapacity && Tuning.DashCancelShots)
        {
            ClearDashShot(ref a);
            a.DashAimButtons = (CoopInput)a.Aiming;
            if (UsesChakram(id)) a.DashAimButtons &= ~CoopInput.Shoot;
        }
        a.Aiming = 0;
        a.Dash = Tuning.Player.DodgeTicks;
        a.DashStarted = ActionTick;
        a.JumpHold = 0;
        a.Ledge = 0;
        a.LedgeGraceTicks = a.LedgeJumpDir = a.LedgeJumpSupport = 0;
        bool slide = ground && dy > 0;
        a.Slide = slide ? 1 : 0;
        ReportMovement(id, slide ? MovementAction.Slide : MovementAction.Dodge);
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
        ReportDodgeStart(id, a);
        CatchPending(id);
    }

    private void TapCancelDodge(int id, ref Actor a)
    {
        bool sliding = a.Slide != 0;
        int multiplier = sliding ? Tuning.Player.SlideTapBoostPercent : Tuning.Player.TapBoostPercent;
        a.Vx = a.Vx * multiplier / 100;
        a.Vy = a.Vy * multiplier / 100;
        EndDodge(ref a, true);
        if (id < PlayerCapacity && Tuning.SlideJumpPriority)
            a.SlideTapJump = sliding || a.DodgeDirX != 0 && a.DodgeDirY > 0;
        ReportMovement(id, sliding ? MovementAction.SlideTapCancel : MovementAction.TapCancel);
    }

    private void ReportMovement(int id, MovementAction action)
    {
        if (Solo && id == 0)
            SoloMovement = action;
    }

    private bool TryWallJumpCancel(int id, ref Actor a, bool dodgeEdge, bool ground)
    {
        if (a.WallJumpCancelTicks == 0)
            return false;
        if (ground || a.Vx == 0 || a.Vy >= 0)
        {
            a.WallJumpCancelTicks = 0;
            return false;
        }

        a.WallJumpCancelTicks--;
        if (!dodgeEdge)
            return false;

        // Use the speed of an early diagonal tap cancel, along the wall jump's launch direction.
        int speed = Tuning.Player.DodgeSpeed * 181 / 256;
        speed = speed * Tuning.Player.DodgeSpeedRetentionPercent / 100;
        speed = speed * Tuning.Player.TapBoostPercent / 100;
        a.Vx = Math.Sign(a.Vx) * Math.Max(Math.Abs(a.Vx), speed);
        a.Vy = Math.Min(a.Vy, -speed);
        a.WallJumpCancelTicks = a.DodgeBuffer = 0;
        a.Boost = Tuning.Player.BoostTicks;
        ReportDodgeStart(id, a);
        ReportMovement(id, MovementAction.WallJumpCancel);
        return true;
    }

    private void ReportDodgeStart(int id, Actor a)
    {
        Sounds |= WorldSound.Dash;
        ReportImpact(ImpactKind.DodgeStart, id, a.X, a.Y, a.Vx, a.Vy);
    }

    private void EndDodge(ref Actor a, bool preserve, bool keepShot = false)
    {
        a.Dash = a.Slide = 0;
        a.WallJumpCancelTicks = 0;
        a.Cooldown = Tuning.Player.DodgeCooldownTicks;
        if (Tuning.DashCancelShots && !keepShot)
            ClearDashShot(ref a);
        if (preserve)
            a.Boost = Tuning.Player.BoostTicks;
        else
            a.Vx = a.Vy = 0;
    }

    // These decisions last only until the end of MoveActor. A jump can leave
    // the dodge active under legacy rules, so Jumped and Canceled are distinct.
    private readonly record struct DodgeResult(bool Canceled, bool Jumped = false, bool ResolveOnLanding = false);

    private DodgeResult ResolveDodgeInput(int id, ref Actor a, int dx, int wall, bool ground, bool dropping,
        bool dodgeEdge, bool jumpCancel)
    {
        if (a.Dash <= 0 || ActionTick == a.DashStarted)
            return default;

        bool player = id < PlayerCapacity;
        bool canDodgeJump = jumpCancel && (a.Duck == 0 ||
            !MovementWorld.BlocksActor(a.Y, a.X, a.Y, false, ActorHeight));
        bool movingDodge = ActionTick - a.DashStarted < Tuning.Player.DodgeTicks;
        bool wallJumpChord = player && dodgeEdge && canDodgeJump && wall != 0 && movingDodge &&
            Tuning.DodgeJumpPriority && Tuning.WallJumpTapBoost && Tuning.WallJumpCancelsDash;
        bool preferSlideJump = player && Tuning.SlideJumpPriority && a.Slide != 0 &&
            canDodgeJump && wall == 0 && CanDashJump(a, dropping);
        if (dodgeEdge && !preferSlideJump && !wallJumpChord)
        {
            // Let terrain contact decide whether a buffered chord belongs to a slide or to an air cancel.
            bool resolveCancelOnLanding = player && Tuning.SlideJumpPriority && !dropping &&
                a.JumpBuffer > 0 && a.Slide == 0 && a.DodgeDirY > 0 && a.DodgeDirX != 0 && a.Vy > 0;
            if (!resolveCancelOnLanding)
                TapCancelDodge(id, ref a);
            return new(Canceled: true, ResolveOnLanding: resolveCancelOnLanding);
        }
        if (!canDodgeJump)
            return default;

        if (wall != 0)
        {
            bool superWall = player && a.DodgeDirX == 0 && a.DodgeDirY < 0 && movingDodge;
            Jump(id, ref a, dx, wall, false, superWall: superWall);
            bool cancelsDash = player && Tuning.WallJumpCancelsDash;
            if (cancelsDash)
            {
                EndDodge(ref a, true);
                if (movingDodge && Tuning.WallJumpTapBoost)
                    a.WallJumpCancelTicks = WallJumpCancelWindow;
                if (wallJumpChord)
                    TryWallJumpCancel(id, ref a, dodgeEdge: true, ground: false);
            }
            a.Slide = a.Duck = 0;
            return new(Canceled: cancelsDash, Jumped: true);
        }

        if (player && CanDashJump(a, dropping))
        {
            Jump(id, ref a, dx, 0, false, super: true,
                action: ground ? MovementAction.DashJump : MovementAction.StoredJump);
            return new(Canceled: true, Jumped: true);
        }

        if (a.Slide != 0)
            a.Vx = Math.Sign(a.Vx) * Math.Max(Math.Abs(a.Vx), Tuning.Player.SlideSpeed);
        EndDodge(ref a, true);
        Jump(id, ref a, dx, 0, false);
        return new(Canceled: true);
    }

    private void ResolveLandingCancel(int id, ref Actor a, int dx, bool dropping)
    {
        if (a.Slide != 0 && CanDashJump(a, dropping) && Wall(a, dx) == 0 &&
            !MovementWorld.BlocksActor(a.Y, a.X, a.Y, false, ActorHeight))
            Jump(id, ref a, dx, 0, false, super: true);
        else
            TapCancelDodge(id, ref a);
    }
}
