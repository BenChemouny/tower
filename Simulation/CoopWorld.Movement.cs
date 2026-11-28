using System;

namespace Tower;

public sealed partial class CoopWorld
{
    private const CoopInput DodgeButtons = CoopInput.Dodge | CoopInput.DodgeAlt;
    private const CoopInput ShootButtons = CoopInput.Shoot | CoopInput.ShootAlt;
    private int LedgeHangDepth => Tuning.Player.LedgeHangDepthPixels * Scale;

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

    private void MoveActor(int id, CoopInput input)
    {
        if (!Ready(id))
            return;
        bool player = id < PlayerCapacity;
        ref Actor a = ref Actors[id];
        a.WallSlideDir = 0;
        CoopInput before = (CoopInput)a.Previous;
        CoopInput pressed = input & ~before;
        a.Previous = (int)input;
        a.Pressed = (int)pressed;
        bool jumpHeld = input.HasFlag(CoopInput.Jump);
        bool dodgeEdge = (pressed & DodgeButtons) != 0;
        int dx = Axis(input, CoopInput.Right, CoopInput.Left);
        int dy = Axis(input, CoopInput.Down, CoopInput.Up);
        bool restoredWallSpeed = RestoreWallSpeed(id, ref a, dx);
        bool dropping = dy > 0 && jumpHeld && a.Aiming == 0 &&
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
            for (int i = 0; i < Arena.Wings.Length; i++)
                if (HasFeather(i) && BodyOverlaps(a.X, a.Y, Arena.Wings[i].Bounds, height, BodyWidth(id) * Scale / 2))
                {
                    collectedWings[i / 32] |= 1 << (i % 32);
                    a.Wings = 1;
                    Sounds |= WorldSound.PowerUp;
                    break;
                }

        a.Cooldown = Math.Max(0, a.Cooldown - 1);
        if (player && dodgeEdge && a.Dash == 0 && a.Cooldown > 0)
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
        bool canceled = miracle;
        bool jumpedDuringDodge = false;
        if (a.Dash > 0 && ActionTick != a.DashStarted)
        {
            if (dodgeEdge)
            {
                int multiplier = a.Slide != 0 ? Tuning.Player.SlideTapBoostPercent : Tuning.Player.TapBoostPercent;
                a.Vx = a.Vx * multiplier / 100;
                a.Vy = a.Vy * multiplier / 100;
                EndDodge(ref a, true);
                canceled = true;
            }
            else if (jumpCancel && (a.Duck == 0 || !MovementWorld.BlocksActor(a.Y, a.X, a.Y, false, ActorHeight)))
            {
                if (wall != 0)
                {
                    bool superWall = player && a.DodgeDirX == 0 && a.DodgeDirY < 0 &&
                        ActionTick - a.DashStarted < Tuning.Player.DodgeTicks;
                    Jump(id, ref a, dx, wall, false, superWall: superWall);
                    a.Slide = a.Duck = 0;
                    jumpedDuringDodge = true;
                }
                else
                {
                    if (player && !dropping && a.DodgeDirX != 0 && a.DodgeDirY == 0 &&
                        ActionTick - a.DashStarted < Tuning.Player.DodgeTicks &&
                        (a.LastPad == 0 || !HasJumpPad(a.LastPad - 1)))
                    {
                        Jump(id, ref a, dx, 0, false, super: true);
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
        if ((dodgeEdge || a.DodgeBuffer > 0) && !canceled && a.Dash == 0 && a.Cooldown == 0)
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
            if (!player || (long)a.Vx * dx <= speed)
                a.Vx = dodgeVx;
            a.Vy = dy * speed;
            (a.DodgeDirX, a.DodgeDirY) = (dx, dy);
            a.WallRetentionTicks = 0;
            if (ground && dy >= 0)
                a.Coyote = Tuning.Player.DodgeCoyoteTicks;
            CatchPending(id);
        }
        else if (player && a.Dash == 0 && (!canceled || miracle))
            UpdateShot(id, ref a, input, before, dx, dy);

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

        if (a.Dash == 0 && a.Ledge != 0)
        {
            int ledge = a.Ledge;
            bool attached = !ground && a.Aiming == 0 && a.Vx == 0 && a.Vy == 0 && CanHangAt(id, a.Y, ledge);
            if (attached && dx == ledge && dy <= 0)
            {
                if (a.JumpBuffer == 0)
                {
                    AgeJumpWindows(ref a, ground);
                    return;
                }

                int lipY = a.Y - LedgeHangDepth;
                int support = FindMovingLedge(id, ledge, lipY + Scale, 2 * Scale);
                Jump(id, ref a, 0, 0, false);
                a.LedgeJumpDir = ledge;
                a.LedgeJumpSupport = support + 1;
            }
            else if (attached)
            {
                a.LedgeGraceDir = ledge;
                // The release tick ages the timer before the first full grace tick.
                a.LedgeGraceTicks = Tuning.Player.LedgeJumpGraceTicks + 1;
            }
            a.Ledge = 0;
        }

        if (a.Dash == 0)
        {
            if (!jumpedDuringDodge)
                a.Duck = (ground && dy > 0 && a.Aiming == 0) ||
                    (a.Duck != 0 && MovementWorld.BlocksActor(a.Y, a.X, a.Y, false, ActorHeight)) ? 1 : 0;
            int run = player ? SpeedPerTick(Tuning.Player.RunSpeedPixelsPerSecond) : SpeedPerTick(Tuning.Enemies.Archer.MovementSpeedPixelsPerSecond);
            int target = a.Aiming != 0 || a.Duck != 0 ? 0 : dx * run;
            if (a.WallForce == 0 && !restoredWallSpeed && !jumpedDuringDodge && a.LedgeJumpDir == 0)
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

        // Clear the lip before applying the inward motion of a ledge jump.
        if (a.LedgeJumpDir == 0)
        {
            bool stepUp = a.Dash == 0 && a.Vy < 0 && a.Duck == 0 && a.WallForce == 0 &&
                dx != 0 && dx == Math.Sign(a.Vx);
            MoveBody(id, a.Vx, true, false, stepUp);
        }
        int fall = a.Vy;
        MoveBody(id, fall, false, dropping);
        if (a.LedgeJumpDir != 0)
        {
            int direction = a.LedgeJumpDir;
            int insideX = a.X + direction * Scale;
            if (!MovementWorld.BlocksActor(a.Y, insideX, a.Y, true, ActorHeight) && !BodyAt(id, insideX, a.Y))
            {
                a.LedgeJumpDir = 0;
                a.Vx = direction * SpeedPerTick(Tuning.Player.LedgeJumpInwardSpeedPixelsPerSecond);
                MoveBody(id, a.Vx, true, false);
            }
            else if (a.Vy >= 0)
                a.LedgeJumpDir = 0;
        }
        if (a.LedgeJumpSupport != 0 &&
            (fall < 0 && a.Vy == 0 || a.Vy >= 0 && a.Y > Tiles[a.LedgeJumpSupport - 1].Y))
            a.LedgeJumpSupport = 0;
        if (a.Dash > 0)
        {
            a.Vx = a.Vx * Tuning.Player.DodgeSpeedRetentionPercent / 100;
            a.Vy = a.Vy * Tuning.Player.DodgeSpeedRetentionPercent / 100;
        }
        if (fall >= Scale && a.Vy == 0)
            ReportImpact(ImpactKind.Land, id, a.X, a.Y, a.Vx, fall);
        if (fall > 0 && a.Vy == 0 && a.Aiming == 0 && a.Dash == 0 && a.Duck == 0 && a.JumpBuffer > 0)
        {
            a.Coyote = Tuning.Player.CoyoteTicks;
            a.LastPad = FindJumpPad(a);
            RefreshLiftMomentum(ref a, BodyWidth(id), true);
            Jump(id, ref a, dx, 0, false);
        }
        if (player && a.Dash == 0 && a.Duck == 0 && !ground && a.Vy >= 0 &&
            a.Aiming == 0 && dx != 0 && dy <= 0)
            TryHangLedge(id, dx);
        AgeJumpWindows(ref a, ground);
    }

    private bool CanHangAt(int id, int hangY, int direction)
    {
        var a = Actors[id];
        int lipY = hangY - LedgeHangDepth;
        int insideX = a.X + direction * Tuning.Player.LedgeSideProbePixels * Scale;
        return MovementWorld.BlocksActor(hangY, insideX, hangY, true, ActorHeight) &&
            !MovementWorld.BlocksActor(lipY, insideX, lipY, true, ActorHeight) &&
            !MovementWorld.BlocksActor(hangY, a.X, hangY, true, ActorHeight) &&
            !MovementWorld.BlocksActor(hangY, a.X, hangY + Tuning.Player.LedgeFloorClearancePixels * Scale, false, ActorHeight) &&
            !BodyAt(id, a.X, hangY) && !BodyAt(id, insideX, lipY);
    }

    private void TryHangLedge(int id, int direction)
    {
        ref Actor a = ref Actors[id];
        if (!MovementWorld.BlocksActor(a.Y, a.X + direction * Tuning.Player.LedgeSideProbePixels * Scale, a.Y, true, ActorHeight) ||
            MovementWorld.BlocksActor(a.Y, a.X, a.Y + Scale, false, ActorHeight) ||
            BodyAt(id, a.X, a.Y + Scale))
            return;

        int support = FindMovingLedge(id, direction, a.Y, Tuning.Player.LedgeSearchHeightPixels * Scale);
        if (support >= 0 && TrySnapToLedge(id, direction, Tiles[support].Y + LedgeHangDepth))
            return;

        for (int offset = 0; offset <= Tuning.Player.LedgeSearchHeightPixels; offset++)
        {
            int hangY = (a.Y / Scale - offset) * Scale + LedgeHangDepth;
            if (TrySnapToLedge(id, direction, hangY))
                return;
        }
    }

    private bool TrySnapToLedge(int id, int direction, int hangY)
    {
        if (!CanHangAt(id, hangY, direction))
            return false;

        ref Actor a = ref Actors[id];
        int y = a.Y;
        while (y != hangY)
        {
            int nextY = y + Math.Clamp(hangY - y, -Scale, Scale);
            if (MovementWorld.BlocksActor(y, a.X, nextY, false, ActorHeight) || BodyAt(id, a.X, nextY))
                return false;
            y = nextY;
        }

        // Find the closest clear fixed-point position beside the lip.
        int clear = 0;
        int blocked = Tuning.Player.LedgeSideProbePixels * Scale;
        while (clear + 1 < blocked)
        {
            int middle = (clear + blocked) / 2;
            int probeX = a.X + direction * middle;
            if (MovementWorld.BlocksActor(y, probeX, y, true, ActorHeight) || BodyAt(id, probeX, y))
                blocked = middle;
            else
                clear = middle;
        }
        int x = a.X + direction * clear;
        if (x < 0 || x >= Width * Scale || y < 0 || y >= Height * Scale)
            Stats.Wraps++;
        a.X = Wrap(x, Width * Scale);
        a.Y = Wrap(y, Height * Scale);
        a.Vx = a.Vy = a.Coyote = a.LastPad = a.LiftTicks = a.WallRetentionTicks = 0;
        a.LedgeGraceTicks = a.LedgeJumpDir = a.LedgeJumpSupport = 0;
        a.Facing = a.Ledge = direction;
        return true;
    }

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

    private void Jump(int id, ref Actor a, int dx, int wall, bool wing, bool super = false, bool superWall = false)
    {
        a.LedgeGraceTicks = a.LedgeJumpDir = a.LedgeJumpSupport = 0;
        bool hyper = super && a.Duck != 0;
        int incomingX = a.Vx;
        if (super)
        {
            EndDodge(ref a, true);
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
        Sounds |= WorldSound.Jump;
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

    private void EndDodge(ref Actor a, bool preserve)
    {
        a.Dash = a.Slide = 0;
        a.Cooldown = Tuning.Player.DodgeCooldownTicks;
        if (preserve)
            a.Boost = Tuning.Player.BoostTicks;
        else
            a.Vx = a.Vy = 0;
    }

    private void UpdateShot(int id, ref Actor a, CoopInput input, CoopInput before, int dx, int dy)
    {
        if (dx != 0 || dy != 0 || a.Aiming == 0)
        {
            a.AimX = dx == 0 && dy == 0 ? a.Facing : dx;
            a.AimY = dy;
        }
        int released = a.Aiming & ~(int)input;
        if ((released & (int)CoopInput.Shoot) != 0 && a.Ammo > 0 && Fire(id, a.AimX, a.AimY))
            a.Ammo--;
        if ((released & (int)CoopInput.ShootAlt) != 0 && a.Ammo > 0 && Fire(id, a.AimX, a.AimY))
            a.Ammo--;
        a.Aiming = a.Ammo > 0 ? (a.Aiming & (int)input) | (int)(input & ~before & ShootButtons) : 0;
    }

    private void MoveBody(int id, int amount, bool horizontal, bool drop, bool stepUp = false)
    {
        ref Actor a = ref Actors[id];
        bool player = id < PlayerCapacity;
        bool destroysBullets = player && a.Dash > 0;
        if (destroysBullets && horizontal)
            DestroyBulletsInDash(id);
        while (amount != 0)
        {
            int delta = Math.Clamp(amount, -Scale, Scale);
            int x = horizontal ? a.X + delta : a.X;
            int y = horizontal ? a.Y : a.Y + delta;
            if (MovementWorld.BlocksActor(a.Y, x, y, drop, BodyHeight(id, a)) &&
                !(player && TryCorrectCorner(id, horizontal, delta, stepUp, ref x, ref y)))
            {
                if (horizontal)
                {
                    if (player && a.Dash == 0 && a.WallRetentionTicks == 0)
                    {
                        a.WallRetainedVx = a.Vx;
                        a.WallRetentionTicks = Tuning.Player.WallRetentionTicks;
                    }
                    a.Vx = 0;
                }
                else
                {
                    if (delta > 0)
                    {
                        TouchFallingPlatform(id, a, y);
                        if (player && a.Dash > 0 && a.DodgeDirY > 0 && a.DodgeDirX != 0 && a.Vx != 0)
                        {
                            a.DodgeDirY = 0;
                            a.Slide = a.Duck = 1;
                            a.Vx = a.Vx * Tuning.Player.DodgeLandingSlideBoostPercent / 100;
                            a.Coyote = Tuning.Player.DodgeCoyoteTicks;
                            a.LastPad = FindJumpPad(a);
                            RefreshLiftMomentum(ref a, BodyWidth(id), true);
                        }
                    }
                    a.Vy = 0;
                    if (delta < 0)
                        a.JumpHold = 0;
                }
                break;
            }
            if (BodyAt(id, x, y))
            {
                if (horizontal)
                    a.Vx = 0;
                else if (delta > 0 && Stomp(id, x, y))
                    a.Vy = -Tuning.Player.StompBounceSpeed;
                else
                {
                    a.Vy = 0;
                    if (delta < 0)
                        a.JumpHold = 0;
                }
                break;
            }
            if (x < 0 || x >= Width * Scale || y < 0 || y >= Height * Scale)
                Stats.Wraps++;
            a.X = Wrap(x, Width * Scale);
            a.Y = Wrap(y, Height * Scale);
            if (destroysBullets)
                DestroyBulletsInDash(id);
            amount -= delta;
        }
    }

    private bool TryCorrectCorner(int id, bool horizontal, int delta, bool stepUp, ref int x, ref int y)
    {
        ref Actor a = ref Actors[id];
        bool dodging = a.Dash > 0;
        bool upwardDiagonal = dodging && a.DodgeDirX != 0 && a.DodgeDirY < 0 && a.Vy < 0;
        bool flatDodge = dodging && a.DodgeDirY == 0 && a.Vy == 0;
        if (horizontal ? !flatDodge && !upwardDiagonal && !stepUp : delta >= 0)
            return false;

        int xDirection = Math.Sign(a.Vx);
        int limit = horizontal
            ? stepUp ? Tuning.Player.JumpStepUpPixels : Tuning.Player.DodgeCornerCorrectionPixels
            : Tuning.Player.CeilingCornerCorrectionPixels;
        if (!horizontal && dodging && a.DodgeDirY < 0 && xDirection == 0)
            limit = Tuning.Player.UpwardDodgeCeilingCornerCorrectionPixels;
        // Search nearest first, with a stable preference for down on a dodge
        // and left on a vertical ascent when both offsets are equally short.
        int firstSide = horizontal ? flatDodge ? 1 : -1 : xDirection == 0 ? -1 : xDirection;
        int lastSide = horizontal ? -1 : xDirection == 0 ? -firstSide : firstSide;
        int height = BodyHeight(id, a);
        for (int distance = 1; distance <= limit; distance++)
        {
            for (int side = firstSide; ; side = -side)
            {
                int offset = side * distance * Scale;
                int shiftedX = horizontal ? a.X : a.X + offset;
                int shiftedY = horizontal ? a.Y + offset : a.Y;
                int nextX = horizontal ? shiftedX + delta : shiftedX;
                int nextY = horizontal ? shiftedY : shiftedY + delta;
                if (!MovementWorld.BlocksActor(shiftedY, nextX, nextY, false, height) &&
                    !BodyAt(id, nextX, nextY) &&
                    CanShiftAroundCorner(id, horizontal, side, distance, height))
                {
                    x = nextX;
                    y = nextY;
                    return true;
                }
                if (side == lastSide)
                    break;
            }
        }
        return false;
    }

    private bool CanShiftAroundCorner(int id, bool horizontal, int side, int distance, int height)
    {
        var actor = Actors[id];
        int x = actor.X, y = actor.Y;
        for (int step = 0; step < distance; step++)
        {
            int nextX = horizontal ? x : x + side * Scale;
            int nextY = horizontal ? y + side * Scale : y;
            if (MovementWorld.BlocksActor(y, nextX, nextY, false, height) || BodyAt(id, nextX, nextY))
                return false;
            (x, y) = (nextX, nextY);
        }
        return true;
    }

    private bool BodyAt(int id, int x, int y)
    {
        // Allies can pass each other so they cannot block a co-op route.
        int first = id < PlayerCapacity ? PlayerCapacity : 0;
        int end = id < PlayerCapacity ? Actors.Length : PlayerCount;
        for (int i = first; i < end; i++)
        {
            Actor body = Actors[i];
            int width = (BodyWidth(id) + BodyWidth(i)) * Scale / 2;
            int dy = Difference(y, body.Y, Height);
            if (IsTangible(i) && Math.Abs(Difference(x, body.X, Width)) < width &&
                dy > -BodyHeight(id, Actors[id]) * Scale && dy < BodyHeight(i, body) * Scale)
                return true;
        }
        return false;
    }

    private bool Stomp(int id, int x, int y)
    {
        int first = id < PlayerCapacity ? PlayerCapacity : 0;
        int end = id < PlayerCapacity ? Actors.Length : PlayerCount;
        for (int enemy = first; enemy < end; enemy++)
        {
            ref Actor target = ref Actors[enemy];
            if (!IsTangible(enemy) || Math.Abs(Difference(x, target.X, Width)) >= (BodyWidth(id) + BodyWidth(enemy)) * Scale / 2)
                continue;
            int bottomToTop = Difference(Actors[id].Y, target.Y - BodyHeight(enemy, target) * Scale, Height);
            if (bottomToTop >= 0 && y - Actors[id].Y > bottomToTop)
            {
                Hurt(enemy, 0, Scale, id);
                Stats.Stomps++;
                return true;
            }
        }
        return false;
    }
}
