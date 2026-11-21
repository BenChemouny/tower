using System;

namespace Tower;

public sealed partial class CoopWorld
{
    private void TouchFallingPlatform(int id, Actor actor, int nextY)
    {
        ref Tile tile = ref Tiles[0];
        // A blocked landing retains its last safe fixed-point position, which can be above the surface.
        if (tile.Mode == 0 && actor.Y <= tile.Y && nextY > tile.Y &&
            Math.Abs(Difference(actor.X, tile.X + 15 * Scale, Width)) < 15 * Scale + BodyWidth(id) * Scale / 2)
        {
            tile.Mode = 1;
            tile.Timer = 24;
        }
    }

    private void StepTiles()
    {
        MovePlatform(2, (34 + PingPong(Tick, 32)) * Scale, true);
        MovePlatform(3, (150 + PingPong(Tick, 40)) * Scale, false);

        ref Tile falling = ref Tiles[0];
        if (falling.Mode == 1 && --falling.Timer == 0)
        {
            falling.Mode = 2;
            Stats.FallenTiles++;
        }
        if (falling.Mode == 2)
        {
            falling.Vy = Math.Min(900, falling.Vy + 38);
            var (travel, hitTile) = FallingTravel(falling);
            MovePlatform(0, falling.Y + travel, false, falling: true);
            if (hitTile || falling.Y >= Height * Scale)
            {
                falling.Mode = 3;
                falling.Timer = 160;
                if (hitTile)
                    Stats.BrokenTiles++;
            }
        }
        else if (falling.Mode == 3 && --falling.Timer == 0 &&
                 !ActorInTile(30, 100, 30, 10))
            falling = new Tile { X = 30 * Scale, Y = 100 * Scale };
        else if (falling.Mode == 3 && falling.Timer == 0)
            falling.Timer = 1;

        ref Tile brittle = ref Tiles[1];
        if (brittle.Mode == 3 && --brittle.Timer == 0)
        {
            if (ActorInTile(110, 80, 10, 30))
                brittle.Timer = 1;
            else
                brittle.Mode = 0;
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

    private (int Travel, bool HitTile) FallingTravel(Tile tile)
    {
        int left = tile.X;
        int right = left + TileWidth(0) * Scale;
        int bottom = tile.Y + TileHeight(0) * Scale;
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

        foreach (var surface in Platforms)
            CheckSurface(surface.X * Scale, surface.Y * Scale, surface.Width * Scale, surface.Height * Scale);
        CheckSurface(Ghost.X * Scale, Ghost.Y * Scale, Ghost.Width * Scale, Ghost.Height * Scale);
        for (int i = 1; i < Tiles.Length; i++)
            if (Tiles[i].Mode <= 1)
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
                    Kill(id);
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
