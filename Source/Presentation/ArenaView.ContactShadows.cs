using System;
using Microsoft.Xna.Framework;
using BitOperations = System.Numerics.BitOperations;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    internal readonly record struct ShadowColumn(int Gap, int Depth);

    private void DrawContactShadow(CoopWorld world, Vector2 feet, ArenaPieceKind kind, float alpha)
    {
        var tuning = GameFeelTuning.Current;
        if (tuning.ContactShadowIntensity == 0) return;
        int reach = tuning.ContactShadowReachPixels;
        int radius = kind switch { ArenaPieceKind.BellEye => 17, ArenaPieceKind.FlyingEye => 9, _ => 7 };
        int left = (int)feet.X - radius;
        int footY = (int)feet.Y;
        Span<ShadowColumn> columns = stackalloc ShadowColumn[2 * radius + 1];
        FindShadowSurfaces(world, left, footY, reach, columns);

        for (int i = 0; i < columns.Length; i++)
        {
            var surface = columns[i];
            if (surface.Depth == 0) continue;
            float proximity = 1f - surface.Gap / (float)reach;
            float edge = Math.Abs(i - radius) / (radius * (.5f + .5f * proximity));
            if (edge > 1f) continue;
            int depth = Math.Min(surface.Depth, edge > .8f ? 1 : edge > .5f ? 2 : 3);
            var color = new Color(9, 10, 21) * ((.76f - .30f * edge) * proximity * alpha * tuning.ContactShadowIntensity);
            int x = FixedMath.Wrap(left + i, CoopWorld.Width);
            int y = FixedMath.Wrap(footY + surface.Gap, CoopWorld.Height);
            int visibleDepth = Math.Min(depth, CoopWorld.Height - y);
            Box(x, y, 1, visibleDepth, color);
            if (visibleDepth < depth)
                Box(x, 0, 1, depth - visibleDepth, color);
        }
    }

    // Each footprint column lands on its first visible surface. Adjacent tiles join seamlessly
    // and an unsupported part of the footprint cannot paint across open space.
    internal static void FindShadowSurfaces(CoopWorld world, int left, int footY, int reach, Span<ShadowColumn> columns)
    {
        // One bit per terrain pixel down each column. Include the pixel above the feet
        // to distinguish an exposed top from a seam between two touching blocks.
        Span<ulong> terrain = stackalloc ulong[columns.Length];
        terrain.Clear();
        foreach (var r in world.Arena.Solids) MarkTerrain(r, left, footY, reach, terrain);
        foreach (var r in world.Arena.Glass) MarkTerrain(r, left, footY, reach, terrain);
        foreach (var r in world.Arena.OneWays)
            MarkTerrain(new ArenaRect(r.X, r.Y, r.Width, Math.Min(2, r.Height)), left, footY, reach, terrain);
        for (int i = 0; i < world.Arena.Dynamic.Length; i++)
            if (world.Tiles[i].Mode != 3)
                MarkTerrain(world.TileRect(i), left, footY, reach, terrain);
        for (int i = 0; i < world.Parts.Length; i++)
            if (world.PartSurfaces[i].Mode < 3)
                MarkTerrain(world.PartRect(i), left, footY, reach, terrain);

        for (int i = 0; i < terrain.Length; i++)
        {
            ulong occupied = terrain[i];
            ulong tops = (occupied & ~(occupied << 1)) >> 1;
            int gap = BitOperations.TrailingZeroCount(tops);
            columns[i] = gap < reach
                ? new ShadowColumn(gap, BitOperations.TrailingZeroCount(~(occupied >> (gap + 1))))
                : default;
        }
    }

    private static void MarkTerrain(ArenaRect r, int left, int footY, int reach, Span<ulong> columns)
    {
        // Match the visible part of a falling platform as it leaves the bottom of the arena.
        int height = Math.Min(r.Height, CoopWorld.Height - r.Top);
        if (height <= 0) return;
        int top = FixedMath.Wrap(r.Top - (footY - 1), CoopWorld.Height);
        ulong bits = 0;
        for (int y = top - CoopWorld.Height; y < reach + 3; y += CoopWorld.Height)
        {
            int first = Math.Max(0, y), end = Math.Min(reach + 3, y + height);
            if (end > first)
                bits |= ((1UL << (end - first)) - 1) << first;
        }
        if (bits == 0) return;
        int start = FixedMath.Wrap(r.Left - left, CoopWorld.Width);
        for (int x = start - CoopWorld.Width; x < columns.Length; x += CoopWorld.Width)
        {
            int end = Math.Min(columns.Length, x + r.Width);
            for (int i = Math.Max(0, x); i < end; i++)
                columns[i] |= bits;
        }
    }
}
