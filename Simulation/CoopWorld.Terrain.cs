using System;

namespace Tower;

public sealed partial class CoopWorld
{
    private void TouchTile(Actor a)
    {
        ref Tile tile = ref Tiles[0];
        if (tile.Mode == 0 && a.Y == tile.Y && Math.Abs(Difference(a.X, tile.X + 15 * Scale, Width)) < 15 * Scale + HalfActor)
        {
            tile.Mode = 1;
            tile.Timer = 24;
        }
    }

    private void StepTiles()
    {
        ref Tile falling = ref Tiles[0];
        if (falling.Mode == 1 && --falling.Timer == 0)
        {
            falling.Mode = 2;
            Stats.FallenTiles++;
        }
        if (falling.Mode == 2)
        {
            // Once released, the chunk falls through the arena and is removed below it.
            falling.Vy = Math.Min(900, falling.Vy + 38);
            falling.Y += falling.Vy;
            for (int i = 0; i < 2; i++)
                if (Actors[i].Respawn == 0 && (falling.HitMask & (1 << i)) == 0 &&
                    ActorTileOverlap(Actors[i], falling))
                {
                    falling.HitMask |= 1 << i;
                    Hurt(i);
                }
            if (falling.Y >= Height * Scale)
            {
                falling.Mode = 3;
                falling.Timer = 160;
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
            if (a.Respawn == 0 && BodyOverlaps(a.X, a.Y, tile, BodyHeight(i, a)))
                return true;
        }
        return false;
    }

    private bool ActorTileOverlap(Actor a, Tile tile) =>
        a.X + HalfActor > tile.X && a.X - HalfActor < tile.X + 30 * Scale &&
        a.Y > tile.Y && a.Y - (a.Duck != 0 ? CrouchHeight : ActorHeight) * Scale < tile.Y + TileSize * Scale;
}
