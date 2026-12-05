using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    public ArenaView(GraphicsDevice device)
    {
        batch = new SpriteBatch(device);
        pixel = new Texture2D(device, 1, 1);
        pixel.SetData(new[] { Color.White });
        backgrounds = Array.ConvertAll(Enum.GetValues<ArenaBackdrop>(),
            backdrop => LoadArt(device, Path.Combine("Backgrounds", $"{backdrop}.png")));
        gateLantern = LoadArt(device, "GateLantern.png", premultiplyAlpha: true);
        lightingRenderer = new ArenaLightingRenderer(device);
        groundArt = LoadGroundArt(device);
        solidTerrain = new Texture2D(device, CoopWorld.Width, CoopWorld.Height);
        oneWay = LoadArt(device, "OneWayPlatform.png", premultiplyAlpha: true);
        glassPane = LoadArt(device, "Glass.png", premultiplyAlpha: true);
        horizontalPlatform = LoadArt(device, "HorizontalPlatform.png");
        verticalPlatform = LoadArt(device, "VerticalPlatform.png");
        falling = LoadArt(device, "FallingPlatform.png");
        breakable = LoadArt(device, "BreakableBlock.png");
        crusher = LoadArt(device, "Crusher.png");
        feather = LoadArt(device, "Feather.png");
        flyer = LoadArt(device, "FlyingEye.png");
        bellEye = LoadArt(device, "BellEye.png");
        archerBody = LoadArt(device, "ArcherBody.png", true);
        archerBow = LoadArt(device, "ArcherBow.png", true);
        armorArcherBody = LoadArt(device, "ArmorArcherBody.png", true);
        armorArcherBow = LoadArt(device, "ArmorArcherBow.png", true);
        bullet = LoadArt(device, "Bullet.png");
        dust = LoadArt(device, "dust.png");
        jumpPad = LoadArt(device, "JumpPad.png");
        arrowSprites = new Texture2D[CoopWorld.PlayerCapacity + 1];
        for (int owner = 0; owner < arrowSprites.Length; owner++)
            arrowSprites[owner] = MakeArrowSprite(device, ActorColor(owner));
    }

    private static Color[] LoadGroundArt(GraphicsDevice device)
    {
        int size = CoopWorld.TileSize;
        var colors = new Color[size * size];
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Content", "Arena", "SolidBlock.png"));
        using var texture = Texture2D.FromStream(device, stream, rgba =>
        {
            if (rgba.Length != colors.Length * 4)
                throw new InvalidDataException("SolidBlock.png must be a 10×10 RGBA tile.");
            for (int i = 0; i < colors.Length; i++)
                colors[i] = Color.FromNonPremultiplied(rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]);
        });
        if (texture.Width != size || texture.Height != size)
            throw new InvalidDataException("SolidBlock.png must be a 10×10 RGBA tile.");
        return colors;
    }

    private static Texture2D LoadArt(GraphicsDevice device, string fileName, bool premultiplyAlpha = false)
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Content", "Arena", fileName));
        return premultiplyAlpha
            ? Texture2D.FromStream(device, stream, DefaultColorProcessors.PremultiplyAlpha)
            : Texture2D.FromStream(device, stream);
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

    public void Dispose()
    {
        foreach (var atlas in playerAtlases.Values)
        {
            atlas.Body.Dispose();
            atlas.Weapon.Dispose();
            atlas.Flash.Dispose();
        }
        foreach (var sprite in arrowSprites)
            sprite.Dispose();
        foreach (var backdrop in backgrounds)
            backdrop.Dispose();
        lightingRenderer.Dispose();
        gateLantern.Dispose();
        crusher.Dispose();
        breakable.Dispose();
        falling.Dispose();
        horizontalPlatform.Dispose();
        verticalPlatform.Dispose();
        glassPane.Dispose();
        oneWay.Dispose();
        jumpPad.Dispose();
        dust.Dispose();
        feather.Dispose();
        flyer.Dispose();
        bellEye.Dispose();
        archerBody.Dispose();
        archerBow.Dispose();
        armorArcherBody.Dispose();
        armorArcherBow.Dispose();
        bullet.Dispose();
        solidTerrain.Dispose();
        pixel.Dispose();
        batch.Dispose();
    }
}
