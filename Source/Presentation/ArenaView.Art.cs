using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    public ArenaView(GraphicsDevice device)
    {
        batch = new SpriteBatch(device);
        pixel = new Texture2D(device, 1, 1);
        pixel.SetData(new[] { Color.White });
        ground = LoadArt(device, "ground.png");
        tintedGround = LoadArt(device, "ground_grey.png");
        feather = LoadArt(device, "feather.png");
        flyer = LoadArt(device, "flyer.png");
        bellEye = LoadArt(device, "bell_eye.png");
        bullet = LoadArt(device, "bullet.png");
        dust = LoadArt(device, "dust.png");
        jumpPad = LoadArt(device, "jump_pad.png");
        oneWay = MakeOneWaySprite(device);
        breakableCracks = LoadArt(device, "breakable_cracks.png");
        arrowSprites = new Texture2D[CoopWorld.PlayerCapacity + 1];
        for (int owner = 0; owner < arrowSprites.Length; owner++)
            arrowSprites[owner] = MakeArrowSprite(device, ActorColor(owner));
    }

    private static Texture2D LoadArt(GraphicsDevice device, string fileName)
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Content", "Arena", fileName));
        return Texture2D.FromStream(device, stream);
    }

    private static Texture2D MakeArrowSprite(GraphicsDevice device, Color fletching)
    {
        string[] rows =
        {
            "oo..o.....o...",
            "offooooooooso.",
            ".offwwwwwwmmmo",
            ".offwwwwwwmmmo",
            "offooooooooso.",
            "oo..o.....o..."
        };
        var data = new Color[14 * 6];
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < 14; x++)
                data[y * 14 + x] = rows[y][x] switch
                {
                    'o' => new Color(40, 28, 39),
                    'f' => fletching,
                    'w' => new Color(169, 108, 63),
                    'm' => new Color(211, 224, 239),
                    's' => new Color(148, 170, 192),
                    _ => Color.Transparent
                };
        var texture = new Texture2D(device, 14, 6);
        texture.SetData(data);
        return texture;
    }

    private static Texture2D MakeOneWaySprite(GraphicsDevice device)
    {
        const int width = CoopWorld.TileSize;
        const int height = CoopWorld.TileSize / 2;
        var pixels = new Color[width * height];
        var edge = new Color(119, 208, 219);
        var body = new Color(76, 153, 172);
        for (int x = 0; x < width; x++)
        {
            pixels[x] = edge;
            pixels[width + x] = body * .8f;
            if (x != 3 && x != 7)
                pixels[width * 2 + x] = body * .65f;
            if (x % 2 == 1)
                pixels[width * 3 + x] = body * .5f;
            if (x == 1 || x == 5 || x == 9)
                pixels[width * 4 + x] = body * .35f;
        }

        var texture = new Texture2D(device, width, height);
        texture.SetData(pixels);
        return texture;
    }

    public void Dispose()
    {
        foreach (var sprite in arrowSprites)
            sprite.Dispose();
        breakableCracks.Dispose();
        oneWay.Dispose();
        jumpPad.Dispose();
        dust.Dispose();
        feather.Dispose();
        flyer.Dispose();
        bellEye.Dispose();
        bullet.Dispose();
        tintedGround.Dispose();
        ground.Dispose();
        pixel.Dispose();
        batch.Dispose();
    }
}
