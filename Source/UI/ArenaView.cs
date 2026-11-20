using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Tower;

internal sealed class ArenaView : IDisposable
{
    private readonly SpriteBatch batch;
    private readonly Texture2D pixel;
    private readonly Texture2D arrowSprite;
    private static readonly Color Accent = new(98, 224, 198);
    private static readonly Color Peer = new(252, 197, 124);

    public ArenaView(GraphicsDevice device)
    {
        batch = new SpriteBatch(device);
        pixel = new Texture2D(device, 1, 1);
        pixel.SetData(new[] { Color.White });
        arrowSprite = MakeArrowSprite(device);
    }

    public void Render(CoopWorld world, int localSlot, bool dark, Vector2? remotePosition, Matrix transform)
    {
        batch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: transform);
        DrawMatch(world, localSlot, dark, remotePosition);
        batch.End();
    }

    private void DrawMatch(CoopWorld world, int localSlot, bool dark, Vector2? remotePosition)
    {
        Box(0, 0, 320, 240, new Color(17, 15, 29));
        Box(5, 36, 114, 204, new Color(25, 20, 40));
        Box(200, 36, 116, 204, new Color(25, 20, 40));
        foreach (ArenaRect platform in CoopWorld.Platforms)
            Platform(platform, new Color(67, 53, 83), new Color(155, 123, 142));
        Platform(CoopWorld.Ghost, new Color(48, 95, 108), new Color(103, 180, 192));

        Platform(CoopWorld.JumpPad, new Color(75, 156, 106), new Color(132, 239, 134));
        var wings = CoopWorld.WingsPickup;
        Box(wings.Center.X - 5, wings.Center.Y, 4, 3, Color.PaleGoldenrod);
        Box(wings.Center.X + 1, wings.Center.Y, 4, 3, Color.PaleGoldenrod);
        for (int i = 0; i < world.Tiles.Length; i++)
        {
            var tile = world.Tiles[i];
            if (tile.Mode == 3)
                continue;
            Color color = i == 1 ? new Color(163, 105, 195) :
                tile.Mode == 1 && (tile.Timer / 3) % 2 == 0 ? new Color(249, 178, 112) : new Color(182, 111, 66);
            Platform(world.TileRect(i), color, Color.Lerp(color, Color.White, .35f));
        }

        if (dark)
            Box(0, 0, CoopWorld.Width, CoopWorld.Height, Color.Black * .82f);

        for (int i = 0; i < world.Actors.Length; i++)
            if (world.Actors[i].Respawn == 0)
                WrappedActor(world, i, localSlot, remotePosition);

        foreach (var arrow in world.Arrows)
        {
            if (arrow.Mode == 0)
                continue;
            var color = arrow.Harmless > 0 ? new Color(185, 185, 195) :
                arrow.Owner < 2 ? Color.White : new Color(255, 167, 136);
            var tuning = world.Tuning;
            var size = new Vector2(tuning.ArrowLengthPixels / 14f, tuning.ArrowThicknessPixels / 6f);
            var at = new Vector2(arrow.X / (float)CoopWorld.Scale, arrow.Y / (float)CoopWorld.Scale);
            float rotation = MathF.Atan2(arrow.Vy, arrow.Vx);
            int margin = Math.Max(tuning.ArrowLengthPixels, tuning.ArrowThicknessPixels);
            for (int y = -CoopWorld.Height; y <= CoopWorld.Height; y += CoopWorld.Height)
                for (int x = -CoopWorld.Width; x <= CoopWorld.Width; x += CoopWorld.Width)
                {
                    var position = at + new Vector2(x, y);
                    if (position.X >= -margin && position.X < CoopWorld.Width + margin &&
                        position.Y >= -margin && position.Y < CoopWorld.Height + margin)
                        batch.Draw(arrowSprite, position, null, color, rotation, new Vector2(13, 3), size,
                            SpriteEffects.None, 0);
                }
        }

    }

    private void WrappedActor(CoopWorld world, int id, int localSlot, Vector2? remotePosition)
    {
        var actor = world.Actors[id];
        Vector2 at = id == 1 - localSlot && remotePosition is { } position
            ? position
            : new Vector2(actor.X / (float)CoopWorld.Scale, actor.Y / (float)CoopWorld.Scale);
        for (int dy = -CoopWorld.Height; dy <= CoopWorld.Height; dy += CoopWorld.Height)
            for (int dx = -CoopWorld.Width; dx <= CoopWorld.Width; dx += CoopWorld.Width)
                DrawActor(world, actor, id, localSlot, (int)at.X + dx, (int)at.Y + dy);
    }

    private void DrawActor(CoopWorld world, CoopWorld.Actor a, int id, int localSlot, int x, int y)
    {
        Color color = id switch
        {
            0 => Accent,
            1 => Peer,
            CoopWorld.GroundEnemy => new Color(236, 64, 74),
            _ => new Color(236, 148, 92)
        };
        if (a.Dash != 0)
            color = Color.White;
        if (CoopWorld.IsFlyer(id))
            Box(x - 6, y - 7, 12, 3, color * .65f);
        int height = world.BodyHeight(id, a);
        int width = world.BodyWidth(id);
        Box(x - width / 2, y - height, width, height, color);
        Box(x + a.Facing - 1, y - height + 2, 2, 2, new Color(35, 24, 49));
        if (a.Shield != 0)
        {
            Box(x - width / 2 - 1, y - height, 1, height, Color.LightSkyBlue);
            Box(x - width / 2 + width, y - height, 1, height, Color.LightSkyBlue);
        }
        if (a.Aiming != 0)
        {
            int aimX = x + a.AimX * 14, aimY = y - world.ArrowOriginHeight(id, a) + a.AimY * 14;
            Box(aimX - 2, aimY, 5, 1, Color.White);
            Box(aimX, aimY - 2, 1, 5, Color.White);
        }
        if (id == localSlot)
            Box(x - 2, y - height - 4, 4, 2, color);
    }

    private static Texture2D MakeArrowSprite(GraphicsDevice device)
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
                    'f' => new Color(201, 111, 74),
                    'w' => new Color(169, 108, 63),
                    'm' => new Color(211, 224, 239),
                    's' => new Color(148, 170, 192),
                    _ => Color.Transparent
                };
        var texture = new Texture2D(device, 14, 6);
        texture.SetData(data);
        return texture;
    }

    private void Platform(ArenaRect platform, Color color, Color rim)
    {
        for (int y = platform.Top; y < platform.Bottom; y += CoopWorld.TileSize)
            for (int x = platform.Left; x < platform.Right; x += CoopWorld.TileSize)
            {
                int width = Math.Min(CoopWorld.TileSize, platform.Right - x);
                int height = Math.Min(CoopWorld.TileSize, platform.Bottom - y);
                Box(x, y, width, height, color * .68f);
                Box(x, y, width - 1, height - 1, color);
                Box(x + 1, y + 1, width - 3, 1, y == platform.Top ? rim : color * .88f);
            }
    }
    private void Box(int x, int y, int w, int h, Color color) =>
        batch.Draw(pixel, new Rectangle(x, y, w, h), color);

    public void Dispose()
    {
        arrowSprite.Dispose();
        pixel.Dispose();
        batch.Dispose();
    }
}
