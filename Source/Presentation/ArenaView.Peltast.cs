using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private readonly Dictionary<(int Character, int Slot), Texture2D> peltastSheets = new();
    private readonly Texture2D[] spearSprites = new Texture2D[CoopWorld.PlayerCapacity + 1];
    private readonly Texture2D shieldFlashMask;

    internal static Texture2D ColorSunwheel(Texture2D source, Color player, bool flash = false)
    {
        var colors = new Color[source.Width * source.Height];
        source.GetData(colors);
        Color shadow = Color.Lerp(new Color(32, 29, 43), player, .35f);
        Color mid = Color.Lerp(shadow, player, .60f);
        Color highlight = Color.Lerp(player, Color.White, .62f);
        for (int i = 0; i < colors.Length; i++)
            colors[i] = flash && colors[i].A != 0 ? Color.White : (colors[i].R, colors[i].G, colors[i].B) switch
            {
                (118, 81, 53) or (83, 63, 62) => shadow,
                (179, 130, 68) or (186, 135, 99) => mid,
                (63, 137, 131) or (199, 156, 93) or (213, 172, 116) => player,
                (244, 216, 152) or (182, 218, 197) => highlight,
                _ => colors[i]
            };
        var texture = new Texture2D(source.GraphicsDevice, source.Width, source.Height);
        texture.SetData(colors);
        return texture;
    }

    private void DrawPeltast(int slot, int character, CoopWorld.Actor actor, Vector2 feet,
        int row, int frame, bool flip, Vector2 scale, Color color, bool flash, bool shieldFlash, bool perfectWindow)
    {
        var key = (character, flash ? -1 : slot);
        if (!peltastSheets.TryGetValue(key, out var sheet))
        {
            string name = PlayerAppearance.Characters[character].Name + "Peltast.png";
            using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Content", "Players", name));
            using var art = Texture2D.FromStream(pixel.GraphicsDevice, stream, DefaultColorProcessors.PremultiplyAlpha);
            sheet = ColorSunwheel(art, ActorColor(slot), flash);
            peltastSheets.Add(key, sheet);
        }

        bool guarding = actor.Aiming != 0;
        int cell = actor.Ammo > 0 ? 16 : 17;
        Vector2 anchor = new(33, 48);
        if (guarding)
        {
            int direction = 5 + Math.Sign(actor.AimX) - 3 * Math.Sign(actor.AimY);
            cell = direction switch { 8 => 0, 9 => 1, 6 => 2, 3 => 3, 2 => 4, 1 => 5, 4 => 6, 7 => 7, _ => 2 };
            if (actor.Ammo == 0) cell += 8;
            if (actor.AimX < 0) anchor.X = 26;
            flip = actor.AimX == 0 && actor.Facing < 0;
        }
        else if (actor.Duck != 0 || actor.Dash > 0) anchor.Y -= 5;
        if (flip) anchor.X = 64 - anchor.X;
        var source = new Rectangle(cell * 64, 0, 64, 64);
        var effects = flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
        if (guarding && perfectWindow && !shieldFlash)
        {
            var edge = Color.Lerp(ActorColor(slot), Color.White, .72f) * (color.A / 255f);
            void Rim(Vector2 offset) => batch.Draw(shieldFlashMask, feet + offset, source, edge, 0, anchor, scale, effects, 0);
            Rim(Vector2.UnitX);
            Rim(-Vector2.UnitX);
            Rim(Vector2.UnitY);
            Rim(-Vector2.UnitY);
        }
        batch.Draw(sheet, feet, source, color, 0, anchor, scale, effects, 0);
        if (guarding && shieldFlash)
            batch.Draw(shieldFlashMask, feet, source, Color.White * (color.A / 255f), 0, anchor, scale, effects, 0);
        if (!guarding)
        {
            var atlas = PlayerAtlas(new PlayerAppearance(character, 0));
            batch.Draw(atlas.Body, feet, new Rectangle(frame * 32, row * 26, 32, 26), color, 0,
                new Vector2(16, 23), scale, flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        }
    }
}
