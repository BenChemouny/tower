using System;
using Microsoft.Xna.Framework;

namespace Tower;

internal enum ArenaScaling { AspectFit, Integer }

internal static class ArenaLayout
{
    public const int Width = 432, Height = CoopWorld.Height;
    public const int SideWidth = (Width - CoopWorld.Width) / 2;

    public static Rectangle Fit(int width, int height, ArenaScaling mode)
    {
        float scale = Math.Min(width / (float)Width, height / (float)Height);
        if (mode == ArenaScaling.Integer && scale >= 1)
            scale = MathF.Floor(scale);
        int fittedWidth = Math.Max(1, (int)MathF.Round(Width * scale));
        int fittedHeight = Math.Max(1, (int)MathF.Round(Height * scale));
        return new Rectangle((width - fittedWidth) / 2, (height - fittedHeight) / 2, fittedWidth, fittedHeight);
    }

    public static Rectangle Arena(Rectangle layout)
    {
        int side = (int)MathF.Round(layout.Width * (SideWidth / (float)Width));
        return new Rectangle(layout.X + side, layout.Y, Math.Max(1, layout.Width - 2 * side), layout.Height);
    }
}
