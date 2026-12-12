using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    public const int BellEyeWeakWidth = 16;
    public const int BellEyeWeakBevelPixels = 2;
    private const int BellEyeArmorReboundPercent = 40, BellEyeArmorHopPixelsPerSecond = 55;
    private const int BellEyeArmorMinReboundPixelsPerSecond = 72, BellEyeArmorDragPercent = 3;
    private const int BellEyeArmorHoldTicks = 1, BellEyeWeakHitHoldTicks = 2;
    internal const int BellEyeFirstPulse = 36;
    internal const int BellEyePulseInterval = 15;
    internal const int BellEyePulseCount = 3;
    public const int BellEyeLastPulse = BellEyeFirstPulse + (BellEyePulseCount - 1) * BellEyePulseInterval;
    public const int BellEyeShootTicks = 123;
    public const int BellEyeHurtTicks = 48;
    public const int BellEyeDefeatTicks = 51;
    private const int BellEyeSightRetryTicks = 6, BellEyeMuzzleLiftPixels = 4;

    public enum BellEyeRecoveryPhase { Exposed, Closing, Armored, Opening }

    public (BellEyeRecoveryPhase Phase, int Age) BellEyeRecovery(Actor actor)
    {
        if (!Tuning.BellEyeArmorCycle || actor.Kind != ArenaPieceKind.BellEye ||
            actor.Respawn != 0 || actor.BellEyeRecoveryStart == 0)
            return (BellEyeRecoveryPhase.Exposed, 0);

        var tuning = Tuning.Enemies.BellEye;
        int age = ActionTick - (actor.BellEyeRecoveryStart - 1);
        if (age < tuning.EyeClosingTicks)
            return (BellEyeRecoveryPhase.Closing, age);
        age -= tuning.EyeClosingTicks;
        if (age < tuning.EyeClosedTicks)
            return (BellEyeRecoveryPhase.Armored, age);
        age -= tuning.EyeClosedTicks;
        return age < tuning.EyeOpeningTicks
            ? (BellEyeRecoveryPhase.Opening, age)
            : (BellEyeRecoveryPhase.Exposed, 0);
    }

    public bool BellEyeWeakSpotExposed(Actor actor) =>
        BellEyeRecovery(actor).Phase is BellEyeRecoveryPhase.Exposed or BellEyeRecoveryPhase.Closing;

    public int BellEyeDefeatAge(Actor actor)
    {
        int age = ActionTick - actor.FlyerAttackTick;
        return actor.Kind == ArenaPieceKind.BellEye && actor.Respawn != 0 && actor.FlyerAttackTick > 0 &&
            age >= 0 && age < BellEyeDefeatTicks ? age : -1;
    }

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

    private void PushBellEye(int id, int vx, int vy)
    {
        int largest = Math.Max(Math.Abs(vx), Math.Abs(vy));
        if (largest == 0)
            return;

        // The existing actor velocities carry the shove through snapshots and replay.
        ref var actor = ref actors[id];
        actor.Vx = vx * Scale / largest;
        actor.Vy = vy * Scale / largest;
    }

    private bool StepBellEyePush(int id)
    {
        ref var actor = ref actors[id];
        if (actor.Vx == 0 && actor.Vy == 0)
            return false;

        int height = BodyHeight(id, actor), width = BodyWidth(id);
        actor.Vx = StepAxis(actor.Vx, horizontal: true);
        actor.Vy = StepAxis(actor.Vy, horizontal: false);
        return true;

        int StepAxis(int velocity, bool horizontal)
        {
            if (Math.Abs(velocity) < Scale / 8 ||
                !TryPushActor(id, velocity, horizontal, sourceTile: -1, height, width))
                return 0;
            return velocity * 3 / 4;
        }
    }

    private bool BellEyeWeakHit(int target, Arrow arrow, int previousX, int previousY, int? radius = null)
    {
        var actor = actors[target];
        if (!BellEyeWeakSpotExposed(actor))
            return false;
        int leadingEdge = (radius ?? (Tuning.ExpandedArrowContact ? 1 : 0)) * Scale;
        int fromBottom = Difference(actor.Y, previousY, Height) - leadingEdge;
        int below = Difference(actor.Y, arrow.Y, Height) - leadingEdge;
        if (arrow.Vy >= 0 || fromBottom < -BellEyeWeakBevelPixels * Scale || below >= 0)
            return false;

        int halfWidth = (BellEyeWeakWidth / 2 + (arrow.Vx == 0 ? 0 : BellEyeWeakBevelPixels)) * Scale;
        if (fromBottom < 0)
            return below >= -BellEyeWeakBevelPixels * Scale &&
                Math.Abs(Difference(actor.X, arrow.X, Width)) <= halfWidth;

        int dx = Difference(actor.X, previousX, Width);
        int stepX = Difference(previousX, arrow.X, Width);
        // Compare the swept crossing before rounding. Diagonal shots get a
        // small bevel on either edge of the underside, never on the side wall.
        int distance = fromBottom - below;
        long atEntry = (long)dx * distance + (long)stepX * fromBottom;
        return Math.Abs(atEntry) <= (long)halfWidth * distance;
    }
}
