using System;

namespace Tower;

public sealed partial class CoopWorld
{
    private void TouchFallingPlatform(int id, Actor actor, int nextY)
    {
        for (int i = 0; i < Arena.Dynamic.Length; i++)
        {
            ref Tile tile = ref Tiles[i];
            if (Arena.Dynamic[i].Kind == ArenaPieceKind.Falling && tile.Mode == 0 &&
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
        var home = Arena.Dynamic[index].Bounds;
        Tiles[index] = new Tile { X = home.X * Scale, Y = home.Y * Scale };
    }

    private void StepTiles()
    {
        for (int i = 0; i < Arena.Dynamic.Length; i++)
        {
            var definition = Arena.Dynamic[i];
            bool horizontal = definition.Kind == ArenaPieceKind.MovingX;
            if (horizontal || definition.Kind == ArenaPieceKind.MovingY)
                MovePlatform(i, ((horizontal ? definition.Bounds.X : definition.Bounds.Y) +
                    PingPong(Tick, definition.Travel)) * Scale, horizontal);
        }

        for (int i = 0; i < Arena.Dynamic.Length; i++)
        {
            var definition = Arena.Dynamic[i];
            ref Tile tile = ref Tiles[i];
            if (tile.Mode == 3)
            {
                if (--tile.Timer <= 0)
                {
                    var home = definition.Bounds;
                    if (ActorInTile(home.X, home.Y, home.Width, home.Height))
                        tile.Timer = 1;
                    else
                        ResetTile(i);
                }
                continue;
            }
            if (definition.Kind != ArenaPieceKind.Falling)
                continue;
            if (tile.Mode == 1 && --tile.Timer == 0)
            {
                tile.Mode = 2;
                Stats.FallenTiles++;
            }
            if (tile.Mode != 2)
                continue;
            tile.Vy = Math.Min(900, tile.Vy + 38);
            var (travel, hitTile) = FallingTravel(i, tile);
            MovePlatform(i, tile.Y + travel, false, falling: true);
            if (hitTile || tile.Y >= Height * Scale)
            {
                tile.Mode = 3;
                tile.Timer = 160;
                if (hitTile)
                {
                    Stats.BrokenTiles++;
                    Sounds |= WorldSound.Break;
                }
            }
        }
    }

    private bool ActorInTile(int x, int y, int w, int h)
    {
        var tile = new ArenaRect(x, y, w, h);
        for (int i = 0; i < Actors.Length; i++)
        {
            Actor a = Actors[i];
            if (a.Respawn == 0 && BodyOverlaps(a.X, a.Y, tile, BodyHeight(i, a), BodyWidth(i) * Scale / 2))
                return true;
        }
        return false;
    }

    private static int PingPong(int tick, int range)
    {
        int step = tick % (range * 4);
        return Math.Min(step, range * 4 - step) / 2;
    }

    private (int Travel, bool HitTile) FallingTravel(int index, Tile tile)
    {
        int left = tile.X;
        int right = left + TileWidth(index) * Scale;
        int bottom = tile.Y + TileHeight(index) * Scale;
        int travel = tile.Vy;
        bool hitTile = false;

        void CheckSurface(int x, int y, int width, int height)
        {
            if (left >= x + width || right <= x || tile.Y >= y + height)
                return;
            int distance = Math.Max(0, y - bottom);
            if (distance <= travel)
            {
                travel = distance;
                hitTile = true;
            }
        }

        foreach (var surface in Arena.Solids)
            CheckSurface(surface.X * Scale, surface.Y * Scale, surface.Width * Scale, surface.Height * Scale);
        foreach (var surface in Arena.OneWays)
            CheckSurface(surface.X * Scale, surface.Y * Scale, surface.Width * Scale, surface.Height * Scale);
        for (int i = 0; i < Arena.Dynamic.Length; i++)
            if (i != index && Tiles[i].Mode <= 2)
                CheckSurface(Tiles[i].X, Tiles[i].Y, TileWidth(i) * Scale, TileHeight(i) * Scale);
        return (travel, hitTile);
    }

    private void MovePlatform(int index, int destination, bool horizontal, bool falling = false)
    {
        ref var tile = ref Tiles[index];
        ref int coordinate = ref (horizontal ? ref tile.X : ref tile.Y);
        while (coordinate != destination)
        {
            Tile previous = tile;
            int delta = Math.Clamp(destination - coordinate, -Scale, Scale);
            coordinate += delta;

            for (int id = 0; id < Actors.Length; id++)
            {
                ref var actor = ref Actors[id];
                if (actor.Respawn != 0)
                    continue;
                int height = BodyHeight(id, actor), width = BodyWidth(id);
                int halfWidth = width * Scale / 2;
                int tileWidth = TileWidth(index) * Scale;
                int tileHeight = TileHeight(index) * Scale;
                int oldBottom = previous.Y + tileHeight;
                bool riding = !falling && actor.Y <= previous.Y && actor.Y >= previous.Y - Scale &&
                    actor.Vy >= 0 && OverlapsTileWidth(actor.X, previous.X, halfWidth, tileWidth);

                if (riding)
                    TryPushActor(id, delta, horizontal, index, height, width);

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
                    push = delta > 0 ? tile.Y + tileHeight + height * Scale - actor.Y : tile.Y - actor.Y;

                if (!TryPushActor(id, push, horizontal, index, height, width))
                {
                    Stats.Hits++;
                    Stats.Crushed++;
                    Kill(id, horizontal ? delta : 0, horizontal ? 0 : delta);
                }
                else if (falling && (tile.HitMask & (1 << id)) == 0)
                {
                    tile.HitMask |= 1 << id;
                    Hurt(id);
                }
            }
        }
    }

    // A solid can carry or displace an actor. A blocked displacement is a crush
    // only when the actor still overlaps the moving solid.
    private bool TryPushActor(int id, int amount, bool horizontal, int sourceTile, int height, int width)
    {
        ref var actor = ref Actors[id];
        while (amount != 0)
        {
            int step = Math.Clamp(amount, -Scale, Scale);
            int x = horizontal ? actor.X + step : actor.X;
            int y = horizontal ? actor.Y : actor.Y + step;
            if (BlocksActor(actor.Y, x, y, false, height, width, sourceTile) || BodyAt(id, x, y))
                return false;

            if (x < 0 || x >= Width * Scale || y < 0 || y >= Height * Scale)
                Stats.Wraps++;
            actor.X = Wrap(x, Width * Scale);
            actor.Y = Wrap(y, Height * Scale);
            amount -= step;
        }
        return true;
    }

    private static bool OverlapsTileWidth(int x, int tileX, int halfWidth, int tileWidth) =>
        Math.Abs(Difference(tileX + tileWidth / 2, x, Width)) < tileWidth / 2 + halfWidth;

    private bool TileOverlapsBody(int index, int x, int y, int height, int halfWidth)
    {
        var tile = Tiles[index];
        return y > tile.Y && y - height * Scale < tile.Y + TileHeight(index) * Scale &&
            OverlapsTileWidth(x, tile.X, halfWidth, TileWidth(index) * Scale);
    }

    private bool ArrowInTile(int index, int x, int y)
    {
        var tile = Tiles[index];
        int localX = Wrap(x - tile.X, Width * Scale);
        return localX < TileWidth(index) * Scale && y >= tile.Y && y < tile.Y + TileHeight(index) * Scale;
    }
}
