using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using Tower.Simulation;

namespace Tower.Presentation;

internal enum ArenaDisplay { Sprites, Overlay, Hitboxes }

internal sealed partial class ArenaView : IDisposable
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
}
