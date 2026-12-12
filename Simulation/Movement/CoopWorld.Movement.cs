using System;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    internal const CoopInput DodgeButtons = CoopInput.Dodge | CoopInput.DodgeAlt | CoopInput.DodgeLeftTrigger |
        CoopInput.DodgeRightTrigger | CoopInput.DodgeFace | CoopInput.DodgeRightShift;
    internal const int WallJumpCancelWindow = 4;
    private static int Axis(CoopInput input, CoopInput positive, CoopInput negative) =>
        (input.HasFlag(positive) ? 1 : 0) - (input.HasFlag(negative) ? 1 : 0);

    // Preserve phase order and early exits. Ground and wall contact are sampled
    // before any jump or dodge changes velocity and before terrain moves.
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
        var (ground, wall, dropping) = CheckMovementContacts(id, ref a, dx, dy, jumpHeld);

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

        var dodge = ResolveDodgeInput(id, ref a, dx, wall, ground, dropping, dodgeEdge, jumpCancel);
        bool canceled = miracle || wallJumpBoosted || dodge.Canceled;
        bool dashShotCanceled = false;
        if ((dodgeEdge || a.DodgeBuffer > 0) && !canceled && a.Dash == 0 && a.Cooldown == 0)
        {
            int shotX = dx, shotY = dy;
            StartDodge(id, ref a, ground, ref dx, ref dy);
            if (dashShots)
                BufferDashShot(ref a, input, UsesChakram(id) ? pressed & ~CoopInput.Shoot : pressed, shotX, shotY);
        }
        else if (dashShots && a.Dash > 0 && !canceled && !dodge.Jumped &&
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

        if (a.Dash > 0 && !canceled && !dodge.Jumped &&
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
            if (!dodge.Jumped)
                UpdateCrouch(ref a, dy, ground, dropping);
            if (a.WallForce == 0 && !restoredWallSpeed && !dodge.Jumped && !wallJumpBoosted && a.LedgeJumpDir == 0)
                ApplyRunSpeed(ref a, dx, ground, player);
            if (!jumpHeld && a.LedgeJumpDir == 0)
                a.JumpHold = 0;
            if (a.Aiming == 0 && a.Duck == 0 && a.JumpBuffer > 0 && !dropping)
            {
                int jumpWall = ground ? 0 : a.LedgeGraceTicks > 0 ? a.LedgeGraceDir : wall;
                bool wing = a.Wings != 0 && a.WingUsed == 0 && a.Coyote == 0 && jumpWall == 0;
                if (a.Coyote > 0 || jumpWall != 0 || wing)
                    Jump(id, ref a, dx, jumpWall, wing);
            }
            ApplyGravity(id, ref a, dx, dy, wall, ground);
        }

        MoveActorBody(id, ref a, dx, dy, dropping, ground);
        if (a.WallJumpCancelTicks > 0 && (a.Vx == 0 || a.Vy >= 0))
            a.WallJumpCancelTicks = 0;
        if (dodge.ResolveOnLanding)
            ResolveLandingCancel(id, ref a, dx, dropping);
        AgeJumpWindows(ref a, ground);
    }
}
