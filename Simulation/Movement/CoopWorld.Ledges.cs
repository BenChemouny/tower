using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private int LedgeHangDepth => Tuning.Player.LedgeHangDepthPixels * Scale;

    // Returns true when the actor remains attached and should skip body motion.
    private bool HoldOrLeaveLedge(int id, ref Actor a, int dx, int dy, bool ground)
    {
        int ledge = a.Ledge;
        bool attached = !ground && a.Aiming == 0 && a.Vx == 0 && a.Vy == 0 && CanHangAt(id, a.Y, ledge);
        if (attached && dx == ledge && dy <= 0)
        {
            if (a.JumpBuffer == 0)
                return true;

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
        return false;
    }

    private bool CanHangAt(int id, int hangY, int direction)
    {
        var a = actors[id];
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
        ref Actor a = ref actors[id];
        if (!MovementWorld.BlocksActor(a.Y, a.X + direction * Tuning.Player.LedgeSideProbePixels * Scale, a.Y, true, ActorHeight) ||
            MovementWorld.BlocksActor(a.Y, a.X, a.Y + Scale, false, ActorHeight) ||
            BodyAt(id, a.X, a.Y + Scale))
            return;

        int support = FindMovingLedge(id, direction, a.Y, Tuning.Player.LedgeSearchHeightPixels * Scale);
        if (support >= 0 && TrySnapToLedge(id, direction, tiles[support].Y + LedgeHangDepth))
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

        ref Actor a = ref actors[id];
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
            counters.Wraps++;
        a.X = Wrap(x, Width * Scale);
        a.Y = Wrap(y, Height * Scale);
        a.Vx = a.Vy = a.Coyote = a.LastPad = a.LiftTicks = a.WallRetentionTicks = 0;
        a.LedgeGraceTicks = a.LedgeJumpDir = a.LedgeJumpSupport = 0;
        a.Facing = a.Ledge = direction;
        return true;
    }
}
