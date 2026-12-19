using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Presentation;

internal enum ArenaDisplay { Sprites, Overlay, Hitboxes }

internal sealed partial class ArenaView : IDisposable
{
    private readonly SpriteBatch batch;
    private readonly ArenaLightingRenderer lightingRenderer;
    private readonly Texture2D gateLantern, bellEyeIris, bulletCore;
    private readonly Texture2D pixel, feather, flyer, bellEye, bullet, dust, chalkPuff, heelPuff, chalkBloom, chalkRoll;
    private readonly Texture2D solidTerrain, oneWay, glassPane, jumpPad, horizontalPlatform, verticalPlatform, falling, breakable, crusher;
    private readonly Texture2D[] backgrounds;
    private readonly Color[] groundArt;
    private ArenaDefinition solidTerrainArena;
    private readonly Texture2D[] arrowSprites;
    private readonly Texture2D halfMoon, ammoIcons;
    private readonly Texture2D pearl;
    internal const int PickupFrames = 24;
    internal static Rectangle PickupSource(int frame) => new(frame * 15, 0, 15, 17);
    internal Texture2D PickupArt(ArenaPieceKind kind) => kind switch
    {
        ArenaPieceKind.Feather => feather,
        ArenaPieceKind.Barrier => pearl,
        _ => null
    };
    private const int FlyerCellSize = 32, FlyerFlightFrames = 6;
    private const int FlyerShootStart = 7;
    internal static readonly Color BulletColor = new(255, 128, 147);
    internal static readonly Color MovementGhostColor = new(213, 176, 255);
    private static readonly Color Accent = new(98, 224, 198);
    private static readonly Color Peer = new(252, 197, 124);
    private static readonly Color ForecastBody = new(220, 174, 255);
    private static readonly Color ForecastDamage = new(251, 153, 216);
    private static readonly Color ForecastPickup = new(166, 155, 247);

    private void BakeGround(ReadOnlySpan<ArenaPiece> pieces)
    {
        var colors = SolidTerrainArt.Bake(pieces, groundArt, out var materials);
        solidTerrain.SetData(colors);
        lightingRenderer.Ground.SetTerrain(colors, materials);
    }

    public void Render(CoopWorld world, int localSlot, bool dark, Vector2? remotePosition, Matrix transform,
        ArenaDisplay display, CoopWorld forecast, ArenaFeedback feedback, CoopWorld demo, ArenaBackdrop backdrop,
        LightingScene scene = null, LightingView lighting = LightingView.Original, bool effects = true, bool resultConfirmed = false)
    {
        for (int i = 0; i < world.PlayerCount; i++)
            if (PlayerLooks[i].HasValue || world.UsesPeltast(i) || world.UsesChakram(i))
                playerMotion[i].Track(world, i);
        if (solidTerrainArena != world.Arena)
        {
            BakeGround(world.Arena.Pieces);
            solidTerrainArena = world.Arena;
        }
        if (lighting != LightingView.Original)
            lightingRenderer.Prepare(scene, world.Arena.Solids, world);
        bossFilm = feedback.Bosses;
        var destination = new Rectangle(0, 0, CoopWorld.Width, CoopWorld.Height);
        if (effects && display == ArenaDisplay.Sprites && lighting != LightingView.LightingOnly)
            FrameBoss(world, resultConfirmed, ref transform, ref destination);
        batch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: transform);
        batch.Draw(backgrounds[(int)backdrop], destination, Color.White);
        if (lighting == LightingView.LightingOnly)
            lightingRenderer.Draw(batch, lighting);
        else
            DrawMatch(world, localSlot, dark, remotePosition, display, forecast, feedback, demo, lighting, effects);
        batch.End();
        if (lighting != LightingView.LightingOnly && display != ArenaDisplay.Hitboxes)
            DrawBossHud(world);
    }

    private void DrawMatch(CoopWorld world, int localSlot, bool dark, Vector2? remotePosition,
        ArenaDisplay display, CoopWorld forecast, ArenaFeedback feedback, CoopWorld demo, LightingView lighting, bool effects)
    {
        if (lighting == LightingView.Final) lightingRenderer.Ground.DrawShadows(batch);
        DrawGuardian(world, display, background: true);
        batch.Draw(solidTerrain, Vector2.Zero, Color.White);
        foreach (var platform in world.Arena.OneWays)
            DrawOneWay(platform);
        foreach (var glass in world.Arena.Glass)
            DrawGlass(glass);
        for (int i = 0; i < world.Arena.JumpPads.Length; i++)
            if (world.HasJumpPad(i))
                DrawJumpPad(world.Arena.JumpPads[i].Bounds, feedback.JumpPadFrame(i));
        int pickupFrame = world.Tick / 6 % PickupFrames;
        for (int i = 0; i < world.Arena.Feathers.Length; i++)
            if (world.HasFeather(i))
                DrawPickup(feather, world.Arena.Feathers[i].Bounds, pickupFrame);
        for (int i = 0; i < world.Arena.Barriers.Length; i++)
            if (world.HasBarrier(i))
                DrawPickup(pearl, world.Arena.Barriers[i].Bounds, pickupFrame);
        for (int i = 0; i < world.Arena.Dynamic.Length; i++)
        {
            var tile = world.Tiles[i];
            if (tile.Mode == 3)
                continue;
            var kind = world.Arena.Dynamic[i].Kind;
            var bounds = world.TileRect(i);
            if (kind == ArenaPieceKind.Crusher && tile.Crusher == CoopWorld.CrusherPhase.Warning)
            {
                float pulse = CrusherWarningPulse(tile.Timer, world.Tuning.Tiles.Crusher.WarningTicks);
                DrawCrusherWarning(world.CrusherLane(i), tile.Timer, pulse);
                DrawTiled(bounds, crusher);
                DrawTiled(bounds, crusher, frame: 1, opacity: .35f + .65f * pulse);
                continue;
            }
            int frame = kind switch
            {
                ArenaPieceKind.BreakableBlock => Math.Min(tile.BreakHits, 2),
                ArenaPieceKind.FallingPlatform => tile.Mode == 1 && (tile.Timer / 3) % 2 == 0 ? 1 : 0,
                ArenaPieceKind.Crusher => tile.Crusher == CoopWorld.CrusherPhase.Slamming ? 2 : 0,
                _ => 0
            };
            DrawTiled(bounds, DynamicArt(kind), frame);
        }

        if (lighting == LightingView.Final)
            lightingRenderer.Draw(batch, lighting);
        if (effects && display != ArenaDisplay.Hitboxes) DrawAtmosphere(world);
        if (display != ArenaDisplay.Hitboxes)
            DrawActors(world, localSlot, remotePosition, display, feedback, shadowsOnly: true);
        foreach (var prop in world.Arena.Pieces)
        {
            if (prop.Kind != ArenaPieceKind.GateLantern) continue;
            var at = new Point(prop.Bounds.X, prop.Bounds.Y);
            if (prop.MountSlot is int mount && !ArenaLightingRenderer.FollowPlatform(world, mount, ref at)) continue;
            DrawLantern(at.X, at.Y);
        }
        if (dark)
            Box(0, 0, CoopWorld.Width, CoopWorld.Height, Color.Black * .82f);

        if (forecast != null)
        {
            DrawActors(forecast, localSlot, null, ArenaDisplay.Hitboxes, predicted: true);
            DrawArrows(forecast, ArenaDisplay.Hitboxes, predicted: true);
            DrawChakrams(forecast, ArenaDisplay.Hitboxes, predicted: true);
            DrawBullets(forecast, ArenaDisplay.Hitboxes, predicted: true);
        }
        if (demo != null)
            DrawMovementGhost(demo);
        var entityLights = lighting == LightingView.Final && display != ArenaDisplay.Hitboxes ? lightingRenderer : null;
        if (effects && display != ArenaDisplay.Hitboxes) DrawBossImpacts(world);
        DrawGuardian(world, display, background: false);
        DrawCollector(world, display);
        if (effects && display != ArenaDisplay.Hitboxes) DrawFinales(world);
        if (display != ArenaDisplay.Hitboxes) DrawMechanisms(world);
        DrawOuroboros(world, display);
        DrawHazards(world);
        if (display != ArenaDisplay.Hitboxes) DrawCorpses(world, entityLights);
        if (effects && display != ArenaDisplay.Hitboxes)
        {
            DrawChalkPuffs(feedback);
            DrawMovementEffects(world, localSlot, remotePosition, feedback, entityLights);
            DrawSlidePuffs(world);
        }
        else
            ResetMovementEffects();
        DrawActors(world, localSlot, remotePosition, display, feedback, lights: entityLights);
        if (effects && display != ArenaDisplay.Hitboxes)
            DrawWallContacts(world, feedback.ChalkBloom);
        DrawArrows(world, display, feedback, lights: entityLights);
        DrawChakrams(world, display);
        DrawBullets(world, display, lights: entityLights);
        if (display != ArenaDisplay.Hitboxes)
        {
            if (effects) DrawCombat(world, feedback);
            DrawParticles(feedback);
            if (world.CanGive) DrawGifts(world);
        }
    }

    private void DrawLantern(int x, int y)
    {
        for (int dy = -CoopWorld.Height; dy <= CoopWorld.Height; dy += CoopWorld.Height)
        for (int dx = -CoopWorld.Width; dx <= CoopWorld.Width; dx += CoopWorld.Width)
        {
            var r = new Rectangle(x - 4 + dx, y - 12 + dy, gateLantern.Width, gateLantern.Height);
            if (r.Right > 0 && r.Bottom > 0 && r.X < CoopWorld.Width && r.Y < CoopWorld.Height)
                batch.Draw(gateLantern, r, Color.White);
        }
    }

    private Texture2D DynamicArt(ArenaPieceKind kind) => kind switch
    {
        ArenaPieceKind.BreakableBlock => breakable,
        ArenaPieceKind.FallingPlatform => falling,
        ArenaPieceKind.Crusher => crusher,
        ArenaPieceKind.VerticalPlatform => verticalPlatform,
        ArenaPieceKind.HorizontalPlatform => horizontalPlatform,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private void DrawPickup(Texture2D texture, ArenaRect bounds, int frame)
    {
        // The two extra rows hold the one-pixel bob. The pickup bounds stay fixed.
        var source = PickupSource(frame);
        batch.Draw(texture, new Vector2(bounds.Center.X - source.Width / 2, bounds.Center.Y - source.Height / 2),
            source, Color.White);
    }

    private void DrawGlass(ArenaRect glass)
    {
        DrawTiled(glass, glassPane);
        // Stretch a single texel from the perimeter swatch around the entire pane.
        var edge = new Rectangle(CoopWorld.TileSize, 0, 1, 1);
        batch.Draw(glassPane, new Rectangle(glass.Left, glass.Top, glass.Width, 1), edge, Color.White);
        if (glass.Height > 1)
            batch.Draw(glassPane, new Rectangle(glass.Left, glass.Bottom - 1, glass.Width, 1), edge, Color.White);
        if (glass.Height > 2)
        {
            batch.Draw(glassPane, new Rectangle(glass.Left, glass.Top + 1, 1, glass.Height - 2), edge, Color.White);
            if (glass.Width > 1)
                batch.Draw(glassPane, new Rectangle(glass.Right - 1, glass.Top + 1, 1, glass.Height - 2), edge, Color.White);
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

    private void DrawChalkPuffs(ArenaFeedback feedback)
    {
        foreach (var puff in feedback.Puffs)
        {
            if (puff.Kind == ArenaFeedback.PuffKind.WallJump)
                DrawBloom(puff.Anchor, feedback.Age(puff), BloomRow.Jump, puff.Flip, feedback.ChalkBloom.WallJumpOpacity);
            else
                DrawPuff(chalkPuff, 64, 24, puff.Anchor, feedback.Age(puff), (int)puff.Kind, puff.Flip, feedback.PuffOpacity);
        }
    }

    private void DrawPuff(Texture2D sheet, int width, int height, Point feet, int frame, int row, bool mirror, float opacity)
    {
        var source = new Rectangle(frame * width, row * height, width, height);
        var flip = mirror ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
        int left = FixedMath.Wrap(feet.X - width / 2, CoopWorld.Width);
        int top = FixedMath.Wrap(feet.Y - height, CoopWorld.Height);
        for (int y = top; y > -height; y -= CoopWorld.Height)
        for (int x = left; x > -width; x -= CoopWorld.Width)
            batch.Draw(sheet, new Vector2(x, y), source, Color.White * opacity, 0, Vector2.Zero, 1, flip, 0);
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

    private void DrawTiled(ArenaRect platform, Texture2D art, int frame = 0, float opacity = 1)
    {
        var color = Color.White * opacity;
        for (int y = platform.Top; y < platform.Bottom; y += CoopWorld.TileSize)
            for (int x = platform.Left; x < platform.Right; x += CoopWorld.TileSize)
            {
                int width = Math.Min(CoopWorld.TileSize, platform.Right - x);
                int height = Math.Min(CoopWorld.TileSize, platform.Bottom - y);
                var source = new Rectangle(frame * CoopWorld.TileSize, 0, width, height);
                var destination = new Rectangle(x, y, width, height);
                batch.Draw(art, destination, source, color);
            }
    }
    private void Box(int x, int y, int w, int h, Color color) =>
        batch.Draw(pixel, new Rectangle(x, y, w, h), color);
}
