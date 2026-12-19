using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    internal const int BellEyeFirstPulse = 36;
    internal const int BellEyePulseInterval = 15;
    internal const int BellEyePulseCount = 3;
    public const int BellEyeLastPulse = BellEyeFirstPulse + (BellEyePulseCount - 1) * BellEyePulseInterval;
    public const int BellEyeShootTicks = 123;
    public const int BellEyeHurtTicks = 48;
    public const int BellEyeDefeatTicks = 51;
    private const int BellEyeSightRetryTicks = 6, BellEyeMuzzleLiftPixels = 4;

    private bool StepBellEyeAttack(int id)
    {
        ref var actor = ref actors[id];
        if (ActionTick < actor.FlyerAttackTick)
            return false;

        var tuning = Tuning.Enemies.BellEye;
        if (actor.FlyerTarget != 0 && ActionTick - actor.FlyerAttackTick >= BellEyeShootTicks)
        {
            actor.FlyerTarget = 0;
            actor.FlyerAttackTick += BellEyeLastPulse + tuning.CooldownTicks;
            if (ActionTick < actor.FlyerAttackTick)
                return false;
        }

        int eyeY = Wrap(actor.Y - BellEyeMuzzleLiftPixels * Scale, Height * Scale);
        var aimMode = Tuning.BellEyeAim;
        if (actor.FlyerTarget == 0)
        {
            if (ActionTick < actor.StaggerUntil)
                return false;

            int target = FindVisiblePlayer(actor.X, eyeY, tuning.ShootingRangePixels, out int dx, out int dy);
            if (target < 0)
            {
                actor.FlyerAttackTick = ActionTick + BellEyeSightRetryTicks;
                return false;
            }
            actor.FlyerTarget = target + 1;
            actor.FlyerAttackTick = ActionTick;
            actor.AimX = dx;
            actor.AimY = dy;
            if (aimMode == BellEyeAimMode.ContinuousRoute)
            {
                actor.BellEyeTargetDx = dx;
                actor.BellEyeTargetDy = dy;
                actor.BellEyePreviousMuzzleX = actor.X;
                actor.BellEyePreviousMuzzleY = eyeY;
            }
        }

        int pulseAge = ActionTick - actor.FlyerAttackTick - BellEyeFirstPulse;
        bool firePulse = pulseAge >= 0 && pulseAge <= BellEyeLastPulse - BellEyeFirstPulse &&
            pulseAge % BellEyePulseInterval == 0;
        int lockedTarget = actor.FlyerTarget - 1;
        if (aimMode == BellEyeAimMode.ContinuousRoute)
            TrackBellEyeAim(ref actor, eyeY, lockedTarget, tuning.ShootingRangePixels);
        else if ((aimMode == BellEyeAimMode.ShortestRoute || firePulse && aimMode == BellEyeAimMode.TrackOnPulse) &&
            IsTangible(lockedTarget))
        {
            bool rememberPosition = aimMode == BellEyeAimMode.ShortestRoute;
            var player = actors[lockedTarget];
            int targetY = Wrap(player.Y - ArrowOriginHeight(lockedTarget, player) * Scale, Height * Scale);
            int dx = Difference(actor.X, player.X, Width);
            int dy = Difference(eyeY, targetY, Height);
            long distanceSquared = (long)dx * dx + (long)dy * dy;
            long range = tuning.ShootingRangePixels * Scale;
            if (distanceSquared > 0 && (!rememberPosition || distanceSquared <= range * range))
            {
                actor.AimX = rememberPosition ? player.X : dx;
                actor.AimY = rememberPosition ? targetY : dy;
            }
        }
        if (firePulse)
        {
            bool rememberPosition = aimMode == BellEyeAimMode.ShortestRoute;
            int dx = rememberPosition ? Difference(actor.X, actor.AimX, Width) : actor.AimX;
            int dy = rememberPosition ? Difference(eyeY, actor.AimY, Height) : actor.AimY;
            if (dx != 0 || dy != 0)
                FireBellEyePulse(id, actor, eyeY, dx, dy, tuning);
        }
        return true;
    }

    private void TrackBellEyeAim(ref Actor actor, int eyeY, int target, int rangePixels)
    {
        // Keep the last in-range point fixed in the arena if the muzzle moves.
        int muzzleDx = Difference(actor.BellEyePreviousMuzzleX, actor.X, Width);
        int muzzleDy = Difference(actor.BellEyePreviousMuzzleY, eyeY, Height);
        actor.BellEyePreviousMuzzleX = actor.X;
        actor.BellEyePreviousMuzzleY = eyeY;
        actor.AimX -= muzzleDx;
        actor.AimY -= muzzleDy;
        actor.BellEyeTargetDx -= muzzleDx;
        actor.BellEyeTargetDy -= muzzleDy;
        if (!IsTangible(target))
            return;

        // Follow the image of the player selected at lock-on, even across a seam.
        var player = actors[target];
        int targetY = player.Y - ArrowOriginHeight(target, player) * Scale;
        int dx = actor.BellEyeTargetDx + Difference(actor.X + actor.BellEyeTargetDx, player.X, Width);
        int dy = actor.BellEyeTargetDy + Difference(eyeY + actor.BellEyeTargetDy, targetY, Height);
        actor.BellEyeTargetDx = dx;
        actor.BellEyeTargetDy = dy;
        long distanceSquared = (long)dx * dx + (long)dy * dy;
        long range = rangePixels * Scale;
        if (distanceSquared > 0 && distanceSquared <= range * range)
        {
            actor.AimX = dx;
            actor.AimY = dy;
        }
    }

    private void FireBellEyePulse(int id, Actor actor, int eyeY, int dx, int dy, BellEyeTuning tuning)
    {
        // These tangents span about 44 degrees. Fire from the center outward,
        // keeping the center shot when the shared projectile pool is crowded.
        ReadOnlySpan<int> tangents = stackalloc int[] { 0, -76, 76, -155, 155 };
        foreach (int tangent in tangents)
        {
            int rayX = dx - dy * tangent / 384;
            int rayY = dy + dx * tangent / 384;
            FireBullet(id, actor.X, eyeY, rayX, rayY, (long)rayX * rayX + (long)rayY * rayY,
                tuning.BulletSpeedPixelsPerSecond, muzzleOffsetPixels: 0);
        }
    }
}
