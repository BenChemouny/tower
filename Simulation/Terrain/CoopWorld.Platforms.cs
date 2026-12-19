using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private int TileWidth(int index) => index < DynamicTileCount ? Arena.Dynamic[index].Bounds.Width : parts[index - DynamicTileCount].Width;
    private int TileHeight(int index) => index < DynamicTileCount ? Arena.Dynamic[index].Bounds.Height : parts[index - DynamicTileCount].Height;

    public ArenaRect TileRect(int index) => new(tiles[index].X / Scale, tiles[index].Y / Scale,
        TileWidth(index), TileHeight(index));

    private void TouchFallingPlatform(int id, Actor actor, int nextY)
    {
        for (int i = 0; i < Arena.Dynamic.Length; i++)
        {
            ref Tile tile = ref tiles[i];
            if (Arena.Dynamic[i].Kind == ArenaPieceKind.FallingPlatform && Arena.Dynamic[i].BossLink == 0 && tile.Mode == 0 &&
                actor.Y <= tile.Y && nextY > tile.Y &&
                OverlapsTileWidth(actor.X, tile.X, BodyWidth(id) * Scale / 2, TileWidth(i) * Scale))
            {
                tile.Mode = 1;
                tile.Timer = 24;
            }
        }
    }

    private void ResetTile(int index)
    {
        var home = Arena.Dynamic[index].StartBounds;
        tiles[index] = new Tile { X = home.X * Scale, Y = home.Y * Scale };
    }

    private void StepTiles()
    {
        if (partCount != 0) MoveParts();
        for (int i = 0; i < Arena.Dynamic.Length; i++)
        {
            var definition = Arena.Dynamic[i];
            if (definition.Kind == ArenaPieceKind.VerticalPlatform && definition.BossLink != 0)
                ApplyHandPlan(i);
            else if (ArenaDefinition.IsMoving(definition.Kind))
                MovePlatform(i, MovingPlatformDestination(definition), definition.Kind == ArenaPieceKind.HorizontalPlatform);
        }

        for (int i = 0; i < Arena.Dynamic.Length; i++)
        {
            var definition = Arena.Dynamic[i];
            ref Tile tile = ref tiles[i];
            if (definition.Kind == ArenaPieceKind.Crusher)
            {
                StepCrusher(i, definition);
                continue;
            }
            if (definition.Kind != ArenaPieceKind.FallingPlatform)
                continue;
            if (tile.Mode == 1 && --tile.Timer == 0)
            {
                tile.Mode = 2;
                counters.FallenTiles++;
            }
            if (tile.Mode != 2)
                continue;
            tile.Vy = Math.Min(900, tile.Vy + 38);
            var (travel, hitTile) = PlatformTravel(i, tile.Vy, down: true);
            MovePlatform(i, tile.Y + travel, false, falling: true);
            if (hitTile || tile.Y >= Height * Scale)
            {
                tile.Mode = 3;
                tile.Timer = 0;
                if (hitTile)
                {
                    counters.BrokenTiles++;
                    Sounds |= WorldSound.Break;
                }
            }
        }
    }

    (int X, int Y)? IMovementWorld.GroundVelocity(int x, int y, int width)
    {
        int halfWidth = width * Scale / 2;
        for (int i = 0; i < SurfaceCount; i++)
        {
            var tile = tiles[i];
            if (tile.Mode > 2) continue;
            if (i >= DynamicTileCount)
            {
                if (OnPlatformTop(x, y, halfWidth, tile, TileWidth(i) * Scale))
                    return (handPlans[i].Dx, handPlans[i].Dy);
                continue;
            }
            var definition = Arena.Dynamic[i];
            if (definition.Kind != ArenaPieceKind.Crusher && !ArenaDefinition.IsMoving(definition.Kind) ||
                !OnPlatformTop(x, y, halfWidth, tile, TileWidth(i) * Scale))
                continue;

            if (definition.Kind == ArenaPieceKind.Crusher)
            {
                if (!Tuning.LegacyCrushers && tile.Crusher == CrusherPhase.Slamming)
                    return (0, CrusherSlamTravel(i, definition).Travel);
                return (0, tile.Crusher == CrusherPhase.Returning ? -CrusherReturnTravel(i, definition) : 0);
            }
            if (definition.BossLink != 0)
                return (handPlans[i].Dx, handPlans[i].Dy);
            int destination = MovingPlatformDestination(definition);
            return definition.Kind == ArenaPieceKind.HorizontalPlatform
                ? (destination - tile.X, 0)
                : (0, destination - tile.Y);
        }
        return default;
    }

    private int FindMovingLedge(int id, int direction, int lipY, int searchDistance)
    {
        var actor = actors[id];
        int probe = direction * Tuning.Player.LedgeSideProbePixels * Scale;
        for (int i = 0; i < SurfaceCount; i++)
        {
            var tile = tiles[i];
            if (tile.Mode > 2) continue;
            var kind = i >= DynamicTileCount ? ArenaPieceKind.Colossus : Arena.Dynamic[i].Kind;
            if ((i >= DynamicTileCount || ArenaDefinition.IsMoving(kind) || kind == ArenaPieceKind.Crusher) && tile.Y <= lipY &&
                lipY - tile.Y <= searchDistance && TouchesPlatformSide(i, tile, actor, BodyWidth(id), ActorHeight, probe))
                return i;
        }
        return -1;
    }

    private int MovingPlatformDestination(ArenaPiece definition)
    {
        int offset = PingPong(ActionTick, definition.Travel);
        if (definition.Flipped)
            offset = definition.Travel - offset;
        int origin = definition.Kind == ArenaPieceKind.HorizontalPlatform ? definition.Bounds.X : definition.Bounds.Y;
        return (origin + offset) * Scale;
    }

    private static int PingPong(int tick, int range)
    {
        int step = tick % (range * 4);
        return Math.Min(step, range * 4 - step) / 2;
    }

    private (int Travel, bool HitTile) PlatformTravel(int index, int travel, bool down, bool planningHands = false)
    {
        var tile = tiles[index];
        int left = tile.X;
        int right = left + TileWidth(index) * Scale;
        int bottom = tile.Y + TileHeight(index) * Scale;
        bool hitTile = false;

        void CheckSurface(int x, int y, int width, int height)
        {
            if (left >= x + width || right <= x || (down ? tile.Y >= y + height : bottom <= y))
                return;
            int distance = Math.Max(0, down ? y - bottom : tile.Y - y - height);
            if (distance <= travel)
            {
                travel = distance;
                hitTile = true;
            }
        }

        foreach (var surface in Arena.Solids)
            CheckSurface(surface.X * Scale, surface.Y * Scale, surface.Width * Scale, surface.Height * Scale);
        foreach (var surface in Arena.Glass)
            CheckSurface(surface.X * Scale, surface.Y * Scale, surface.Width * Scale, surface.Height * Scale);
        if (down)
            foreach (var surface in Arena.OneWays)
                CheckSurface(surface.X * Scale, surface.Y * Scale, surface.Width * Scale, surface.Height * Scale);
        for (int i = 0; i < SurfaceCount; i++)
        {
            if (i == index || tiles[i].Mode > 2) continue;
            if (planningHands)
            {
                var obstacle = HandObstacle(i);
                CheckSurface(obstacle.X, obstacle.Y, obstacle.Width, obstacle.Height);
            }
            else
                CheckSurface(tiles[i].X, tiles[i].Y, TileWidth(i) * Scale, TileHeight(i) * Scale);
        }
        return (travel, hitTile);
    }

    private void MovePlatform(int index, int destination, bool horizontal, bool falling = false, bool striking = false)
    {
        ref var tile = ref tiles[index];
        bool segment = IsSegment(index);
        var kind = index >= DynamicTileCount ? ArenaPieceKind.Colossus : Arena.Dynamic[index].Kind;
        ref int coordinate = ref (horizontal ? ref tile.X : ref tile.Y);
        while (coordinate != destination)
        {
            Tile previous = tile;
            int delta = Math.Clamp(destination - coordinate, -Scale, Scale);
            coordinate += delta;
            if (index >= DynamicTileCount && !segment && PassiveHandBlocked(index, delta, horizontal))
            {
                coordinate -= delta;
                handPlans[index] = handPlans[index] with { Blocked = true };
                break;
            }
            if (UsesRevivals) CarryReturnBodies(index, previous);
            if (!horizontal && delta < 0) LiftExhaustedChakrams(index, previous.Y);

            for (int id = 0; id < actors.Length; id++)
            {
                ref var actor = ref actors[id];
                if (!IsTangible(id) || actor.Kind is ArenaPieceKind.Colossus or ArenaPieceKind.Collector)
                    continue;
                int height = BodyHeight(id, actor), width = BodyWidth(id);
                int halfWidth = width * Scale / 2;
                int tileWidth = TileWidth(index) * Scale;
                int tileHeight = TileHeight(index) * Scale;
                int oldBottom = previous.Y + tileHeight;
                bool riding = !falling && actor.Vy >= 0 &&
                    OnPlatformTop(actor.X, actor.Y, halfWidth, previous, tileWidth);
                int clingDirection = actor.Ledge != 0 ? actor.Ledge : actor.WallSlideDir;
                bool carriesSideContacts = index >= DynamicTileCount || ArenaDefinition.IsMoving(kind) ||
                    kind == ArenaPieceKind.Crusher && (!falling || actor.Ledge != 0);
                bool clinging = carriesSideContacts && clingDirection != 0 &&
                    TouchesPlatformSide(index, previous, actor, width, height, clingDirection * Scale);

                // The hop is simulated relative to its ledge. Apply the tile's actual
                // displacement each tick, including pauses and direction reversals.
                bool ledgeHop = actor.LedgeJumpSupport == index + 1;
                if (segment && (segmentRiders & (1 << id)) != 0) continue;
                if (segment && (riding || clinging || ledgeHop)) segmentRiders |= 1 << id;
                if ((riding || clinging || ledgeHop) && !TryPushActor(id, delta, horizontal, index, height, width) && ledgeHop)
                    actor.LedgeJumpSupport = 0;

                if (!TileOverlapsBody(index, actor.X, actor.Y, height, halfWidth) ||
                    (falling && actor.Y - height * Scale < oldBottom))
                    continue;

                int push;
                if (horizontal)
                {
                    int relativeX = Difference(tile.X, actor.X, Width);
                    push = delta > 0 ? tileWidth + halfWidth - relativeX : -halfWidth - relativeX;
                }
                else
                {
                    int relativeY = segment ? Difference(tile.Y, actor.Y, Height) : actor.Y - tile.Y;
                    push = delta > 0 ? tileHeight + height * Scale - relativeY : -relativeY;
                }

                if (!TryPushActor(id, push, horizontal, index, height, width))
                {
                    counters.Hits++;
                    counters.Crushed++;
                    Kill(id, horizontal ? delta : 0, horizontal ? 0 : delta);
                }
                else if ((falling || striking && !riding && actor.Y > previous.Y) && (tile.HitMask & (1 << id)) == 0)
                {
                    tile.HitMask |= 1 << id;
                    Hurt(id);
                }
            }
        }
    }

    private bool TouchesPlatformSide(int index, Tile tile, Actor actor, int width, int height, int probe) =>
        actor.Y > tile.Y && actor.Y - height * Scale < tile.Y + TileHeight(index) * Scale &&
        OverlapsTileWidth(actor.X + probe, tile.X, width * Scale / 2, TileWidth(index) * Scale);

    // A solid can carry or displace an actor. A blocked displacement is a crush
    // only when the actor still overlaps the moving solid.
    private bool TryPushActor(int id, int amount, bool horizontal, int sourceTile, int height, int width)
    {
        ref var actor = ref actors[id];
        while (amount != 0)
        {
            int step = Math.Clamp(amount, -Scale, Scale);
            int x = horizontal ? actor.X + step : actor.X;
            int y = horizontal ? actor.Y : actor.Y + step;
            if (MovementWorld.BlocksActor(actor.Y, x, y, false, height, width, sourceTile) || BodyAt(id, x, y))
                return false;

            if (x < 0 || x >= Width * Scale || y < 0 || y >= Height * Scale)
                counters.Wraps++;
            actor.X = Wrap(x, Width * Scale);
            actor.Y = Wrap(y, Height * Scale);
            amount -= step;
        }
        return true;
    }

    private static bool OnPlatformTop(int x, int y, int halfWidth, Tile tile, int tileWidth) =>
        y <= tile.Y && y >= tile.Y - Scale && OverlapsTileWidth(x, tile.X, halfWidth, tileWidth);

    private static bool OverlapsTileWidth(int x, int tileX, int halfWidth, int tileWidth) =>
        Math.Abs(Difference(tileX + tileWidth / 2, x, Width)) < tileWidth / 2 + halfWidth;

    private bool TileOverlapsBody(int index, int x, int y, int height, int halfWidth)
    {
        var tile = tiles[index];
        int relativeY = IsSegment(index) ? Difference(tile.Y, y, Height) : y - tile.Y;
        return relativeY > 0 && relativeY < (TileHeight(index) + height) * Scale &&
            OverlapsTileWidth(x, tile.X, halfWidth, TileWidth(index) * Scale);
    }

    private bool ArrowInTile(int index, int x, int y)
    {
        var tile = tiles[index];
        int localX = Wrap(x - tile.X, Width * Scale);
        int localY = IsSegment(index) ? Wrap(y - tile.Y, Height * Scale) : y - tile.Y;
        return localX < TileWidth(index) * Scale && localY >= 0 && localY < TileHeight(index) * Scale;
    }
}
