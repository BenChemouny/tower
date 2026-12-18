using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Presentation;

namespace Tower.UI;

// Draw into the same virtual rectangle as Gum, including the six art pixels at each arena edge.
internal sealed class CrownCanvas : IDisposable
{
    private readonly record struct Glyph(Rectangle Source, int Left, int Top, int Advance);
    private readonly record struct Face(Texture2D Texture, Glyph[] Glyphs, int Center);
    private readonly Face title, body;
    private readonly Texture2D glass, pixel;
    private SpriteBatch batch;
    private Rectangle layout;

    public static readonly Color Dark = new(17, 16, 30);
    public Texture2D Glass => glass;
    public Texture2D Badges { get; }
    public Texture2D Inputs { get; }
    public float Opacity { get; set; }

    public CrownCanvas(GraphicsDevice device)
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "Content", "Ui", "Pixel");
        Texture2D Load(string file)
        {
            using var stream = File.OpenRead(Path.Combine(dir, file + ".png"));
            return Texture2D.FromStream(device, stream, DefaultColorProcessors.PremultiplyAlpha);
        }

        // The same single-page BMFont atlases as the menu. Use ink bounds for vertical centering.
        Face Font(string name, int tracking)
        {
            var glyphs = new Glyph[128];
            foreach (string line in File.ReadLines(Path.Combine(dir, name + ".fnt")))
            {
                if (!line.StartsWith("char ", StringComparison.Ordinal)) continue;
                var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                int Field(int i) => int.Parse(fields[i].AsSpan(fields[i].IndexOf('=') + 1));
                int id = Field(1);
                if (id >= glyphs.Length) continue;
                glyphs[id] = new(new Rectangle(Field(2), Field(3), Field(4), Field(5)),
                    Field(6), Field(7), Field(8) - tracking);
            }
            var cap = glyphs['A'];
            return new Face(Load(name), glyphs, cap.Top + cap.Source.Height / 2);
        }

        title = Font("Silkscreen", 3);
        body = Font("Pixelify", 0);
        glass = Load("CrownGlass");
        Badges = Load("Badges");
        Inputs = Load("Inputs");
        pixel = new Texture2D(device, 1, 1);
        pixel.SetData(new[] { Color.White });
    }

    public void Bind(SpriteBatch sprites, Rectangle bounds)
    {
        batch = sprites;
        layout = bounds;
        Opacity = 1;
    }

    public void Image(Texture2D texture, Rectangle source, int x, int y, Color tint, int scale = 1) =>
        Draw(texture, source, x - source.Width * scale / 2, y - source.Height * scale / 2,
            source.Width * scale, source.Height * scale, tint);

    public void Art(Rectangle source, int x, int y, Color tint, int scale = 2) =>
        Image(glass, source, x, y, tint, scale);

    public void Box(int x, int y, int w, int h, Color color) => Draw(pixel, pixel.Bounds, x, y, w, h, color);

    private void Draw(Texture2D texture, Rectangle source, int x, int y, int w, int h, Color color)
    {
        int Edge(int n) => (int)MathF.Round(n * layout.Height / (float)ArenaLayout.CanvasHeight);
        int left = Edge(x), top = Edge(y);
        batch.Draw(texture, new Rectangle(layout.X + left, layout.Y + top, Edge(x + w) - left, Edge(y + h) - top),
            source, color * Opacity);
    }

    public void Text(string text, int x, int y, Color color, int scale = 1, bool small = false, bool outline = false)
    {
        var face = small ? body : title;
        Glyph Get(char c) => face.Glyphs[c is >= ' ' and <= '~' ? c : '?'];
        int width = 0;
        foreach (char c in text) width += Get(c).Advance;
        void Print(int dx, int dy, Color tint)
        {
            int left = x - width * scale / 2 + dx;
            foreach (char c in text)
            {
                var g = Get(c);
                if (g.Source.Height > 0)
                    Draw(face.Texture, g.Source, left + g.Left * scale, y + (g.Top - face.Center) * scale + dy,
                        g.Source.Width * scale, g.Source.Height * scale, tint);
                left += g.Advance * scale;
            }
        }
        if (outline)
        {
            Print(-2, 0, Dark);
            Print(2, 0, Dark);
            Print(0, -2, Dark);
            Print(0, 4, Dark);
        }
        Print(0, 2, Dark);
        Print(0, 0, color);
    }

    public void Dispose()
    {
        title.Texture.Dispose();
        body.Texture.Dispose();
        Badges.Dispose();
        Inputs.Dispose();
        pixel.Dispose();
        glass.Dispose();
    }
}
