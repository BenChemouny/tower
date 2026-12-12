using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private readonly Dictionary<string, Texture2D> chakramTextures = new();
    private Texture2D chakramPulseMask;

    private Texture2D ChakramTexture(string name)
    {
        if (chakramTextures.TryGetValue(name, out var texture)) return texture;
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Content", "Players", name + ".png"));
        texture = Texture2D.FromStream(pixel.GraphicsDevice, file, DefaultColorProcessors.PremultiplyAlpha);
        chakramTextures.Add(name, texture);
        return texture;
    }

    private bool DrawChakramPose(int id, int character, CoopWorld world, CoopWorld.Actor actor, Vector2 feet, Color tint, float alpha)
    {
        var ring = world.Chakrams[id];
        bool aiming = world.ChakramOnly(id) ? actor.Aiming != 0 : (actor.Aiming & (int)CoopInput.Shoot) != 0;
        int age = world.ActionTick - ring.LaunchTick;
        if (!aiming && (ring.LaunchTick == 0 || age >= 16 || actor.Aiming != 0 || actor.Dash != 0)) return false;
        int dx = aiming ? actor.AimX : ring.AimX;
        int dy = aiming ? actor.AimY : ring.AimY;
        int numpad = 5 + dx - 3 * dy;
        int row = numpad switch { 7 => 0, 8 => 1, 9 => 2, 4 => 3, 6 => 4, 1 => 5, 2 => 6, _ => 7 };
        int aimAge = world.ActionTick - ring.AimStart;
        // Front-load the two wind-up cels so releasing always detaches the live projectile immediately.
        int frame = aiming ? aimAge switch { < 2 => 0, < 4 => 3, < 6 => 4, < 9 => 1, _ => 2 }
            : Math.Min(10, 5 + age / 3);
        var source = new Rectangle(frame * 48, row * 48, 48, 48);
        string stem = PlayerAppearance.Characters[character].Name;
        Vector2 at = feet - new Vector2(24, 31);
        batch.Draw(ChakramTexture(stem + "ChakramPose"), at, source, tint * alpha);
        batch.Draw(ChakramTexture(stem + "ChakramGrip"), at, source, ActorColor(id) * alpha);
        return true;
    }

    private void DrawChakrams(CoopWorld world, ArenaDisplay display, bool predicted = false)
    {
        for (int owner = 0; owner < world.PlayerCount; owner++)
        {
            var ring = world.Chakrams[owner];
            if (ring.Mode == CoopWorld.ChakramMode.Held) continue;
            bool active = ring.Mode == CoopWorld.ChakramMode.Flying;
            Color color = ring.Controller < 0 ? Color.Silver : ActorColor(ring.Controller);
            int age = world.ActionTick - ring.LaunchTick;
            int frame = active ? ring.Energy * 3 > world.Tuning.Chakram.Ricochets ? age / 2 % 8 : 8 + age / 4 % 6 :
                ring.Vx == 0 && ring.Vy == 0 ? 20 : 14 + age / 6 % 6;
            // Keep both streaks beyond the rim, even on the last active bounce.
            int trailLength = 10 + ring.Energy * 4 / world.Tuning.Chakram.Ricochets;
            int trail = active ? (int)Math.Min(trailLength, (long)(world.ActionTick - ring.BounceTick) * world.Tuning.Chakram.FlightSpeedPixelsPerSecond / 60) : 0;
            // Brighten the authored pixels without changing the pickup silhouette.
            float pulse = active ? 0 : .20f * (1 - MathF.Cos((world.ActionTick - ring.BounceTick) % 72 * MathF.Tau / 72));
            Vector2 heading = new(ring.Vx, ring.Vy);
            if (heading != Vector2.Zero) heading.Normalize();
            Vector2 side = new(-heading.Y, heading.X);
            for (int oy = -CoopWorld.Height; oy <= CoopWorld.Height; oy += CoopWorld.Height)
                for (int ox = -CoopWorld.Width; ox <= CoopWorld.Width; ox += CoopWorld.Width)
                {
                    int x = ring.X / CoopWorld.Scale + ox, y = ring.Y / CoopWorld.Scale + oy;
                    if (x < -24 || y < -24 || x >= CoopWorld.Width + 24 || y >= CoopWorld.Height + 24) continue;
                    if (display != ArenaDisplay.Hitboxes)
                    {
                        for (int d = trail; d >= 4; d--)
                            for (int lane = -1; lane <= 1; lane += 2)
                            {
                                if (lane == 1 && d > trail - 3) continue;
                                Vector2 p = new Vector2(x, y) - heading * d + side * (lane * 2);
                                Box((int)MathF.Round(p.X), (int)MathF.Round(p.Y), 1, 1, color * (.9f - .48f * d / trail));
                            }
                        var texture = ChakramTexture("Chakram");
                        var at = new Vector2(x - 8, y - 8 + (frame == 20 ? 3 : 0));
                        var cell = new Rectangle(frame * 16, 0, 16, 16);
                        batch.Draw(texture, at, cell, color);
                        if (pulse > 0)
                            batch.Draw(chakramPulseMask ??= WhiteSilhouette(texture), at, cell, Color.White * pulse);
                    }
                    if (display != ArenaDisplay.Sprites)
                        Outline(new Vector2(x, y), -world.ChakramRadius, -world.ChakramRadius, 2 * world.ChakramRadius, 2 * world.ChakramRadius,
                            predicted ? ForecastDamage : Color.OrangeRed, 0);
                }
        }
    }
}
