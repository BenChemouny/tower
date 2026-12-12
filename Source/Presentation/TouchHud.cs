using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Input;

namespace Tower.Presentation;

internal sealed class TouchHud : IDisposable
{
    private readonly Texture2D[] buttons;
    private readonly Texture2D pixel;

    public TouchHud(GraphicsDevice device)
    {
        Texture2D Load(string name)
        {
            using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Content", "Ui", "Pixel", "Touch", name + ".png"));
            return Texture2D.FromStream(device, file, DefaultColorProcessors.PremultiplyAlpha);
        }

        buttons = [Load("Jump"), Load("Dash"), Load("Shoot")];
        pixel = new Texture2D(device, 1, 1);
        pixel.SetData(new[] { Color.White });
    }

    public void Draw(SpriteBatch batch, TouchControls touch, Rectangle area)
    {
        batch.Begin(samplerState: SamplerState.LinearClamp);
        for (int i = 0; i < buttons.Length; i++)
        {
            float opacity = (touch.Held & TouchControls.Actions[i]) != 0 ? 1f : .8f;
            var bounds = TouchControls.Bounds(i, area.Width, area.Height);
            bounds.Offset(area.Location);
            batch.Draw(buttons[i], bounds, Color.White * opacity);
        }
        var offset = touch.Offset;
        if (offset.LengthSquared() >= 1)
            batch.Draw(pixel, touch.Anchor, null, Color.White * .18f, MathF.Atan2(offset.Y, offset.X),
                Vector2.Zero, new Vector2(offset.Length(), Math.Max(1f, area.Height / 520f)), SpriteEffects.None, 0);
        batch.End();
    }

    public void Dispose()
    {
        foreach (var button in buttons) button.Dispose();
        pixel.Dispose();
    }
}
