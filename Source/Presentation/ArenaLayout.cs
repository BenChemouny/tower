using System;
using Microsoft.Xna.Framework;

using Tower.Simulation;

namespace Tower.Presentation;

internal enum ArenaScaling { AspectFit, Integer }

internal static class ArenaLayout
{
    public const int Width = 432, Height = 240;
    public const int CanvasScale = 2;
    public const int ToolSideWidth = 112;
    public const int CanvasWidth = Width * CanvasScale, CanvasHeight = Height * CanvasScale;
    private const int PreviewWidth = CanvasWidth - 2 * ToolSideWidth;
    private const int PreviewHeight = (PreviewWidth * CoopWorld.Height + CoopWorld.Width / 2) / CoopWorld.Width;
    public static readonly Rectangle PreviewCanvas = new(ToolSideWidth, (CanvasHeight - PreviewHeight) / 2,
        PreviewWidth, PreviewHeight);

    public static Rectangle Fit(int width, int height, ArenaScaling mode)
    {
        float scale = Math.Min(width / (float)Width, height / (float)Height);
        if (mode == ArenaScaling.Integer && scale >= 1)
            scale = MathF.Floor(scale);
        int fittedWidth = Math.Max(1, (int)MathF.Round(Width * scale));
        int fittedHeight = Math.Max(1, (int)MathF.Round(Height * scale));
        return new Rectangle((width - fittedWidth) / 2, (height - fittedHeight) / 2, fittedWidth, fittedHeight);
    }

    public static Rectangle FitEditorArena(Rectangle available, Point center)
    {
        int zoom = Math.Min(available.Width / CoopWorld.Width, available.Height / CoopWorld.Height);
        int aw = zoom * CoopWorld.Width, ah = zoom * CoopWorld.Height;
        if (zoom == 0)
        {
            float fit = Math.Min(available.Width / (float)CoopWorld.Width, available.Height / (float)CoopWorld.Height);
            aw = Math.Max(1, (int)(CoopWorld.Width * fit));
            ah = Math.Max(1, (int)(CoopWorld.Height * fit));
        }
        return new Rectangle(center.X - aw / 2, center.Y - ah / 2, aw, ah);
    }

    public static Rectangle Arena(Rectangle layout, bool docked)
    {
        float scale = layout.Height / (float)CanvasHeight;
        var bounds = docked ? PreviewCanvas : new Rectangle((Width - CoopWorld.Width) * CanvasScale / 2, 0,
            CoopWorld.Width * CanvasScale, CoopWorld.Height * CanvasScale);
        return new Rectangle(layout.X + (int)MathF.Round(bounds.X * scale),
            layout.Y + (int)MathF.Round(bounds.Y * scale),
            Math.Max(1, (int)MathF.Round(bounds.Width * scale)),
            Math.Max(1, (int)MathF.Round(bounds.Height * scale)));
    }
}
