using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Tower.UI;

// UI coordinates are independent of the integer-scaled arena. Use linear sampling for type and point sampling for game art.
internal sealed class WorkbenchCanvas : IDisposable
{
    private readonly SpriteBatch batch;
    private readonly Texture2D pixel;
    private readonly SpriteFont regular, bold;
    private bool? pointSampling;
    public float Scale { get; set; } = 1;

    public WorkbenchCanvas(GraphicsDevice device)
    {
        batch = new SpriteBatch(device);
        pixel = new Texture2D(device, 1, 1);
        pixel.SetData(new[] { Color.White });
        regular = LoadFont(device, "Regular");
        bold = LoadFont(device, "Bold");
    }

    private static SpriteFont LoadFont(GraphicsDevice device, string weight)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Content", "Ui", "Workbench", weight);
        using var file = File.OpenRead(path + ".png");
        var texture = Texture2D.FromStream(device, file, DefaultColorProcessors.PremultiplyAlpha);
        var chars = Enumerable.Range(32, 95).Select(i => (char)i).Concat("×·‹›–←→↑↓").ToArray();
        int[] widths = File.ReadAllText(path + ".widths").Trim().Split(' ').Select(int.Parse).ToArray();
        var glyphs = new List<Rectangle>();
        var crops = new List<Rectangle>();
        var metrics = new List<Vector3>();
        var characters = new List<char>();
        foreach (int i in Enumerable.Range(0, chars.Length).OrderBy(i => chars[i]))
        {
            glyphs.Add(new Rectangle(i % 16 * 44, i / 16 * 44, widths[i] + 6, 42));
            crops.Add(new Rectangle(-3, 0, widths[i] + 6, 42));
            metrics.Add(new Vector3(0, widths[i], 0));
            characters.Add(chars[i]);
        }
        return new SpriteFont(texture, glyphs, crops, characters, 39, 0, metrics, '?');
    }

    private void Sample(bool point)
    {
        if (pointSampling == point) return;
        End();
        batch.Begin(samplerState: point ? SamplerState.PointClamp : SamplerState.LinearClamp);
        pointSampling = point;
    }

    public void End()
    {
        if (pointSampling.HasValue) batch.End();
        pointSampling = null;
    }

    public Rectangle Pixels(Rectangle r)
    {
        int X(int v) => (int)MathF.Round(v * Scale);
        return new Rectangle(X(r.X), X(r.Y), X(r.Right) - X(r.X), X(r.Bottom) - X(r.Y));
    }

    public void Fill(Rectangle r, Color color)
    {
        Sample(false);
        batch.Draw(pixel, Pixels(r), color);
    }

    public void Line(Vector2 a, Vector2 b, Color color, float width = 1)
    {
        Sample(false);
        var d = (b - a) * Scale;
        batch.Draw(pixel, a * Scale, null, color, MathF.Atan2(d.Y, d.X), Vector2.Zero,
            new Vector2(d.Length(), Math.Max(1, width * Scale)), SpriteEffects.None, 0);
    }

    public void Border(Rectangle r, Color color)
    {
        Fill(new Rectangle(r.X, r.Y, r.Width, 1), color);
        Fill(new Rectangle(r.X, r.Bottom - 1, r.Width, 1), color);
        Fill(new Rectangle(r.X, r.Y, 1, r.Height), color);
        Fill(new Rectangle(r.Right - 1, r.Y, 1, r.Height), color);
    }

    public float Width(string value, int size, bool strong = false) =>
        (strong ? bold : regular).MeasureString(value).X * size / 32f;

    public void Text(string value, float x, float y, int size, Color color, bool strong = false)
    {
        Sample(false);
        batch.DrawString(strong ? bold : regular, value, new Vector2(MathF.Round(x * Scale), MathF.Round(y * Scale)),
            color, 0, Vector2.Zero, size / 32f * Scale, SpriteEffects.None, 0);
    }

    public void Art(Texture2D texture, Rectangle target, Rectangle? source = null)
    {
        Sample(true);
        batch.Draw(texture, Pixels(target), source, Color.White);
    }

    public void Dispose()
    {
        regular.Texture.Dispose();
        bold.Texture.Dispose();
        pixel.Dispose();
        batch.Dispose();
    }
}
