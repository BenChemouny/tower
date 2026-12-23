using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    public static bool IsFlyer(ArenaPieceKind kind) => kind is ArenaPieceKind.FlyingEye or ArenaPieceKind.BellEye or ArenaPieceKind.Colossus or ArenaPieceKind.Collector;
    public int BodyHeight(int id, Actor actor) => IsBellCore(id) ? BellCoreSize : IsFlyer(actor.Kind) ? ArenaDefinition.EnemySpawnSize(actor.Kind).Height :
        actor.Duck != 0 ? CrouchHeight : ActorHeight;
    public int BodyWidth(int id) => IsBellCore(id) ? BellCoreSize :
        actors[id].Kind == ArenaPieceKind.Collector && Tuning.LegacyCollectorRacks ? 60 :
        IsFlyer(actors[id].Kind) ? ArenaDefinition.EnemySpawnSize(actors[id].Kind).Width : ActorWidth;
    private bool IsBellCore(int id) => id >= PlayerCapacity && bosses[id - PlayerCapacity].OpenCore;
    public int ArrowOriginHeight(int id, Actor actor) => BodyHeight(id, actor) / 2;

    private IMovementWorld MovementWorld => this;

    bool IMovementWorld.BlocksActor(int previousY, int x, int y, bool drop, int height, int width, int ignoreTile)
    {
        if (height == 0) height = ActorHeight;
        int halfWidth = (width == 0 ? ActorWidth : width) * Scale / 2;
        int nextX = Wrap(x, Width * Scale), nextY = Wrap(y, Height * Scale);
        foreach (ArenaRect tile in Arena.Solids)
            if (BodyOverlaps(nextX, nextY, tile, height, halfWidth))
                return true;
        foreach (ArenaRect tile in Arena.Glass)
            if (BodyOverlaps(nextX, nextY, tile, height, halfWidth))
                return true;
        for (int i = 0; i < SurfaceCount; i++)
            if (i != ignoreTile && tiles[i].Mode <= 1 && !(IsSegment(ignoreTile) && IsSegment(i)) &&
                TileOverlapsBody(i, nextX, nextY, height, halfWidth))
                return true;
        if (!drop && y > previousY)
            foreach (var platform in Arena.OneWays)
                if (previousY <= platform.Top * Scale && y > platform.Top * Scale &&
                    OverlapsTileWidth(nextX, platform.Left * Scale, halfWidth, platform.Width * Scale))
                    return true;
        return false;
    }

    private bool BodyOverlaps(int x, int y, ArenaRect rect, int height, int halfWidth) =>
        BodyAtX(x, y, rect, height, halfWidth) || BodyAtX(x - Width * Scale, y, rect, height, halfWidth) ||
        BodyAtX(x + Width * Scale, y, rect, height, halfWidth);
    private static bool BodyAtX(int x, int y, ArenaRect rect, int height, int halfWidth) =>
        x + halfWidth > rect.Left * Scale && x - halfWidth < rect.Right * Scale &&
        y > rect.Top * Scale && y - height * Scale < rect.Bottom * Scale;
    private static bool InRect(int x, int y, ArenaRect rect) =>
        x >= rect.Left * Scale && x < rect.Right * Scale && y >= rect.Top * Scale && y < rect.Bottom * Scale;

    private void MoveActorBody(int id, ref Actor a, int dx, int dy, bool dropping, bool ground)
    {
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
            (fall < 0 && a.Vy == 0 || a.Vy >= 0 && a.Y > tiles[a.LedgeJumpSupport - 1].Y))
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
            Jump(id, ref a, dx, 0, false, action: MovementAction.LandingJump);
        }
        if (id < PlayerCapacity && a.Dash == 0 && a.Duck == 0 && !ground && a.Vy >= 0 &&
            a.Aiming == 0 && dx != 0 && dy <= 0)
            TryHangLedge(id, dx);
    }

    private void MoveBody(int id, int amount, bool horizontal, bool drop, bool stepUp = false)
    {
        ref Actor a = ref actors[id];
        bool player = id < PlayerCapacity;
        bool destroysBullets = a.Dash > 0 && (player || !Tuning.LegacyDashContacts);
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
                            ReportMovement(id, MovementAction.SlideLanding);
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
            if (player && !horizontal && delta > 0 && partCount != 0 && SnapshotVersion >= 71 &&
                StompSeal(id, x, a.Y, delta))
            {
                a.Vy = -Tuning.Player.StompBounceSpeed;
                break;
            }
            if (x < 0 || x >= Width * Scale || y < 0 || y >= Height * Scale)
                counters.Wraps++;
            a.X = Wrap(x, Width * Scale);
            a.Y = Wrap(y, Height * Scale);
            if (destroysBullets)
                DestroyBulletsInDash(id);
            amount -= delta;
        }
    }

    private bool TryCorrectCorner(int id, bool horizontal, int delta, bool stepUp, ref int x, ref int y)
    {
        ref Actor a = ref actors[id];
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
        var actor = actors[id];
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
        // The moving bell resolves its swept contact in the enemy step. Players
        // can dash through it and cannot be pinned inside its broken shell.
        if (id >= PlayerCapacity && bosses[id - PlayerCapacity].BackgroundBody) return false;
        // Allies can pass each other so they cannot block a co-op route.
        int first = id < PlayerCapacity ? PlayerCapacity : 0;
        int end = id < PlayerCapacity ? actors.Length : PlayerCount;
        for (int i = first; i < end; i++)
        {
            if (i >= PlayerCapacity && bosses[i - PlayerCapacity].BackgroundBody) continue;
            Actor body = actors[i];
            int width = (BodyWidth(id) + BodyWidth(i)) * Scale / 2;
            int dy = Difference(y, body.Y, Height);
            if (IsTangible(i) && Math.Abs(Difference(x, body.X, Width)) < width &&
                dy > -BodyHeight(id, actors[id]) * Scale && dy < BodyHeight(i, body) * Scale)
                return true;
        }
        return false;
    }

    private bool Stomp(int id, int x, int y)
    {
        int first = id < PlayerCapacity ? PlayerCapacity : 0;
        int end = id < PlayerCapacity ? actors.Length : PlayerCount;
        for (int enemy = first; enemy < end; enemy++)
        {
            if (enemy >= PlayerCapacity && bosses[enemy - PlayerCapacity].BackgroundBody) continue;
            ref Actor target = ref actors[enemy];
            if (!IsTangible(enemy) || Math.Abs(Difference(x, target.X, Width)) >= (BodyWidth(id) + BodyWidth(enemy)) * Scale / 2)
                continue;
            int bottomToTop = Difference(actors[id].Y, target.Y - BodyHeight(enemy, target) * Scale, Height);
            if (bottomToTop >= 0 && y - actors[id].Y > bottomToTop)
            {
                Hurt(enemy, 0, Scale, id);
                counters.Stomps++;
                return true;
            }
        }
        return false;
    }
}
