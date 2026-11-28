using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Tower;

internal enum ArenaDisplay { Sprites, Overlay, Hitboxes }

internal sealed class ArenaView : IDisposable
{
    private readonly SpriteBatch batch;
    private readonly Texture2D pixel, ground, tintedGround, feather, flyer, bellEye, bullet, dust, jumpPad, oneWay, breakableCracks;
    private readonly Texture2D[] arrowSprites;
    private const int FeatherFrameCount = 4, FeatherFrameTicks = 10;
    private const int FlyerCellSize = 32, FlyerFlightFrames = 6;
    private const int FlyerShootStart = 7;
    internal static readonly Color BulletColor = new(255, 128, 147);
    internal static readonly Color MoonGlassColor = new(139, 173, 245);
    internal static readonly Color CrusherColor = new(178, 78, 95);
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
        Box(0, 0, CoopWorld.Width, CoopWorld.Height, new Color(17, 15, 29));
        Box(5, 36, 114, 204, new Color(25, 20, 40));
        Box(CoopWorld.Width - 120, 36, 116, 204, new Color(25, 20, 40));
        foreach (ArenaRect platform in world.Arena.Solids)
            Platform(platform, ground, Color.White);
        foreach (var platform in world.Arena.OneWays)
            DrawOneWay(platform);
        foreach (var glass in world.Arena.MoonGlass)
            DrawMoonGlass(glass);
        for (int i = 0; i < world.Arena.JumpPads.Length; i++)
            if (world.HasJumpPad(i))
                DrawJumpPad(world.Arena.JumpPads[i].Bounds, feedback.JumpPadFrame(i));
        int featherWidth = feather.Width / FeatherFrameCount;
        int featherFrame = world.Tick / FeatherFrameTicks % FeatherFrameCount;
        var featherSource = new Rectangle(featherFrame * featherWidth, 0, featherWidth, feather.Height);
        for (int i = 0; i < world.Arena.Wings.Length; i++)
        {
            if (!world.HasFeather(i))
                continue;
            var wings = world.Arena.Wings[i].Bounds;
            batch.Draw(feather, new Vector2(wings.Center.X - featherWidth / 2, wings.Center.Y - feather.Height / 2),
                featherSource, Color.White);
        }
        for (int i = 0; i < world.Arena.Dynamic.Length; i++)
        {
            var tile = world.Tiles[i];
            if (tile.Mode == 3)
                continue;
            var kind = world.Arena.Dynamic[i].Kind;
            bool warning = kind == ArenaPieceKind.Crusher && tile.Crusher == CoopWorld.CrusherPhase.Warning;
            float pulse = warning ? CrusherWarningPulse(tile.Timer, world.Tuning.Tiles.Crusher.WarningTicks) : 0;
            if (warning)
                DrawCrusherWarning(world.CrusherLane(i), tile.Timer, pulse);
            Color color = kind switch
            {
                ArenaPieceKind.Breakable => new Color(163, 105, 195),
                ArenaPieceKind.Falling when tile.Mode == 1 && (tile.Timer / 3) % 2 == 0 => new Color(249, 178, 112),
                ArenaPieceKind.Falling => new Color(182, 111, 66),
                ArenaPieceKind.Crusher when warning => Color.Lerp(CrusherColor, new Color(255, 208, 124), .35f + .65f * pulse),
                ArenaPieceKind.Crusher when tile.Crusher == CoopWorld.CrusherPhase.Slamming => new Color(250, 126, 102),
                ArenaPieceKind.Crusher => CrusherColor,
                _ => new Color(80, 127, 179)
            };
            Platform(world.TileRect(i), tintedGround, color, kind == ArenaPieceKind.Breakable ? tile.BreakHits : 0);
        }

        if (dark)
            Box(0, 0, CoopWorld.Width, CoopWorld.Height, Color.Black * .82f);

        if (forecast != null)
        {
            DrawActors(forecast, localSlot, null, ArenaDisplay.Hitboxes, predicted: true);
            DrawArrows(forecast, ArenaDisplay.Hitboxes, predicted: true);
            DrawBullets(forecast, ArenaDisplay.Hitboxes, predicted: true);
        }
        DrawActors(world, localSlot, remotePosition, display, feedback);
        DrawArrows(world, display, feedback);
        DrawBullets(world, display);
        if (display != ArenaDisplay.Hitboxes)
            DrawParticles(feedback);
    }

    private void DrawMoonGlass(ArenaRect glass)
    {
        Box(glass.X, glass.Y, glass.Width, glass.Height, MoonGlassColor * .22f);
        var edge = MoonGlassColor * .8f;
        Box(glass.Left, glass.Top, glass.Width, 1, edge);
        Box(glass.Left, glass.Bottom - 1, glass.Width, 1, edge);
        Box(glass.Left, glass.Top, 1, glass.Height, edge);
        Box(glass.Right - 1, glass.Top, 1, glass.Height, edge);
        for (int y = glass.Top + 3; y < glass.Bottom - 1; y += CoopWorld.TileSize)
            for (int x = glass.Left + 3; x + 1 < glass.Right - 1; x += CoopWorld.TileSize)
            {
                Box(x + 1, y - 1, 1, 1, edge);
                Box(x, y, 1, 1, edge);
            }
    }

    private static float CrusherWarningPulse(int remaining, int duration)
    {
        int elapsed = Math.Max(0, duration - remaining);
        float progress = elapsed / (float)Math.Max(1, duration);
        // Increase the pulse rate over the countdown while keeping the phase continuous.
        float cycles = elapsed * (.055f + .05f * progress);
        return .5f + .5f * MathF.Cos(MathF.Tau * cycles);
    }

    private void DrawCrusherWarning(ArenaRect lane, int timer, float pulse)
    {
        if (lane.Height <= 0)
            return;
        var color = new Color(255, 181, 105);
        Box(lane.X, lane.Y, lane.Width, lane.Height, color * (.10f + pulse * .07f));
        var marker = color * (.6f + pulse * .4f);
        for (int y = lane.Top + timer % 5; y < lane.Bottom; y += 5)
        {
            Box(lane.Left, y, 1, 1, marker);
            Box(lane.Right - 1, y, 1, 1, marker);
        }
    }

    private void DrawActors(CoopWorld world, int localSlot, Vector2? remotePosition, ArenaDisplay display,
        ArenaFeedback feedback = null, bool predicted = false)
    {
        for (int i = 0; i < world.Actors.Length; i++)
        {
            var actor = world.Actors[i];
            CoopWorld.Actor pose = default;
            bool held = display != ArenaDisplay.Hitboxes && feedback != null && feedback.TryGetHeldPose(i, out pose);
            if (actor.Respawn != 0 && i >= CoopWorld.PlayerCapacity && display != ArenaDisplay.Hitboxes &&
                feedback != null && feedback.TryGetEnemyDefeatPose(i, out var defeated))
            {
                pose = defeated;
                held = true;
            }
            held &= pose.Generation == actor.Generation;
            if (actor.Respawn == 0 || held || display != ArenaDisplay.Hitboxes && world.BellEyeDeathFrame(actor) >= 0)
                WrappedActor(world, i, localSlot, held ? null : remotePosition, display, predicted,
                    held ? pose : actor, feedback);
        }
    }

    private void DrawBullets(CoopWorld world, ArenaDisplay display, bool predicted = false)
    {
        foreach (var shot in world.Bullets)
        {
            if (shot.Expires == 0)
                continue;
            var center = new Vector2(shot.X / CoopWorld.Scale, shot.Y / CoopWorld.Scale);
            for (int dy = -CoopWorld.Height; dy <= CoopWorld.Height; dy += CoopWorld.Height)
                for (int dx = -CoopWorld.Width; dx <= CoopWorld.Width; dx += CoopWorld.Width)
                {
                    var at = center + new Vector2(dx, dy);
                    if (display != ArenaDisplay.Hitboxes)
                        batch.Draw(bullet, at - new Vector2(bullet.Width / 2, bullet.Height / 2), BulletColor);
                    if (display != ArenaDisplay.Sprites)
                        Cross(at, predicted ? ForecastDamage : BulletColor, 1);
                }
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
                DrawWrappedArrow(feedback?.DrawnArrow(i, arrow) ?? arrow, world, drawSprite: true, predicted);
            if (display != ArenaDisplay.Sprites)
                DrawWrappedArrow(arrow, world, drawSprite: false, predicted);
        }
    }

    private void DrawWrappedArrow(CoopWorld.Arrow arrow, CoopWorld world, bool drawSprite, bool predicted)
    {
        var tuning = world.Tuning;
        var at = new Vector2(arrow.X / (float)CoopWorld.Scale, arrow.Y / (float)CoopWorld.Scale);
        float rotation = MathF.Atan2(arrow.Vy, arrow.Vx);
        if (drawSprite && arrow.Mode == 1 && arrow.Ricochet == 4)
            rotation += Math.Clamp(world.ActionTick - arrow.ImpactHoldUntil + 1, 0, 12) * MathHelper.Pi / 6;
        float length = tuning.Arrows.ArrowLengthPixels;
        float halfThickness = tuning.Arrows.ArrowThicknessPixels / 2f;
        int margin = Math.Max(tuning.Arrows.ArrowLengthPixels, tuning.Arrows.ArrowThicknessPixels);
        for (int y = -CoopWorld.Height; y <= CoopWorld.Height; y += CoopWorld.Height)
            for (int x = -CoopWorld.Width; x <= CoopWorld.Width; x += CoopWorld.Width)
            {
                var position = at + new Vector2(x, y);
                if (position.X < -margin || position.X >= CoopWorld.Width + margin ||
                    position.Y < -margin || position.Y >= CoopWorld.Height + margin)
                    continue;
                if (drawSprite)
                    batch.Draw(arrowSprites[Math.Min(arrow.Owner, CoopWorld.PlayerCapacity)], position, null, Color.White, rotation,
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
        float alpha = SpawnOpacity(world.Tick, id, actor);
        Vector2 at = id == 1 - localSlot && remotePosition is { } position
            ? position
            : new Vector2(pose.X / (float)CoopWorld.Scale, pose.Y / (float)CoopWorld.Scale);
        for (int dy = -CoopWorld.Height; dy <= CoopWorld.Height; dy += CoopWorld.Height)
            for (int dx = -CoopWorld.Width; dx <= CoopWorld.Width; dx += CoopWorld.Width)
            {
                Vector2 drawn = new((int)at.X + dx, (int)at.Y + dy);
                if (display != ArenaDisplay.Hitboxes && pose.Kind == ArenaPieceKind.Flyer)
                    DrawFlyer(world, id, pose, drawn, alpha);
                else if (display != ArenaDisplay.Hitboxes && pose.Kind == ArenaPieceKind.BellEye)
                    DrawBellEye(world, id, pose, drawn, alpha);
                else if (display != ArenaDisplay.Hitboxes)
                    DrawActor(world, pose, id, localSlot, (int)drawn.X, (int)drawn.Y,
                        feedback?.GetScale(id) ?? Vector2.One, feedback?.IsFlashing(id) == true, alpha);
                if (display != ArenaDisplay.Sprites && world.IsTangible(id))
                {
                    var simulated = new Vector2(actor.X / (float)CoopWorld.Scale + dx, actor.Y / (float)CoopWorld.Scale + dy);
                    DrawActorZones(world, id, actor, simulated, drawn, predicted);
                }
            }
    }

    private static float SpawnOpacity(int tick, int id, CoopWorld.Actor actor)
    {
        if (id < CoopWorld.PlayerCapacity || actor.Respawn != 0 || tick >= actor.SpawnUntil)
            return 1f;

        int duration = actor.SpawnUntil - actor.SpawnStart;
        int slot = id - CoopWorld.PlayerCapacity;
        int stagger = (int)((5L * slot + 3L * actor.Generation) % 7);
        int delay = stagger * Math.Min(18, duration / 4) / 6;
        return Math.Clamp((tick - actor.SpawnStart - delay) / (float)(duration - delay), 0f, 1f);
    }

    private void DrawFlyer(CoopWorld world, int id, CoopWorld.Actor pose, Vector2 position, float alpha)
    {
        int shotFrame = pose.Health > 0 ? world.FlyerShotFrame(pose) : -1;
        int frame = shotFrame >= 0 ? FlyerShootStart + shotFrame : FlyerFlightFrame(world.Tick, id, pose);
        int columns = flyer.Width / FlyerCellSize;
        var source = new Rectangle(frame % columns * FlyerCellSize, frame / columns * FlyerCellSize,
            FlyerCellSize, FlyerCellSize);
        // The sheet faces left. The shared pivot keeps the eye near the center of the collision body.
        var facing = pose.Facing > 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
        batch.Draw(flyer, position, source, Color.White * alpha, 0, new Vector2(16, 18), 1, facing, 0);
    }

    private void DrawBellEye(CoopWorld world, int id, CoopWorld.Actor pose, Vector2 position, float alpha)
    {
        const int cellWidth = 56, cellHeight = 52;
        const int shootStart = CoopWorld.BellEyeIdleFrames;
        const int hurtStart = shootStart + CoopWorld.BellEyeShootFrames;
        const int deathStart = hurtStart + CoopWorld.BellEyeHurtFrames;
        int death = world.BellEyeDeathFrame(pose);
        int hurt = world.BellEyeHurtFrame(pose);
        int shoot = world.BellEyeShootFrame(pose);
        int idle = (int)((world.ActionTick / CoopWorld.BellEyeFrameTicks + 11L * id + 7L * pose.Generation) %
            CoopWorld.BellEyeIdleFrames);
        int frame = death >= 0 ? deathStart + death : hurt >= 0 ? hurtStart + hurt :
            shoot >= 0 ? shootStart + shoot : idle;
        int columns = bellEye.Width / cellWidth;
        var source = new Rectangle(frame % columns * cellWidth, frame / columns * cellHeight, cellWidth, cellHeight);
        // The exposed eye ends at the simulation's bottom edge in the neutral pose.
        Color color = hurt == 0 || death == 0 ? new Color(255, 170, 145) : Color.White;
        batch.Draw(bellEye, position, source, color * alpha, 0, new Vector2(28, 44), 1, SpriteEffects.None, 0);
        if (death < 0)
            for (int i = 0; i < pose.Health; i++)
                Box((int)position.X - (pose.Health * 5 - 2) / 2 + i * 5, (int)position.Y - 44, 3, 2, BulletColor * alpha);
    }

    private static int FlyerFlightFrame(int tick, int id, CoopWorld.Actor pose)
    {
        const int cycle = 2 * (FlyerFlightFrames - 1);
        int slot = id - CoopWorld.PlayerCapacity;
        // Stable across rollback and replay. Reusing a slot starts the next Flyer at a different phase.
        int frameTicks = 4 + (int)((slot + (long)pose.Generation) % 3);
        long offsetTicks = 19L * slot + 7L * pose.Generation;
        int phase = (int)((Math.Max(0, tick - pose.SpawnStart) + offsetTicks) / frameTicks % cycle);
        return Math.Min(phase, cycle - phase);
    }

    private void DrawActor(CoopWorld world, CoopWorld.Actor a, int id, int localSlot, int x, int y, Vector2 scale, bool flash, float alpha)
    {
        Color color = ActorColor(id, a.Kind);
        if (flash || a.Dash != 0)
            color = Color.White;
        color *= alpha;
        int height = (int)MathF.Round(world.BodyHeight(id, a) * scale.Y);
        int width = (int)MathF.Round(world.BodyWidth(id) * scale.X);
        Box(x - width / 2, y - height, width, height, color);
        if (!flash)
            Box(x + a.Facing - 1, y - height + 2, 2, 2, new Color(35, 24, 49) * alpha);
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
        if (alpha == 1f && !CoopWorld.IsFlyer(a.Kind))
            DrawAmmo(x, y - height - (id == localSlot ? 13 : 9), a.Ammo, ActorColor(id, a.Kind));
        if (id == localSlot)
            Box(x - 2, y - height - 4, 4, 2, color);
    }

    private void DrawParticles(ArenaFeedback feedback)
    {
        foreach (var particle in feedback.Particles)
        {
            var (position, alpha) = feedback.Sample(particle);
            int x = ((int)MathF.Floor(position.X) % CoopWorld.Width + CoopWorld.Width) % CoopWorld.Width;
            int y = ((int)MathF.Floor(position.Y) % CoopWorld.Height + CoopWorld.Height) % CoopWorld.Height;
            var color = particle.Color * alpha;
            var texture = particle.Dust ? dust : pixel;
            void DrawAt(int drawX, int drawY) =>
                batch.Draw(texture, new Rectangle(drawX, drawY, particle.Size, particle.Size), color);
            DrawAt(x, y);
            bool wrapX = x + particle.Size > CoopWorld.Width;
            bool wrapY = y + particle.Size > CoopWorld.Height;
            if (wrapX)
                DrawAt(x - CoopWorld.Width, y);
            if (wrapY)
                DrawAt(x, y - CoopWorld.Height);
            if (wrapX && wrapY)
                DrawAt(x - CoopWorld.Width, y - CoopWorld.Height);
        }
    }

    private void DrawActorZones(CoopWorld world, int id, CoopWorld.Actor actor, Vector2 simulated, Vector2 drawn,
        bool predicted)
    {
        float halfWidth = world.BodyWidth(id) / 2f;
        int height = world.BodyHeight(id, actor);
        int pad = world.Tuning.Arrows.ArrowPickupPaddingPixels;
        int inset = CoopWorld.IsFlyer(actor.Kind) ? 0 : world.Tuning.Arrows.ArrowDamageInsetPixels;
        Outline(simulated, -halfWidth - pad, -height - pad, (halfWidth + pad) * 2, height + pad * 2,
            predicted ? ForecastPickup : Color.LimeGreen);
        Outline(simulated, -halfWidth, -height, halfWidth * 2, height, predicted ? ForecastBody : Color.Cyan);
        if (actor.Kind == ArenaPieceKind.BellEye)
        {
            int bevel = CoopWorld.BellEyeWeakBevelPixels;
            int halfEye = CoopWorld.BellEyeWeakWidth / 2;
            Box((int)simulated.X - halfEye - bevel, (int)simulated.Y - bevel,
                (halfEye + bevel) * 2, bevel, (predicted ? ForecastDamage : Color.OrangeRed) * .45f);
            Box((int)simulated.X - CoopWorld.BellEyeWeakWidth / 2, (int)simulated.Y - 1,
                CoopWorld.BellEyeWeakWidth, 1, predicted ? ForecastDamage : Color.OrangeRed);
        }
        else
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

    internal static Color ActorColor(int id, ArenaPieceKind kind = ArenaPieceKind.Archer) => id switch
    {
        0 => Accent,
        1 => Peer,
        2 => new Color(151, 163, 255),
        3 => new Color(249, 145, 215),
        _ when kind == ArenaPieceKind.Archer => new Color(236, 64, 74),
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

    private void DrawOneWay(ArenaRect platform)
    {
        int height = Math.Min(oneWay.Height, platform.Height);
        for (int x = platform.Left; x < platform.Right; x += oneWay.Width)
        {
            int width = Math.Min(oneWay.Width, platform.Right - x);
            batch.Draw(oneWay, new Rectangle(x, platform.Top, width, height),
                new Rectangle(0, 0, width, height), Color.White);
        }
    }

    private void DrawJumpPad(ArenaRect pad, int frame)
    {
        const int frameHeight = 6;
        for (int x = pad.Left; x < pad.Right; x += CoopWorld.TileSize)
        {
            int width = Math.Min(CoopWorld.TileSize, pad.Right - x);
            var source = new Rectangle(frame * CoopWorld.TileSize, 0, width, frameHeight);
            batch.Draw(jumpPad, new Rectangle(x, pad.Bottom - frameHeight, width, frameHeight), source, Color.White);
        }
    }

    private void Platform(ArenaRect platform, Texture2D art, Color tint, int cracks = 0)
    {
        for (int y = platform.Top; y < platform.Bottom; y += CoopWorld.TileSize)
            for (int x = platform.Left; x < platform.Right; x += CoopWorld.TileSize)
            {
                int width = Math.Min(CoopWorld.TileSize, platform.Right - x);
                int height = Math.Min(CoopWorld.TileSize, platform.Bottom - y);
                var source = new Rectangle(0, 0, width, height);
                var destination = new Rectangle(x, y, width, height);
                batch.Draw(art, destination, source, tint);
                if (cracks > 0)
                {
                    source.X = (Math.Min(cracks, 2) - 1) * CoopWorld.TileSize;
                    batch.Draw(breakableCracks, destination, source, Color.White);
                }
            }
    }
    private void Box(int x, int y, int w, int h, Color color) =>
        batch.Draw(pixel, new Rectangle(x, y, w, h), color);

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
