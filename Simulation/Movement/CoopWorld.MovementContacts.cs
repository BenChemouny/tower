using System;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private (bool Ground, int Wall, bool Dropping) CheckMovementContacts(int id, ref Actor a, int dx, int dy, bool jumpHeld)
    {
        bool player = id < PlayerCapacity;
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
        CollectPickups(id, ref a, height);
        return (ground, wall, dropping);
    }

    private void CollectPickups(int id, ref Actor a, int height)
    {
        if (a.Wings == 0)
            for (int i = 0; i < Arena.Feathers.Length; i++)
                if (HasFeather(i) && BodyOverlaps(a.X, a.Y, Arena.Feathers[i].Bounds, height, BodyWidth(id) * Scale / 2))
                {
                    Collect(i);
                    a.Wings = 1;
                    Sounds |= WorldSound.PowerUp;
                    break;
                }

        if (id < PlayerCapacity && a.Shield == 0)
            for (int i = 0; i < Arena.Barriers.Length; i++)
                if (HasBarrier(i) && BodyOverlaps(a.X, a.Y, Arena.Barriers[i].Bounds, height, BodyWidth(id) * Scale / 2))
                {
                    Collect(Arena.Feathers.Length + i);
                    a.Shield = 1;
                    Sounds |= WorldSound.PowerUp;
                    break;
                }
    }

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

    private int Wall(Actor a, int direction)
    {
        int first = direction != 0 ? direction : a.Facing;
        if (MovementWorld.BlocksActor(a.Y, a.X + first * Tuning.Player.WallContactDistancePixels * Scale, a.Y, false)) return first;
        if (MovementWorld.BlocksActor(a.Y, a.X - first * Tuning.Player.WallContactDistancePixels * Scale, a.Y, false)) return -first;
        return 0;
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
