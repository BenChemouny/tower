using System;

namespace Tower;

public sealed partial class CoopWorld
{
    private const CoopInput DodgeButtons = CoopInput.Dodge | CoopInput.DodgeAlt;
    private const CoopInput ShootButtons = CoopInput.Shoot | CoopInput.ShootAlt;
    private const int LiftMomentumTicks = 10;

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
        ref Actor a = ref Actors[id];
        CoopInput before = (CoopInput)a.Previous;
        CoopInput pressed = input & ~before;
        a.Previous = (int)input;
        a.Pressed = (int)pressed;
        bool jumpHeld = input.HasFlag(CoopInput.Jump);
        bool dodgeEdge = (pressed & DodgeButtons) != 0;
        int dx = Axis(input, CoopInput.Right, CoopInput.Left);
        int dy = Axis(input, CoopInput.Down, CoopInput.Up);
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
            a.Coyote = a.Dash > 0 ? Tuning.Player.DodgeCoyoteTicks : Tuning.Player.CoyoteTicks;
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
            else if (jumpCancel && (a.Slide == 0 || !MovementWorld.BlocksActor(a.Y, a.X, a.Y, false, ActorHeight)))
            {
                if (wall != 0)
                {
                    Jump(id, ref a, dx, wall, false);
                    a.Slide = a.Duck = 0;
                    jumpedDuringDodge = true;
                }
                else
                {
                    if (a.Slide != 0)
                        a.Vx = Math.Sign(a.Vx) * Math.Max(Math.Abs(a.Vx), Tuning.Player.SlideSpeed);
                    EndDodge(ref a, true);
                    Jump(id, ref a, dx, 0, false);
                    canceled = true;
                }
            }
        }
        if (dodgeEdge && !canceled && a.Dash == 0 && a.Cooldown == 0)
        {
            Sounds |= WorldSound.Dash;
            a.Aiming = 0;
            a.Dash = Tuning.Player.DodgeTicks;
            a.DashStarted = ActionTick;
            a.JumpHold = 0;
            a.Ledge = 0;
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
            a.Vx = dx * speed;
            a.Vy = dy * speed;
            if (ground)
                a.Coyote = Tuning.Player.DodgeCoyoteTicks;
            CatchPending(id);
        }
        else if (id < PlayerCapacity && a.Dash == 0 && (!canceled || miracle))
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

        if (a.Dash == 0)
        {
            a.Duck = (ground && dy > 0 && a.Aiming == 0) ||
                (a.Duck != 0 && MovementWorld.BlocksActor(a.Y, a.X, a.Y, false, ActorHeight)) ? 1 : 0;
            int ledge = wall != 0 && !ground && a.Vy >= 0 && a.Aiming == 0 &&
                !MovementWorld.BlocksActor(a.Y, a.X + wall * Scale, a.Y - 6 * Scale, false) ? wall : 0;
            a.Ledge = ledge;
            bool heldLedge = ledge != 0 && dx == ledge && a.JumpBuffer == 0;
            int run = id < PlayerCapacity ? 384 : SpeedPerTick(Tuning.Enemies.Archer.MovementSpeedPixelsPerSecond);
            int target = a.Aiming != 0 || a.Duck != 0 ? 0 : dx * run;
            if (a.WallForce == 0)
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
            if (heldLedge)
                a.Vx = 0;

            if (!jumpHeld)
                a.JumpHold = 0;
            if (a.Aiming == 0 && a.Duck == 0 && a.JumpBuffer > 0 && !dropping)
            {
                bool wing = a.Wings != 0 && a.WingUsed == 0 && a.Coyote == 0 && wall == 0;
                if (a.Coyote > 0 || wall != 0 || wing)
                {
                    Jump(id, ref a, dx, wall, wing);
                    if (ledge != 0 && dx == ledge)
                        a.Vx = 0;
                }
            }
            if (heldLedge)
                a.Vy = 0;
            else
            {
                int gravity = Tuning.Player.JumpGravity;
                if (a.JumpHold > 0)
                {
                    a.JumpHold--;
                    gravity = Tuning.Player.HeldJumpGravity;
                }
                int fallLimit = dy > 0 && a.Aiming == 0 ? Tuning.Player.FastFallSpeed : Tuning.Player.FallSpeed;
                if (dx == wall && wall != 0 && dy <= 0)
                    fallLimit = 170;
                a.Vy = a.Boost > 0 && a.Vy > fallLimit
                    ? Approach(a.Vy, fallLimit, gravity)
                    : Math.Min(fallLimit, a.Vy + gravity);
            }
        }

        MoveBody(id, a.Vx, true, false);
        int fall = a.Vy;
        MoveBody(id, fall, false, dropping);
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
        AgeJumpWindows(ref a, ground);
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
                a.LiftTicks = LiftMomentumTicks;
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
        a.Boost = Math.Max(0, a.Boost - 1);
        a.WallForce = Math.Max(0, a.WallForce - 1);
    }

    private int Wall(Actor a, int direction)
    {
        int first = direction != 0 ? direction : a.Facing;
        if (MovementWorld.BlocksActor(a.Y, a.X + first * Scale, a.Y, false)) return first;
        if (MovementWorld.BlocksActor(a.Y, a.X - first * Scale, a.Y, false)) return -first;
        return 0;
    }

    private void Jump(int id, ref Actor a, int dx, int wall, bool wing)
    {
        int jumpPad = !wing && a.Coyote > 0 && wall == 0 ? a.LastPad : 0;
        if (jumpPad > 0 && !HasJumpPad(jumpPad - 1))
            jumpPad = 0;
        a.JumpSpeed = wing ? Tuning.Player.WingJumpSpeed : jumpPad != 0 ? Tuning.Tiles.PadJumpSpeed : Tuning.Player.JumpSpeed;
        a.JumpHold = wing ? Tuning.Player.WingJumpHoldTicks : Tuning.Player.JumpHoldTicks;
        a.Vy = -a.JumpSpeed;
        a.Vx = wall == 0 ? a.Vx + dx * 100 : -wall * Tuning.Player.WallJumpSpeed;
        if (wall == 0 && !wing && a.Coyote > 0 && a.LiftTicks > 0)
        {
            a.Vx += a.LiftVx;
            a.Vy += a.LiftVy;
        }
        a.LiftTicks = 0;
        a.WallForce = wall == 0 ? 0 : Tuning.Player.WallForceTicks;
        if (wing) a.WingUsed = 1;
        a.Coyote = a.JumpBuffer = 0;
        Sounds |= WorldSound.Jump;
        ReportImpact(wall == 0 ? ImpactKind.Jump : ImpactKind.WallJump, id, a.X, a.Y, a.Vx, a.Vy, jumpPad: jumpPad);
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

    private void MoveBody(int id, int amount, bool horizontal, bool drop)
    {
        ref Actor a = ref Actors[id];
        bool destroysBullets = id < PlayerCapacity && a.Dash > 0;
        if (destroysBullets && horizontal)
            DestroyBulletsInDash(id);
        while (amount != 0)
        {
            int delta = Math.Clamp(amount, -Scale, Scale);
            int x = horizontal ? a.X + delta : a.X;
            int y = horizontal ? a.Y : a.Y + delta;
            if (MovementWorld.BlocksActor(a.Y, x, y, drop, BodyHeight(id, a)))
            {
                if (horizontal)
                    a.Vx = 0;
                else
                {
                    if (delta > 0)
                        TouchFallingPlatform(id, a, y);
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
                    a.Vy = -420;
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
