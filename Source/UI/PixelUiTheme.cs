using System;
using System.Collections.Generic;
using System.IO;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Tower.UI;

internal sealed class PixelUiTheme : IDisposable
{
    private const string Assets = "Ui/Pixel/";
    public static readonly Color Button = new(79, 69, 108);
    public static readonly Color Primary = new(44, 116, 121);
    public static readonly Color Ready = new(58, 118, 83);
    private static readonly Color Focus = new(140, 237, 207);

    private readonly Texture2D normal, pressed, frame, inset;
    private readonly List<ButtonVisual> buttons = new();

    public PixelUiTheme(GraphicsDevice device)
    {
        normal = Load(device, "button.png");
        pressed = Load(device, "button-pressed.png");
        frame = Load(device, "frame.png");
        inset = Load(device, "inset.png");
    }

    private static Texture2D Load(GraphicsDevice device, string name)
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Content", Assets, name));
        return Texture2D.FromStream(device, stream);
    }

    public NineSliceRuntime Frame(int x, int y, int width, int height, Color color, bool recessed = false) =>
        new()
        {
            X = x,
            Y = y,
            Width = width,
            Height = height,
            HasEvents = false,
            Texture = recessed ? inset : frame,
            CustomFrameTextureCoordinateWidth = 8,
            Color = color
        };

    public static void Font(TextRuntime text, string name = "Pixelify")
    {
        text.CustomFontFile = Assets + name + ".fnt";
        text.UseCustomFont = true;
    }

    public void Style(ButtonVisual visual, Color tint)
    {
        visual.Background.TextureAddress = Gum.Managers.TextureAddress.EntireTexture;
        visual.Background.Texture = normal;
        visual.Background.CustomFrameTextureCoordinateWidth = 8;
        visual.BackgroundColor = tint;
        visual.FocusedIndicatorColor = Focus;
        Font(visual.TextInstance);
        buttons.Add(visual);
    }

    public void Update(ICursor cursor)
    {
        foreach (ButtonVisual visual in buttons)
        {
            var texture = visual.IsEnabled && cursor.WindowPushed == visual && cursor.VisualOver == visual
                ? pressed : normal;
            if (visual.Background.Texture != texture)
                visual.Background.Texture = texture;
        }
    }

    public void Style(TextBoxVisual visual)
    {
        visual.Background.TextureAddress = Gum.Managers.TextureAddress.EntireTexture;
        visual.Background.Texture = inset;
        visual.Background.CustomFrameTextureCoordinateWidth = 8;
        visual.BackgroundColor = new Color(53, 48, 72);
        visual.PlaceholderColor = new Color(186, 178, 202);
        visual.FocusedIndicatorColor = Focus;
        Font(visual.TextInstance);
        Font(visual.PlaceholderTextInstance);
    }

    public void Dispose()
    {
        normal.Dispose();
        pressed.Dispose();
        frame.Dispose();
        inset.Dispose();
    }
}
