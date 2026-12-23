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
        radiance = LightFalloff(device);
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
        bossGlass = new Tower.UI.CrownCanvas(device);
        bellSwing = LoadArt(device, "BellSwing.png", true);
        bellCore = LoadArt(device, "BellCore.png", true);
        metal = LoadArt(device, "BelfryMetal.png", true);
        sunSeal = LoadArt(device, "SunSeal.png", true);
        dawnRecovery = LoadArt(device, "DawnRecovery.png", true);
        bossDetails = LoadArt(device, "BossDetails.png", true);
        dawnFist = LoadArt(device, "DawnFist.png", true);
        lanternMechanism = LoadArt(device, "LanternMechanism.png", true);
        oculus = LoadArt(device, "Oculus.png", true);
        collector = LoadArt(device, "Collector.png", true);
        colossus = LoadArt(device, "CathedralColossus.png", true);
        crusher = LoadArt(device, "Crusher.png");
        pearl = LoadArt(device, "Pearl.png", true);
        halfMoon = LoadArt(device, "HalfMoon.png", true);
        ammoIcons = LoadArt(device, "Ammo.png", true);
        feather = LoadArt(device, "Feather.png", true);
        flyer = LoadArt(device, "FlyingEye.png");
        bellEye = LoadArt(device, "BellEye.png");
        // Preserve the authored iris and glint colors through all eye-opening and closing frames.
        bellEyeIris = ExtractEmissivePixels(bellEye, c => (c.R, c.G, c.B) is
            (166, 41, 82) or (250, 104, 132) or (255, 240, 217));
        archerBody = LoadArt(device, "ArcherBody.png", true);
        archerBow = LoadArt(device, "ArcherBow.png", true);
        armorArcherBody = LoadArt(device, "ArmorArcherBody.png", true);
        armorArcherBow = LoadArt(device, "ArmorArcherBow.png", true);
        bullet = LoadArt(device, "Bullet.png");
        bulletCore = ExtractEmissivePixels(bullet, c => c.R >= 205);
        dust = LoadArt(device, "dust.png");
        chalkPuff = LoadArt(device, "ChalkPuff.png", premultiplyAlpha: true);
        heelPuff = LoadArt(device, "HeelPuff.png", premultiplyAlpha: true);
        chalkBloom = LoadArt(device, "ChalkBloom.png", premultiplyAlpha: true);
        chalkRoll = LoadArt(device, "ChalkRoll.png", premultiplyAlpha: true);
        LoadCombatArt(device);
        jumpPad = LoadArt(device, "JumpPad.png");
        using var spear = LoadArt(device, "PeltastSpear.png", true);
        shieldFlashMask = LoadArt(device, "PeltastShieldFlash.png", true);
        for (int i = 0; i < spearSprites.Length; i++) spearSprites[i] = ColorSunwheel(spear, i == CoopWorld.PlayerCapacity ? Color.OrangeRed : ActorColor(i));
        arrowSprites = new Texture2D[CoopWorld.PlayerCapacity + 1];
        for (int owner = 0; owner < arrowSprites.Length; owner++)
            arrowSprites[owner] = MakeArrowSprite(device, ActorColor(owner));
    }

    private static Color[] LoadGroundArt(GraphicsDevice device)
    {
        var colors = new Color[SolidTerrainArt.AtlasWidth * SolidTerrainArt.AtlasHeight];
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Content", "Arena", "SolidBlock.png"));
        using var texture = Texture2D.FromStream(device, stream, rgba =>
        {
            if (rgba.Length != colors.Length * 4)
                throw new InvalidDataException("Expected the five ground styles in an 800×360 SolidBlock.png atlas.");
            for (int i = 0; i < colors.Length; i++)
                colors[i] = Color.FromNonPremultiplied(rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]);
        });
        if (texture.Width != SolidTerrainArt.AtlasWidth || texture.Height != SolidTerrainArt.AtlasHeight)
            throw new InvalidDataException("Expected the five ground styles in an 800×360 SolidBlock.png atlas.");
        return colors;
    }

    private static Texture2D LoadArt(GraphicsDevice device, string fileName, bool premultiplyAlpha = false)
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Content", "Arena", fileName));
        return premultiplyAlpha
            ? Texture2D.FromStream(device, stream, DefaultColorProcessors.PremultiplyAlpha)
            : Texture2D.FromStream(device, stream);
    }

    private static Texture2D ExtractEmissivePixels(Texture2D body, Predicate<Color> emissive)
    {
        var pixels = new Color[body.Width * body.Height];
        var highlights = new Color[pixels.Length];
        body.GetData(pixels);
        for (int i = 0; i < pixels.Length; i++)
        {
            if (pixels[i].A == 0 || !emissive(pixels[i])) continue;
            highlights[i] = pixels[i];
            pixels[i] = Color.Transparent;
        }
        body.SetData(pixels);
        var mask = new Texture2D(body.GraphicsDevice, body.Width, body.Height);
        mask.SetData(highlights);
        return mask;
    }

    internal static Texture2D MakeArrowSprite(GraphicsDevice device, Color fletching)
    {
        string[] rows =
        {
            "oo.........o..",
            "offooooooooso.",
            ".ofwwwwwwwmmmo",
            "offooooooooso.",
            "oo.........o.."
        };
        int width = rows[0].Length, height = rows.Length;
        var data = new Color[width * height];
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < width; x++)
                data[y * width + x] = rows[y][x] switch
                {
                    'o' => new Color(40, 28, 39),
                    'f' => fletching,
                    'w' => new Color(169, 108, 63),
                    'm' => new Color(211, 224, 239),
                    's' => new Color(148, 170, 192),
                    _ => Color.Transparent
                };
        var texture = new Texture2D(device, width, height);
        texture.SetData(data);
        return texture;
    }

    public void Dispose()
    {
        foreach (var atlas in playerAtlases.Values)
        {
            atlas.Body.Dispose();
            atlas.Weapon?.Dispose();
            atlas.Flash.Dispose();
        }
        foreach (var texture in chakramTextures.Values) texture.Dispose();
        chakramPulseMask?.Dispose();
        foreach (var sheet in peltastSheets.Values) sheet.Dispose();
        shieldFlashMask.Dispose();
        foreach (var spear in spearSprites) spear.Dispose();
        foreach (var sprite in arrowSprites)
            sprite.Dispose();
        foreach (var backdrop in backgrounds)
            backdrop.Dispose();
        lightingRenderer.Dispose();
        gateLantern.Dispose();
        bossGlass.Dispose();
        bellSwing.Dispose();
        bellCore.Dispose();
        metal.Dispose();
        sunSeal.Dispose();
        dawnRecovery.Dispose();
        bossDetails.Dispose();
        dawnFist.Dispose();
        oculus.Dispose();
        lanternMechanism.Dispose();
        collector.Dispose();
        colossus.Dispose();
        crusher.Dispose();
        breakable.Dispose();
        falling.Dispose();
        horizontalPlatform.Dispose();
        verticalPlatform.Dispose();
        glassPane.Dispose();
        oneWay.Dispose();
        jumpPad.Dispose();
        dust.Dispose();
        chalkPuff.Dispose();
        heelPuff.Dispose();
        chalkBloom.Dispose();
        chalkRoll.Dispose();
        DisposeCombatArt();
        pearl.Dispose();
        halfMoon.Dispose();
        ammoIcons.Dispose();
        feather.Dispose();
        flyer.Dispose();
        bellEye.Dispose();
        bellEyeIris.Dispose();
        archerBody.Dispose();
        archerBow.Dispose();
        armorArcherBody.Dispose();
        armorArcherBow.Dispose();
        bullet.Dispose();
        bulletCore.Dispose();
        solidTerrain.Dispose();
        radiance.Dispose();
        pixel.Dispose();
        batch.Dispose();
    }
}
