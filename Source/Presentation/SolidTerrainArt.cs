using System;
using Microsoft.Xna.Framework;
using Tower.Simulation;

namespace Tower.Presentation;

internal static class SolidTerrainArt
{
    private const int Width = CoopWorld.Width, Height = CoopWorld.Height, Size = CoopWorld.TileSize;
    private const int Columns = 16, Rows = 3, Variants = 4, TopTrim = 5, CellHeight = 30;
    public const int StyleCount = 5;
    public const int AtlasWidth = StyleCount * Columns * Size, AtlasHeight = Rows * Variants * CellHeight;
    private static readonly byte[] Cells = BuildCells();

    // Clockwise from north, then clockwise from NE. Only a pair of connected sides
    // can have an inside corner. The 47 valid masks are packed in numerical order.
    private static byte[] BuildCells()
    {
        var cells = new byte[256];
        byte index = 0;
        for (int mask = 0; mask < cells.Length; mask++)
        {
            int sides = mask & 15;
            int pairs = sides & ((sides >> 1) | (sides << 3));
            int normalized = mask & (15 | (pairs << 4));
            cells[mask] = mask == normalized ? index++ : cells[normalized];
        }
        return cells;
    }

    public static Rectangle Cell(GroundStyle style, int mask, int variant) =>
        new(((int)style * Columns + Cells[mask] % Columns) * Size,
            (variant * Rows + Cells[mask] / Columns) * CellHeight, Size, CellHeight);

    private static int Variation(int x, int y)
    {
        // Stable in world space, independent of placement order and rectangle splits.
        long m = (x * 1787 + y * 311 + 12 * 911 + 451) % 32749;
        m = (m * m * 41 + m * 73 + 53) % 32579;
        return (int)((m * 413 + 301) % 1009) % Variants;
    }

    private static int Index(int x, int y) => ((y + Height) % Height) * Width + (x + Width) % Width;

    // Start the pattern at the exposed end of each continuous run, even on
    // off-grid ledges. Scan from an empty pixel so a wrap seam never splits a run.
    private static byte[] Offsets(byte[] map, bool horizontal)
    {
        int length = horizontal ? Width : Height;
        int lines = horizontal ? Height : Width;
        var offsets = new byte[map.Length];
        for (int line = 0; line < lines; line++)
        {
            int At(int n) => horizontal ? line * Width + n % Width : n % Height * Width + line;
            int gap = 0;
            while (gap < length && map[At(gap)] != 0) gap++;
            int start = gap == length ? 0 : gap;
            int end = start + length;
            while (start < end)
            {
                if (map[At(start)] == 0) { start++; continue; }
                int stop = start + 1;
                while (stop < end && map[At(stop)] != 0) stop++;
                for (int n = start; n < stop; n++)
                {
                    // Crop a short final cell from the inside, preserving the end cap.
                    int before = n - start, after = stop - 1 - n;
                    offsets[At(n)] = (byte)(after < Size && after < before ? Size - 1 - after : before % Size);
                }
                start = stop;
            }
        }
        return offsets;
    }

    public static Color[] Bake(ReadOnlySpan<ArenaPiece> pieces, ReadOnlySpan<Color> art) => Bake(pieces, art, out _);

    public static Color[] Bake(ReadOnlySpan<ArenaPiece> pieces, ReadOnlySpan<Color> art, out byte[] map)
    {
        // Rasterize first so mixed styles share their silhouette. Later paint wins
        // overlaps. Dynamic blocks and platforms never participate in adjacency.
        map = new byte[Width * Height];
        foreach (var piece in pieces)
        {
            if (piece.Kind != ArenaPieceKind.SolidBlock) continue;
            var r = piece.Bounds;
            for (int y = r.Top; y < r.Bottom; y++)
                map.AsSpan(y * Width + r.Left, r.Width).Fill((byte)(1 + (int)piece.GroundStyle));
        }

        var horizontal = Offsets(map, true);
        var vertical = Offsets(map, false);
        var result = new Color[map.Length];
        for (int i = 0; i < map.Length; i++)
        {
            if (map[i] == 0) continue;
            int x = i % Width, y = i / Width;
            int u = horizontal[i], v = vertical[i];
            int left = x - u - 1, top = y - v - 1, right = left + Size + 1, bottom = top + Size + 1;
            int mask = (map[Index(x, top)] != 0 ? 1 : 0) | (map[Index(right, y)] != 0 ? 2 : 0) |
                (map[Index(x, bottom)] != 0 ? 4 : 0) | (map[Index(left, y)] != 0 ? 8 : 0) |
                (map[Index(right, top)] != 0 ? 16 : 0) | (map[Index(right, bottom)] != 0 ? 32 : 0) |
                (map[Index(left, bottom)] != 0 ? 64 : 0) | (map[Index(left, top)] != 0 ? 128 : 0);
            int variant = Variation((x - u + Width) % Width / Size, (y - v + Height) % Height / Size);
            var cell = Cell((GroundStyle)(map[i] - 1), mask, variant);
            int source = (cell.Y + TopTrim + v) * AtlasWidth + cell.X + u;
            result[i] = art[source];
            if (v == 0 && (mask & 1) == 0)
                Trim(-1, TopTrim, x, y, source, map, art, result);
            if (v == Size - 1 && (mask & 4) == 0)
                Trim(1, CellHeight - TopTrim - Size, x, y, source, map, art, result);
        }
        return result;
    }

    private static void Trim(int step, int length, int x, int y, int source, byte[] map, ReadOnlySpan<Color> art, Color[] result)
    {
        for (int d = 1; d <= length; d++)
        {
            int dest = Index(x, y + step * d);
            if (map[dest] != 0) break;
            Color pixel = art[source + step * d * AtlasWidth];
            if (pixel.A != 0) result[dest] = pixel;
        }
    }
}
