using System;
using Microsoft.Xna.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Presentation;

// Rasterize a light footprint in unwrapped local space, erase the projected wall
// quads, then fold the surviving samples back onto the native arena grid.
internal static class LightCutouts
{
    internal static byte[] Bake(LocalLight light, Point center, ReadOnlySpan<ArenaRect> solids)
    {
        int w = CoopWorld.Width, h = CoopWorld.Height;
        int halfW = light.Width / 2, halfH = light.Height / 2;
        int left = center.X - halfW, top = center.Y - halfH;
        int right = left + light.Width - 1, bottom = top + light.Height - 1;
        int x0 = Math.Max(left - light.Radius, center.X - w / 2);
        int y0 = Math.Max(top - light.Radius, center.Y - h / 2);
        int x1 = Math.Min(right + light.Radius, center.X + w / 2 - 1);
        int y1 = Math.Min(bottom + light.Radius, center.Y + h / 2 - 1);
        var bounds = new Rectangle(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        bool area = light.Width > 1 || light.Height > 1;
        int samples = light.CastsShadows && area ? 4 : 1;
        var visible = new byte[bounds.Width * bounds.Height];
        var erased = new bool[visible.Length];
        for (int sample = 0; sample < samples; sample++)
        {
            Array.Clear(erased);
            var origin = new Vector2(center.X + .5f, center.Y + .5f);
            if (samples == 4)
                origin = new Vector2(left + .5f + (right - left) * ((sample & 1) == 0 ? .25f : .75f),
                    top + .5f + (bottom - top) * (sample < 2 ? .25f : .75f));
            if (light.CastsShadows)
            {
                foreach (var solid in solids)
                for (int oy = -h; oy <= h; oy += h)
                for (int ox = -w; ox <= w; ox += w)
                {
                    var r = new Rectangle(solid.X + ox, solid.Y + oy, solid.Width, solid.Height);
                    if (!bounds.Intersects(r)) continue;
                    if (origin.X >= r.Left && origin.X < r.Right && origin.Y >= r.Top && origin.Y < r.Bottom)
                    {
                        Array.Fill(erased, true);
                        continue;
                    }
                    // Project the light-facing surfaces. Leave the first texel lit on broad stone faces.
                    if (origin.X < r.Left || origin.X >= r.Right)
                    {
                        float edge = origin.X < r.Left ? r.Left + .5f : r.Right - .5f;
                        Shadow(new(edge, r.Top), new(edge, r.Bottom), origin, bounds, erased);
                    }
                    if (origin.Y < r.Top || origin.Y >= r.Bottom)
                    {
                        float edge = origin.Y < r.Top ? r.Top + .5f : r.Bottom - .5f;
                        Shadow(new(r.Left, edge), new(r.Right, edge), origin, bounds, erased);
                    }
                }
            }
            for (int i = 0; i < visible.Length; i++)
                if (!erased[i]) visible[i]++;
        }
        var mask = new byte[w * h];
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            int dx = x - Math.Clamp(x, left, right), dy = y - Math.Clamp(y, top, bottom);
            float falloff = Math.Max(0, 1 - MathF.Sqrt(dx * dx + dy * dy) / light.Radius);
            int i = (y - y0) * bounds.Width + x - x0;
            mask[((y + h) % h) * w + (x + w) % w] = (byte)MathF.Round(255 * falloff * falloff * visible[i] / samples);
        }
        return mask;
    }

    private static void Shadow(Vector2 a, Vector2 b, Vector2 origin, Rectangle bounds, bool[] erased)
    {
        // Extend the edge past the local target even for a source half a pixel from a wall.
        float scale = 4 * (bounds.Width + bounds.Height);
        Span<Vector2> quad = [a, b, origin + (b - origin) * scale, origin + (a - origin) * scale];
        for (int y = bounds.Top; y < bounds.Bottom; y++)
        {
            float scan = y + .5f, lo = float.PositiveInfinity, hi = float.NegativeInfinity;
            for (int i = 0; i < 4; i++)
            {
                var p = quad[i];
                var q = quad[(i + 1) % 4];
                if ((p.Y > scan) == (q.Y > scan)) continue;
                float x = p.X + (scan - p.Y) * (q.X - p.X) / (q.Y - p.Y);
                lo = Math.Min(lo, x);
                hi = Math.Max(hi, x);
            }
            if (lo > hi) continue;
            int start = Math.Max(bounds.Left, (int)MathF.Ceiling(lo - .5f));
            int end = Math.Min(bounds.Right, (int)MathF.Ceiling(hi - .5f));
            if (end > start)
                Array.Fill(erased, true, (y - bounds.Top) * bounds.Width + start - bounds.Left, end - start);
        }
    }
}
