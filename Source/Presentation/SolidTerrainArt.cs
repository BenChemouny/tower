using System;
using Microsoft.Xna.Framework;
using Tower.Simulation;

namespace Tower.Presentation;

internal static class SolidTerrainArt
{
    public static Color[] Bake(ReadOnlySpan<ArenaRect> solids, ReadOnlySpan<Color> art)
    {
        const int width = CoopWorld.Width, height = CoopWorld.Height, tile = CoopWorld.TileSize;
        const int lipRows = 3, firstFillRow = 4, fillRows = tile - firstFillRow;
        // Rasterize the union so partial tiles and joined rectangles share one outline.
        var occupied = new bool[width * height];
        foreach (var bounds in solids)
            for (int y = bounds.Top; y < bounds.Bottom; y++)
                occupied.AsSpan(y * width + bounds.Left, bounds.Width).Fill(true);

        var pixels = new Color[occupied.Length];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int index = y * width + x;
                if (!occupied[index])
                    continue;

                int column = x % tile;
                bool leftEdge = !Solid(x - 1, y);
                bool rightEdge = !Solid(x + 1, y);
                int depth = 0;
                while (depth < lipRows && Solid(x, y - depth - 1))
                    depth++;

                int row;
                if (depth < lipRows)
                    row = depth == 0 && (leftEdge || rightEdge) ? 1 : depth;
                else if (rightEdge || !Solid(x, y + 1))
                    row = 5;
                else if (leftEdge)
                    row = 2;
                else
                    row = firstFillRow + y % fillRows;
                pixels[index] = art[row * tile + column];
            }
        return pixels;

        bool Solid(int x, int y) => occupied[((y + height) % height) * width + (x + width) % width];
    }
}
