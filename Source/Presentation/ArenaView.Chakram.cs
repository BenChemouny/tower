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
        bool aiming = world.ChakramOnly(id) ? actor.Aiming != 0 : (actor.Aiming & (int)CoopInput.Shoot) != 0;
        int slot = aiming ? world.AimedChakram(id) : -1;
        if (!aiming)
        {
            if (actor.Aiming != 0 || actor.Dash != 0) return false;
            for (int i = id; i < world.Chakrams.Length; i += CoopWorld.PlayerCapacity)
                if (world.ChakramThrower(i) == id && world.Chakrams[i].LaunchTick > 0 &&
                    (slot < 0 || world.Chakrams[i].LaunchTick > world.Chakrams[slot].LaunchTick))
                    slot = i;
        }
        if (slot < 0) return false;
        var ring = world.Chakrams[slot];
        int age = world.ActionTick - ring.LaunchTick;
        if (!aiming && age >= 16) return false;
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

    internal static Color ChakramColor(CoopWorld world, int slot)
    {
        var ring = world.Chakrams[slot];
        // Recordings with universal ring damage kept the thrower's color.
        if (world.Tuning.LegacyChakramSelfHits && !world.Tuning.LegacyChakramImmunity)
            return ActorColor(world.ChakramThrower(slot));
        if (ring.Mode == CoopWorld.ChakramMode.Exhausted && !world.Tuning.LegacyChakramImmunity)
            return ActorColor(CoopWorld.ChakramOwner(slot));
        if (ring.Controller >= CoopWorld.PlayerCapacity) return Color.OrangeRed;
        return ring.Controller < 0 ? Color.Silver : ActorColor(ring.Controller);
    }

    private void DrawChakrams(CoopWorld world, ArenaDisplay display, bool predicted = false)
    {
        var orbit = GameFeelTuning.Current.Orbit;
        for (int slot = 0; slot < world.Chakrams.Length; slot++)
        {
            var ring = world.Chakrams[slot];
            if (ring.Mode is CoopWorld.ChakramMode.Held or CoopWorld.ChakramMode.Stored) continue;
            bool active = ring.Mode == CoopWorld.ChakramMode.Flying;
            Color color = ChakramColor(world, slot);
            int age = world.ActionTick - ring.LaunchTick;
            bool slow = ring.Energy * 3 <= world.Tuning.Chakram.Ricochets;
            int frame = active ? !slow ? age / 2 % 8 : 8 + age / 4 % 6 :
                ring.Vx == 0 && ring.Vy == 0 ? 20 : 14 + age / 6 % 6;
            int trailLength = orbit.LowSpinTrailPixels + ring.Energy *
                (orbit.TrailLengthPixels - orbit.LowSpinTrailPixels) / world.Tuning.Chakram.Ricochets;
            int trail = active ? (int)Math.Min(trailLength, (long)(world.ActionTick - ring.BounceTick) * world.Tuning.Chakram.FlightSpeedPixelsPerSecond / 60) : 0;
            // Brighten the authored pixels without changing the pickup silhouette.
            float pulse = active ? 0 : orbit.RestOpacity * .20f * (1 - MathF.Cos((world.ActionTick - ring.BounceTick) % 72 * MathF.Tau / 72));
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
                        if (active)
                        {
                            for (int d = trail; d >= 4; d--)
                            {
                                if (d > 6 && (d + age / 2) % 4 == 0) continue;
                                float phase = age * .68f - d * .48f;
                                float rise = MathF.Round(MathF.Sin(phase) * (slow ? 1.3f : 2.6f));
                                var p = new Vector2(x, y) - heading * d + side * rise;
                                Box((int)MathF.Round(p.X), (int)MathF.Round(p.Y), 1, 1,
                                    color * (orbit.TrailOpacity * (1 - .6f * d / trail)));
                            }
                            for (int i = 0; i < 4; i++)
                            {
                                float angle = age * (slow ? .25f : .53f) - .21f * i;
                                int dx = (int)MathF.Round(5 * MathF.Cos(angle));
                                int dy = (int)MathF.Round(5 * MathF.Sin(angle));
                                var spark = color * (orbit.ArcOpacity * (.92f - .19f * i));
                                Box(x + dx, y + dy, 1, 1, spark);
                                Box(x - dx, y - dy, 1, 1, spark);
                            }
                        }
                        else if (frame == 20)
                        {
                            float phase = (world.ActionTick - ring.BounceTick) % 36 / 36f;
                            int offset = (int)(5 + 3 * phase);
                            var glow = color * (orbit.RestOpacity * (1 - phase));
                            Box(x - offset, y + 2, 2, 1, glow);
                            Box(x + offset - 1, y + 2, 2, 1, glow);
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
