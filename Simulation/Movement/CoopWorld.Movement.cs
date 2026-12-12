using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    internal const CoopInput DodgeButtons = CoopInput.Dodge | CoopInput.DodgeAlt | CoopInput.DodgeLeftTrigger |
        CoopInput.DodgeRightTrigger | CoopInput.DodgeFace | CoopInput.DodgeRightShift;
    internal const int WallJumpCancelWindow = 4;
    private static int Axis(CoopInput input, CoopInput positive, CoopInput negative) =>
        (input.HasFlag(positive) ? 1 : 0) - (input.HasFlag(negative) ? 1 : 0);

    private bool OnOneWay(Actor a)
    {
        foreach (var platform in Arena.OneWays)
            if (Math.Abs(a.Y - platform.Top * Scale) <= Scale &&
                OverlapsTileWidth(a.X, platform.X * Scale, HalfActor, platform.Width * Scale))
                return true;
        return false;
    }

    private int FindJumpPad(Actor a)
    {
        for (int i = 0; i < Arena.JumpPads.Length; i++)
        {
            var pad = Arena.JumpPads[i].Bounds;
            if (HasJumpPad(i) && a.Y >= pad.Top * Scale && a.Y <= pad.Bottom * Scale &&
                a.X >= pad.Left * Scale && a.X < pad.Right * Scale)
                return i + 1;
        }
        return 0;
    }

    private void MoveActor(int id, CoopInput input, bool seeking)
    {
        if (!Ready(id))
            return;
        bool player = id < PlayerCapacity;
        ref Actor a = ref actors[id];
        a.WallSlideDir = 0;
        CoopInput before = (CoopInput)a.Previous;
        CoopInput pressed = input & ~before;
        a.Previous = (int)input;
        a.Pressed = (int)pressed;
        bool jumpHeld = input.HasFlag(CoopInput.Jump);
        bool dodgeEdge = (pressed & DodgeButtons) != 0;
        int dx = Axis(input, CoopInput.Right, CoopInput.Left);
        int dy = Axis(input, CoopInput.Down, CoopInput.Up);
        bool legacyGuard = Tuning.LegacyPlantedGuard && UsesPeltast(id);
        if (legacyGuard) AimLegacyPeltast(id, ref a, input, dx, dy, seeking);
        bool dashShots = player && !ChakramOnly(id) && !legacyGuard && Tuning.DashCancelShots;
        if (dashShots)
        {
            AgeDashShot(ref a);
            if (a.Dash > 0 || a.CatchStop > 0 || a.FollowupShotTicks > 0)
                BufferDashShot(ref a, input, UsesChakram(id) ? pressed & ~CoopInput.Shoot : pressed, dx, dy);
        }
        bool restoredWallSpeed = RestoreWallSpeed(id, ref a, dx);
        a.Cooldown = Math.Max(0, a.Cooldown - 1);
        if (a.SlideTapJump && (a.Cooldown == 0 || a.Boost == 0 ||
            Tuning.Player.DodgeCooldownTicks - a.Cooldown > Tuning.Player.JumpBufferTicks))
            a.SlideTapJump = false;
        bool dropping = dy > 0 && jumpHeld && a.Aiming == 0 &&
            (!player || !Tuning.DodgeJumpPriority || a.Slide == 0 && !a.SlideTapJump) &&
            OnOneWay(a);
        int height = BodyHeight(id, a);
        bool ground = a.Vy >= 0 && (MovementWorld.BlocksActor(a.Y, a.X, a.Y + Scale, dropping, height) ||
            BodyAt(id, a.X, a.Y + Scale));
        a.LiftTicks = Math.Max(0, a.LiftTicks - 1);
        if (a.Vy >= 0)
            RefreshLiftMomentum(ref a, BodyWidth(id), ground);
        int wall = Wall(a, dx);
        if (ground)
        {
            if (a.Vy == 0)
                a.LedgeJumpSupport = 0;
            a.WallSlideTicks = 0;
            a.LedgeGraceTicks = 0;
            a.Coyote = a.Dash > 0 && a.DodgeDirY >= 0 ? Tuning.Player.DodgeCoyoteTicks : Tuning.Player.CoyoteTicks;
            a.LastPad = FindJumpPad(a);
            a.WingUsed = 0;
        }
        if (a.Wings == 0)
            for (int i = 0; i < Arena.Feathers.Length; i++)
                if (HasFeather(i) && BodyOverlaps(a.X, a.Y, Arena.Feathers[i].Bounds, height, BodyWidth(id) * Scale / 2))
                {
                    Collect(i);
                    a.Wings = 1;
                    Sounds |= WorldSound.PowerUp;
                    break;
                }

        if (player && a.Shield == 0)
            for (int i = 0; i < Arena.Barriers.Length; i++)
                if (HasBarrier(i) && BodyOverlaps(a.X, a.Y, Arena.Barriers[i].Bounds, height, BodyWidth(id) * Scale / 2))
                {
                    Collect(Arena.Feathers.Length + i);
                    a.Shield = 1;
                    Sounds |= WorldSound.PowerUp;
                    break;
                }

        if (legacyGuard && a.Aiming != 0)
        {
            MoveLegacyPlantedGuard(id, ref a, ground);
            return;
        }

        bool wallJumpBoosted = player && TryWallJumpCancel(id, ref a, dodgeEdge, ground);
        if (player && dodgeEdge && !wallJumpBoosted && a.Dash == 0 && a.Cooldown > 0)
            a.DodgeBuffer = Tuning.Player.DodgeBufferTicks + 1;
        if ((pressed & CoopInput.Jump) != 0)
            a.JumpBuffer = Tuning.Player.JumpBufferTicks + 1;

        bool jumpCancel = a.JumpBuffer > 0 && (a.Coyote > 0 || wall != 0);
        bool miracle = a.CatchStop > 0 && (dodgeEdge || jumpCancel);
        if (a.CatchStop > 0)
        {
            a.CatchStop--;
            if (!miracle)
            {
                AgeJumpWindows(ref a, ground);
                return;
            }
            a.CatchStop = 0;
            a.MiracleTick = ActionTick;
            Sounds |= WorldSound.Miracle;
            a.Vx = a.CatchVx * Tuning.Player.MiracleBoostPercent / 100;
            a.Vy = a.CatchVy * Tuning.Player.MiracleBoostPercent / 100;
            a.Boost = Tuning.Player.BoostTicks;
            if (jumpCancel)
                Jump(id, ref a, dx, wall, false);
        }

        if (dx != 0 && a.Aiming == 0 && a.Dash == 0)
            a.Facing = dx;
        bool canceled = miracle || wallJumpBoosted;
        bool jumpedDuringDodge = false;
        bool resolveCancelOnLanding = false;
        if (a.Dash > 0 && ActionTick != a.DashStarted)
        {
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
                resolveCancelOnLanding = player && Tuning.SlideJumpPriority && !dropping &&
                    a.JumpBuffer > 0 && a.Slide == 0 && a.DodgeDirY > 0 && a.DodgeDirX != 0 && a.Vy > 0;
                if (!resolveCancelOnLanding)
                    TapCancelDodge(id, ref a);
                canceled = true;
            }
            else if (canDodgeJump)
            {
                if (wall != 0)
                {
                    bool superWall = player && a.DodgeDirX == 0 && a.DodgeDirY < 0 && movingDodge;
                    Jump(id, ref a, dx, wall, false, superWall: superWall);
                    if (player && Tuning.WallJumpCancelsDash)
                    {
                        EndDodge(ref a, true);
                        if (movingDodge && Tuning.WallJumpTapBoost)
                            a.WallJumpCancelTicks = WallJumpCancelWindow;
                        if (wallJumpChord)
                            wallJumpBoosted = TryWallJumpCancel(id, ref a, dodgeEdge: true, ground: false);
                        canceled = true;
                    }
                    a.Slide = a.Duck = 0;
                    jumpedDuringDodge = true;
                }
                else
                {
                    if (player && CanDashJump(a, dropping))
                    {
                        Jump(id, ref a, dx, 0, false, super: true,
                            action: ground ? MovementAction.DashJump : MovementAction.StoredJump);
                        jumpedDuringDodge = true;
                    }
                    else
                    {
                        if (a.Slide != 0)
                            a.Vx = Math.Sign(a.Vx) * Math.Max(Math.Abs(a.Vx), Tuning.Player.SlideSpeed);
                        EndDodge(ref a, true);
                        Jump(id, ref a, dx, 0, false);
                    }
                    canceled = true;
                }
            }
        }
        bool dashShotCanceled = false;
        if ((dodgeEdge || a.DodgeBuffer > 0) && !canceled && a.Dash == 0 && a.Cooldown == 0)
        {
            int shotX = dx, shotY = dy;
            StartDodge(id, ref a, ground, ref dx, ref dy);
            if (dashShots)
                BufferDashShot(ref a, input, UsesChakram(id) ? pressed & ~CoopInput.Shoot : pressed, shotX, shotY);
        }
        else if (dashShots && a.Dash > 0 && !canceled && !jumpedDuringDodge &&
            ActionTick - a.DashStarted >= Math.Min(DashShotStartupTicks, Tuning.Player.DodgeTicks - 1) &&
            ActionTick - a.DashStarted < Tuning.Player.DodgeTicks && TryDashShot(id, ref a, seeking))
        {
            EndDodge(ref a, true);
            dashShotCanceled = true;
        }
        else if (dashShots && a.Dash == 0 && a.FollowupShotTicks > 0 && a.BufferedShotTicks > 0)
            TryDashShot(id, ref a, seeking);
        else if (player && !legacyGuard && a.Dash == 0 && (!canceled || miracle))
            UpdateShot(id, ref a, input, before, dx, dy, seeking);

        if (a.CatchStop > 0)
        {
            AgeJumpWindows(ref a, ground);
            return;
        }

        if (a.Dash > 0 && !canceled && !jumpedDuringDodge &&
            ActionTick - a.DashStarted >= Tuning.Player.DodgeTicks)
        {
            if ((input & DodgeButtons) == 0 ||
                ActionTick - a.DashStarted >= Tuning.Player.DodgeTicks + Tuning.Player.DodgeHoldTicks)
                EndDodge(ref a, false);
            else
                a.Vx = a.Vy = 0;
        }

        if (a.Dash == 0 && a.Ledge != 0 && HoldOrLeaveLedge(id, ref a, dx, dy, ground))
        {
            AgeJumpWindows(ref a, ground);
            return;
        }

        if (a.Dash == 0 && !dashShotCanceled)
        {
            bool crouchBlocked = a.Duck != 0 && MovementWorld.BlocksActor(a.Y, a.X, a.Y, false, ActorHeight);
            bool liftFromSlideTap = a.SlideTapJump && a.JumpBuffer > 0 && a.Coyote > 0 && !dropping && !crouchBlocked;
            if (!jumpedDuringDodge)
                a.Duck = (ground && dy > 0 && a.Aiming == 0 && !liftFromSlideTap) || crouchBlocked ? 1 : 0;
            int run = player ? SpeedPerTick(Tuning.Player.RunSpeedPixelsPerSecond) : SpeedPerTick(Tuning.Enemies.Archer.MovementSpeedPixelsPerSecond);
            int target = a.Aiming != 0 || a.Duck != 0 ? 0 : dx * run;
            if (a.WallForce == 0 && !restoredWallSpeed && !jumpedDuringDodge && !wallJumpBoosted && a.LedgeJumpDir == 0)
            {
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
            if (!jumpHeld && a.LedgeJumpDir == 0)
                a.JumpHold = 0;
            if (a.Aiming == 0 && a.Duck == 0 && a.JumpBuffer > 0 && !dropping)
            {
                int jumpWall = ground ? 0 : a.LedgeGraceTicks > 0 ? a.LedgeGraceDir : wall;
                bool wing = a.Wings != 0 && a.WingUsed == 0 && a.Coyote == 0 && jumpWall == 0;
                if (a.Coyote > 0 || jumpWall != 0 || wing)
                    Jump(id, ref a, dx, jumpWall, wing);
            }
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

        MoveActorBody(id, ref a, dx, dy, dropping, ground);
        if (a.WallJumpCancelTicks > 0 && (a.Vx == 0 || a.Vy >= 0))
            a.WallJumpCancelTicks = 0;
        if (resolveCancelOnLanding)
        {
            if (a.Slide != 0 && CanDashJump(a, dropping) && Wall(a, dx) == 0 &&
                !MovementWorld.BlocksActor(a.Y, a.X, a.Y, false, ActorHeight))
                Jump(id, ref a, dx, 0, false, super: true);
            else
                TapCancelDodge(id, ref a);
        }
        AgeJumpWindows(ref a, ground);
    }

    private bool CanDashJump(Actor a, bool dropping) => !dropping && a.DodgeDirX != 0 && a.DodgeDirY == 0 &&
        ActionTick - a.DashStarted < Tuning.Player.DodgeTicks && (a.LastPad == 0 || !HasJumpPad(a.LastPad - 1));

    private void RefreshLiftMomentum(ref Actor a, int width, bool ground)
    {
        var velocity = MovementWorld.GroundVelocity(a.X, a.Y, width);
        if (velocity is { } lift)
        {
            // Platforms move in whole-pixel steps. A zero-motion tick does not
            // erase the last nonzero motion.
            if (lift != (0, 0))
            {
                (a.LiftVx, a.LiftVy) = lift;
                a.LiftTicks = Tuning.Player.LiftMomentumTicks;
            }
        }
        else if (ground)
        {
            a.LiftTicks = 0;
        }
    }

    private static void AgeJumpWindows(ref Actor a, bool ground)
    {
        if (!ground) a.Coyote = Math.Max(0, a.Coyote - 1);
        a.JumpBuffer = Math.Max(0, a.JumpBuffer - 1);
        a.DodgeBuffer = Math.Max(0, a.DodgeBuffer - 1);
        a.Boost = Math.Max(0, a.Boost - 1);
        a.WallForce = Math.Max(0, a.WallForce - 1);
        a.LedgeGraceTicks = Math.Max(0, a.LedgeGraceTicks - 1);
    }

    private int Wall(Actor a, int direction)
    {
        int first = direction != 0 ? direction : a.Facing;
        if (MovementWorld.BlocksActor(a.Y, a.X + first * Tuning.Player.WallContactDistancePixels * Scale, a.Y, false)) return first;
        if (MovementWorld.BlocksActor(a.Y, a.X - first * Tuning.Player.WallContactDistancePixels * Scale, a.Y, false)) return -first;
        return 0;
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
        a.JumpSpeed = superWall ? SpeedPerTick(Tuning.Player.SuperWallJumpVerticalSpeedPixelsPerSecond) : super ? SpeedPerTick(Tuning.Player.SuperJumpVerticalSpeedPixelsPerSecond) :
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

    private bool RestoreWallSpeed(int id, ref Actor a, int moveX)
    {
        if (a.WallRetentionTicks == 0)
            return false;

        int direction = Math.Sign(a.WallRetainedVx);
        if (moveX == -direction || Math.Sign(a.Vx) == -direction || a.CatchStop > 0)
        {
            a.WallRetentionTicks = 0;
            return false;
        }

        int x = a.X + direction * Scale;
        a.WallRetentionTicks--;
        if (MovementWorld.BlocksActor(a.Y, x, a.Y, false, BodyHeight(id, a)) || BodyAt(id, x, a.Y))
            return false;

        a.Vx = a.WallRetainedVx;
        a.WallRetentionTicks = 0;
        return true;
    }
}
