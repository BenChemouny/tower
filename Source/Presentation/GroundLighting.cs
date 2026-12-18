using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Session.Configuration;
using DirectionalLight = Tower.Session.Configuration.DirectionalLight;
using Tower.Simulation;

namespace Tower.Presentation;

// Two static, native-resolution passes. Backdrop shading sits behind the tile art.
// Rim highlights sit on the ground after the scene tint, before actors and their shadows.
internal sealed class GroundLighting : IDisposable
{
    private const int W = CoopWorld.Width, H = CoopWorld.Height;
    private static readonly DirectionalLight DefaultKey = new("#7597BF", -36, -60, 30);
    private readonly Texture2D highlights, shadows;
    private readonly Color[] pixels = new Color[W * H];
    private readonly int[] coverage = new int[W * H];
    private Color[] art;
    private byte[] materials;
    private GroundRim rim;
    private BackdropShadows depth;
    private DirectionalLight key;

    public GroundLighting(GraphicsDevice device)
    {
        highlights = new Texture2D(device, W, H);
        shadows = new Texture2D(device, W, H);
    }

    public void SetTerrain(Color[] colors, byte[] styles)
    {
        art = colors;
        materials = styles;
        key = null;
    }

    public void Prepare(LightingScene scene, bool[] walls)
    {
        var sun = scene.Directional ?? DefaultKey;
        if (scene.GroundRim is { Enabled: true } r && (sun != key || rim != r))
        {
            BakeRim(pixels, walls, materials, art, sun, r);
            highlights.SetData(pixels);
        }
        if (scene.BackdropShadows is { Enabled: true } d && (sun != key || depth != d))
        {
            BakeShadows(pixels, coverage, walls, sun, d);
            shadows.SetData(pixels);
        }
        key = sun;
        rim = scene.GroundRim;
        depth = scene.BackdropShadows;
    }

    public void DrawShadows(SpriteBatch batch)
    {
        if (depth is { Enabled: true }) batch.Draw(shadows, Vector2.Zero, Color.White);
    }

    public void DrawRim(SpriteBatch batch)
    {
        if (rim is { Enabled: true }) batch.Draw(highlights, Vector2.Zero, Color.White);
    }

    private static int At(int x, int y) => (y + H) % H * W + (x + W) % W;

    // The tint follows the material of the topmost painted pixel, while the exposure
    // test uses the union of all solids, including neighbors across the wrap.
    private static Color Tint(GroundStyle style) => style switch
    {
        GroundStyle.Kilnwall => new Color(255, 206, 146),
        GroundStyle.Moonstone => new Color(156, 216, 255),
        GroundStyle.BriarKeep => new Color(157, 246, 204),
        GroundStyle.RoseWindow => new Color(254, 196, 222),
        GroundStyle.Blackforge => new Color(255, 171, 112),
        _ => throw new ArgumentOutOfRangeException(nameof(style))
    };

    private static float Edge(bool[] walls, int x, int y, int dx, int dy, int width)
    {
        for (int k = 1; k <= width; k++)
            if (!walls[At(x + k * dx, y + k * dy)])
                return k == 1 ? 1 : k == 2 ? .57f : .30f;
        return 0;
    }

    // Calibrate the full effect at the reference sky brightness. Below that
    // threshold dim both layers with the key, without losing the ambient top lip.
    private static float KeyStrength(DirectionalLight sun)
    {
        int rgb = LightingScene.Rgb(sun.Color);
        int peak = Math.Max(rgb >> 16, Math.Max((rgb >> 8) & 255, rgb & 255));
        const float reference = 191f * 30;
        return Math.Min(1, peak * sun.Intensity / reference);
    }

    internal static void BakeRim(Color[] result, bool[] walls, byte[] materials, Color[] art,
        DirectionalLight sun, GroundRim settings)
    {
        Array.Clear(result);
        if (settings.Strength == 0) return;
        int dx = Math.Sign(sun.TowardX), dy = Math.Sign(sun.TowardY);
        float scale = Math.Max(Math.Abs(sun.TowardX), Math.Abs(sun.TowardY));
        float horizontal = Math.Abs(sun.TowardX) / scale, vertical = Math.Abs(sun.TowardY) / scale;
        int rgb = LightingScene.Rgb(sun.Color);
        var lightColor = new Color(rgb >> 16, (rgb >> 8) & 255, rgb & 255);
        float power = KeyStrength(sun);
        for (int i = 0; i < result.Length; i++)
        {
            if (!walls[i]) continue;
            int x = i % W, y = i / W;
            float side = horizontal * Edge(walls, x, y, dx, 0, settings.Width);
            float cap = vertical * Edge(walls, x, y, 0, dy, settings.Width);
            // A faint top lip keeps walkable surfaces legible in shade.
            float minimum = !walls[At(x, y - 1)] ? .17f : 0;
            if (cap == 0 && side == 0 && minimum == 0) continue;
            float visible = ArenaLightingRenderer.DirectionalVisibility(walls, x, y, sun.TowardX, sun.TowardY);
            float facing = Math.Max(side, cap);
            float exposure = MathHelper.Lerp(minimum, Math.Max(minimum, facing), visible * power);
            var texel = art[i];
            float luma = (texel.R + 2 * texel.G + texel.B) / 1020f;
            var tint = Color.Lerp(Tint((GroundStyle)(materials[i] - 1)), lightColor, .18f);
            bool corner = cap > 0 && (!walls[At(x - 1, y)] || !walls[At(x + 1, y)]);
            if (corner) tint = Color.Lerp(tint, Color.White, .32f);
            float strength = settings.Strength * .01f * exposure * (.42f + .58f * luma);
            result[i] = tint * strength;
        }
    }

    // A sliding box filter measures nearby solid coverage. The second pass samples
    // the first vertically so cost stays linear even with a large contact radius.
    private static void HorizontalCoverage(int[] coverage, bool[] walls, int radius)
    {
        for (int y = 0; y < H; y++)
        {
            int sum = 0;
            for (int x = -radius; x <= radius; x++) if (walls[At(x, y)]) sum++;
            for (int x = 0; x < W; x++)
            {
                coverage[y * W + x] = sum;
                if (walls[At(x - radius, y)]) sum--;
                if (walls[At(x + radius + 1, y)]) sum++;
            }
        }
    }

    internal static void BakeShadows(Color[] result, int[] coverage, bool[] walls,
        DirectionalLight sun, BackdropShadows settings)
    {
        int radius = settings.ContactRadius, reach = settings.Reach;
        int diameter = 2 * radius + 1;
        HorizontalCoverage(coverage, walls, radius);
        float scale = Math.Max(Math.Abs(sun.TowardX), Math.Abs(sun.TowardY));
        float cast = settings.Strength * .01f * KeyStrength(sun);
        Span<Point> ray = stackalloc Point[reach];
        for (int j = 0; j < reach; j++)
            ray[j] = new Point((int)MathF.Round((j + 1) * sun.TowardX / scale),
                (int)MathF.Round((j + 1) * sun.TowardY / scale));
        var ink = new Color(5, 5, 26);
        for (int x = 0; x < W; x++)
        {
            int sum = 0;
            for (int y = -radius; y <= radius; y++) sum += coverage[At(x, y)];
            for (int y = 0; y < H; y++)
            {
                int i = y * W + x;
                float contact = settings.ContactStrength * .01f * Math.Min(1, 2f * sum / (diameter * diameter));
                sum += coverage[At(x, y + radius + 1)] - coverage[At(x, y - radius)];
                if (walls[i]) { result[i] = Color.Transparent; continue; }
                float opacity = 0;
                for (int j = 0; j < reach && cast > 0; j++)
                {
                    if (!walls[At(x + ray[j].X, y + ray[j].Y)]) continue;
                    int band = j * settings.Steps / reach;
                    opacity = cast * (1 - band / (float)settings.Steps);
                    break;
                }
                result[i] = ink * (opacity + contact * (1 - opacity));
            }
        }
    }

    public void Dispose()
    {
        highlights.Dispose();
        shadows.Dispose();
    }
}
