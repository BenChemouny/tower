using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Tower;

internal enum ArenaDisplay { Sprites, Overlay, Hitboxes }

internal sealed class ArenaView : IDisposable
{
    private readonly SpriteBatch batch;
    private readonly Texture2D pixel;
    private readonly Texture2D[] arrowSprites;
    private static readonly Color Accent = new(98, 224, 198);
    private static readonly Color Peer = new(252, 197, 124);
    private static readonly Color ForecastBody = new(220, 174, 255);
    private static readonly Color ForecastDamage = new(251, 153, 216);
    private static readonly Color ForecastPickup = new(166, 155, 247);

    public ArenaView(GraphicsDevice device)
    {
        batch = new SpriteBatch(device);
        pixel = new Texture2D(device, 1, 1);
        pixel.SetData(new[] { Color.White });
        arrowSprites = new Texture2D[CoopWorld.FirstFlyer];
        for (int owner = 0; owner < arrowSprites.Length; owner++)
            arrowSprites[owner] = MakeArrowSprite(device, ActorColor(owner));
    }

    public void Render(CoopWorld world, int localSlot, bool dark, Vector2? remotePosition, Matrix transform,
        ArenaDisplay display, CoopWorld forecast, ArenaFeedback feedback)
    {
        batch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: transform);
        DrawMatch(world, localSlot, dark, remotePosition, display, forecast, feedback);
        batch.End();
    }

    private void DrawMatch(CoopWorld world, int localSlot, bool dark, Vector2? remotePosition,
        ArenaDisplay display, CoopWorld forecast, ArenaFeedback feedback)
    {
        Box(0, 0, 320, 240, new Color(17, 15, 29));
        Box(5, 36, 114, 204, new Color(25, 20, 40));
        Box(200, 36, 116, 204, new Color(25, 20, 40));
        foreach (ArenaRect platform in world.Arena.Solids)
            Platform(platform, new Color(67, 53, 83), new Color(155, 123, 142));
        foreach (var ghost in world.Arena.OneWays)
            Platform(ghost, new Color(48, 95, 108), new Color(103, 180, 192));
        foreach (var pad in world.Arena.JumpPads)
            Platform(pad, new Color(75, 156, 106), new Color(132, 239, 134));
        foreach (var wings in world.Arena.Wings)
        {
            Box(wings.Center.X - 5, wings.Center.Y, 4, 3, Color.PaleGoldenrod);
            Box(wings.Center.X + 1, wings.Center.Y, 4, 3, Color.PaleGoldenrod);
        }
        for (int i = 0; i < world.Arena.Dynamic.Length; i++)
        {
            var tile = world.Tiles[i];
            if (tile.Mode == 3)
                continue;
            Color color = world.Arena.Dynamic[i].Kind switch
            {
                ArenaPieceKind.Breakable => new Color(163, 105, 195),
                ArenaPieceKind.Falling when tile.Mode == 1 && (tile.Timer / 3) % 2 == 0 => new Color(249, 178, 112),
                ArenaPieceKind.Falling => new Color(182, 111, 66),
                _ => new Color(80, 127, 179)
            };
            Platform(world.TileRect(i), color, Color.Lerp(color, Color.White, .35f));
        }

        if (dark)
            Box(0, 0, CoopWorld.Width, CoopWorld.Height, Color.Black * .82f);

        if (forecast != null)
        {
            DrawActors(forecast, localSlot, null, ArenaDisplay.Hitboxes, predicted: true);
            DrawArrows(forecast, ArenaDisplay.Hitboxes, predicted: true);
        }
        DrawActors(world, localSlot, remotePosition, display, feedback);
        DrawArrows(world, display, feedback);
        if (display != ArenaDisplay.Hitboxes)
            DrawParticles(feedback);
    }

    private void DrawActors(CoopWorld world, int localSlot, Vector2? remotePosition, ArenaDisplay display,
        ArenaFeedback feedback = null, bool predicted = false)
    {
        for (int i = 0; i < world.Actors.Length; i++)
        {
            var actor = world.Actors[i];
            CoopWorld.Actor pose = default;
            bool held = display != ArenaDisplay.Hitboxes && feedback != null && feedback.TryGetHeldPose(i, out pose);
            if (actor.Respawn == 0 || held)
                WrappedActor(world, i, localSlot, held ? null : remotePosition, display, predicted,
                    held ? pose : actor, feedback);
        }
    }

    private void DrawArrows(CoopWorld world, ArenaDisplay display, ArenaFeedback feedback = null, bool predicted = false)
    {
        for (int i = 0; i < world.Arrows.Length; i++)
        {
            var arrow = world.Arrows[i];
            if (arrow.Mode == 0)
                continue;
            if (display != ArenaDisplay.Hitboxes)
                DrawWrappedArrow(feedback?.DrawnArrow(i, arrow) ?? arrow, world.Tuning, drawSprite: true, predicted);
            if (display != ArenaDisplay.Sprites)
                DrawWrappedArrow(arrow, world.Tuning, drawSprite: false, predicted);
        }
    }

    private void DrawWrappedArrow(CoopWorld.Arrow arrow, GameplayTuning tuning, bool drawSprite, bool predicted)
    {
        var at = new Vector2(arrow.X / (float)CoopWorld.Scale, arrow.Y / (float)CoopWorld.Scale);
        float rotation = MathF.Atan2(arrow.Vy, arrow.Vx);
        float length = tuning.ArrowLengthPixels;
        float halfThickness = tuning.ArrowThicknessPixels / 2f;
        int margin = Math.Max(tuning.ArrowLengthPixels, tuning.ArrowThicknessPixels);
        for (int y = -CoopWorld.Height; y <= CoopWorld.Height; y += CoopWorld.Height)
            for (int x = -CoopWorld.Width; x <= CoopWorld.Width; x += CoopWorld.Width)
            {
                var position = at + new Vector2(x, y);
                if (position.X < -margin || position.X >= CoopWorld.Width + margin ||
                    position.Y < -margin || position.Y >= CoopWorld.Height + margin)
                    continue;
                if (drawSprite)
                    batch.Draw(arrowSprites[arrow.Owner], position, null, Color.White, rotation,
                        new Vector2(13, 3), new Vector2(length / 14f, halfThickness / 3f), SpriteEffects.None, 0);
                else
                {
                    Outline(position, -length * 13 / 14, -halfThickness, length, 2 * halfThickness,
                        predicted ? ForecastPickup : Color.LimeGreen, rotation);
                    Cross(position, predicted ? ForecastDamage : Color.OrangeRed, 1);
                }
            }
    }

    private void WrappedActor(CoopWorld world, int id, int localSlot, Vector2? remotePosition,
        ArenaDisplay display, bool predicted, CoopWorld.Actor pose, ArenaFeedback feedback)
    {
        var actor = world.Actors[id];
        Vector2 at = id == 1 - localSlot && remotePosition is { } position
            ? position
            : new Vector2(pose.X / (float)CoopWorld.Scale, pose.Y / (float)CoopWorld.Scale);
        for (int dy = -CoopWorld.Height; dy <= CoopWorld.Height; dy += CoopWorld.Height)
            for (int dx = -CoopWorld.Width; dx <= CoopWorld.Width; dx += CoopWorld.Width)
            {
                Vector2 drawn = new((int)at.X + dx, (int)at.Y + dy);
                if (display != ArenaDisplay.Hitboxes)
                    DrawActor(world, pose, id, localSlot, (int)drawn.X, (int)drawn.Y,
                        feedback?.GetScale(id) ?? Vector2.One, feedback?.IsFlashing(id) == true);
                if (display != ArenaDisplay.Sprites && actor.Respawn == 0)
                {
                    var simulated = new Vector2(actor.X / (float)CoopWorld.Scale + dx, actor.Y / (float)CoopWorld.Scale + dy);
                    DrawActorZones(world, id, actor, simulated, drawn, predicted);
                }
            }
    }

    private void DrawActor(CoopWorld world, CoopWorld.Actor a, int id, int localSlot, int x, int y, Vector2 scale, bool flash)
    {
        Color color = ActorColor(id);
        if (flash || a.Dash != 0)
            color = Color.White;
        int spriteScale = id == CoopWorld.Flying3 ? 3 : 1;
        if (CoopWorld.IsFlyer(id))
            Box(x - 6 * spriteScale, y - 7 * spriteScale, 12 * spriteScale, 3 * spriteScale, flash ? Color.White : color * .65f);
        int height = (int)MathF.Round(world.BodyHeight(id, a) * scale.Y);
        int width = (int)MathF.Round(world.BodyWidth(id) * scale.X);
        Box(x - width / 2, y - height, width, height, color);
        if (!flash)
            Box(x + (a.Facing - 1) * spriteScale, y - height + 2 * spriteScale, 2 * spriteScale, 2 * spriteScale, new Color(35, 24, 49));
        if (a.Shield != 0 && id != CoopWorld.Flying3)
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
        if (id < CoopWorld.FirstFlyer)
            DrawAmmo(x, y - height - (id == localSlot ? 13 : 9), a.Ammo, ActorColor(id));
        if (id == localSlot)
            Box(x - 2, y - height - 4, 4, 2, color);
        if (id == CoopWorld.Flying3)
            for (int i = 0; i <= a.Shield; i++)
                Box(x - (a.Shield * 5 + 3) / 2 + i * 5, y - height - 6, 3, 3, Color.Red);
    }

    private void DrawParticles(ArenaFeedback feedback)
    {
        foreach (var particle in feedback.Particles)
        {
            var (position, alpha) = feedback.Sample(particle);
            int x = ((int)MathF.Floor(position.X) % CoopWorld.Width + CoopWorld.Width) % CoopWorld.Width;
            int y = ((int)MathF.Floor(position.Y) % CoopWorld.Height + CoopWorld.Height) % CoopWorld.Height;
            var color = particle.Color * alpha;
            Box(x, y, particle.Size, particle.Size, color);
            bool wrapX = x + particle.Size > CoopWorld.Width;
            bool wrapY = y + particle.Size > CoopWorld.Height;
            if (wrapX)
                Box(x - CoopWorld.Width, y, particle.Size, particle.Size, color);
            if (wrapY)
                Box(x, y - CoopWorld.Height, particle.Size, particle.Size, color);
            if (wrapX && wrapY)
                Box(x - CoopWorld.Width, y - CoopWorld.Height, particle.Size, particle.Size, color);
        }
    }

    private void DrawActorZones(CoopWorld world, int id, CoopWorld.Actor actor, Vector2 simulated, Vector2 drawn,
        bool predicted)
    {
        float halfWidth = world.BodyWidth(id) / 2f;
        int height = world.BodyHeight(id, actor);
        int pad = world.Tuning.ArrowPickupPaddingPixels;
        int inset = CoopWorld.IsFlyer(id) ? 0 : world.Tuning.ArrowDamageInsetPixels;
        Outline(simulated, -halfWidth - pad, -height - pad, (halfWidth + pad) * 2, height + pad * 2,
            predicted ? ForecastPickup : Color.LimeGreen);
        Outline(simulated, -halfWidth, -height, halfWidth * 2, height, predicted ? ForecastBody : Color.Cyan);
        Outline(simulated, -halfWidth + inset, -height + inset, (halfWidth - inset) * 2, height - inset * 2,
            predicted ? ForecastDamage : Color.OrangeRed);
        if (predicted)
            return;
        Cross(drawn, Color.Magenta, 2);
        Cross(simulated, Color.White, 1);
        if (actor.Aiming != 0)
        {
            var origin = simulated - new Vector2(0, world.ArrowOriginHeight(id, actor));
            Stroke(origin, origin + new Vector2(actor.AimX, actor.AimY) * 14, Color.OrangeRed);
        }
    }

    private void Outline(Vector2 at, float x, float y, float width, float height, Color color, float angle = 0)
    {
        float sin = MathF.Sin(angle), cos = MathF.Cos(angle);
        Vector2 Corner(float a, float b) => at + new Vector2(a * cos - b * sin, a * sin + b * cos);
        var topLeft = Corner(x, y);
        var topRight = Corner(x + width, y);
        var bottomLeft = Corner(x, y + height);
        var bottomRight = Corner(x + width, y + height);
        Stroke(topLeft, topRight, color);
        Stroke(topRight, bottomRight, color);
        Stroke(bottomRight, bottomLeft, color);
        Stroke(bottomLeft, topLeft, color);
    }

    private void Cross(Vector2 p, Color color, float radius)
    {
        Stroke(p - Vector2.UnitX * radius, p + Vector2.UnitX * radius, color);
        Stroke(p - Vector2.UnitY * radius, p + Vector2.UnitY * radius, color);
    }

    private void Stroke(Vector2 from, Vector2 to, Color color)
    {
        Vector2 delta = to - from;
        if (delta != Vector2.Zero)
            batch.Draw(pixel, from, null, color, MathF.Atan2(delta.Y, delta.X), new Vector2(0, .5f),
                new Vector2(delta.Length(), .5f), SpriteEffects.None, 0);
    }

    private void DrawAmmo(int x, int y, int ammo, Color color)
    {
        for (int i = 0; i < ammo; i++)
        {
            int at = x - ammo * 2 + i * 4;
            Box(at, y + 1, 3, 5, Color.Black);
            Box(at + 1, y, 1, 4, Color.White);
            Box(at, y + 4, 3, 1, color);
        }
    }

    private static Color ActorColor(int id) => id switch
    {
        0 => Accent,
        1 => Peer,
        CoopWorld.GroundEnemy => new Color(236, 64, 74),
        _ => new Color(236, 148, 92)
    };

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
        foreach (var sprite in arrowSprites)
            sprite.Dispose();
        pixel.Dispose();
        batch.Dispose();
    }
}
