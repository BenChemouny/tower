using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    // The extra Orbit entry is neutral for blades reflected by an enemy.
    private readonly Texture2D[] combatSheets = new Texture2D[Enum.GetValues<CombatSheet>().Length];
    private readonly Texture2D[] orbitSheets = new Texture2D[CoopWorld.PlayerCapacity + 1];
    private readonly Texture2D[] guardSheets = new Texture2D[CoopWorld.PlayerCapacity + 1];
    private readonly Texture2D[] playerStars = new Texture2D[CoopWorld.PlayerCapacity];

    private void LoadCombatArt(GraphicsDevice device)
    {
        foreach (var sheet in Enum.GetValues<CombatSheet>())
            combatSheets[(int)sheet] = LoadArt(device, sheet + ".png", premultiplyAlpha: true);
        MakePalettes(CombatSheet.Orbit, orbitSheets);
        MakePalettes(CombatSheet.Waveguard, guardSheets);
        // Only the top half is player art. Bell Eye keeps its violet palette.
        MakePalettes(CombatSheet.Starfall, playerStars, topHalf: true);

        void MakePalettes(CombatSheet kind, Texture2D[] variants, bool topHalf = false)
        {
            variants[0] = combatSheets[(int)kind];
            var original = variants[0];
            int height = topHalf ? original.Height / 2 : original.Height;
            var source = new Color[original.Width * height];
            original.GetData(0, new Rectangle(0, 0, original.Width, height), source, 0, source.Length);
            var data = new Color[source.Length];
            for (int slot = 1; slot < variants.Length; slot++)
            {
                Color accent = slot == CoopWorld.PlayerCapacity ? Color.Silver : ActorColor(slot);
                for (int i = 0; i < source.Length; i++)
                {
                    var c = source[i];
                    // Preserve white highlights, dark outlines and gold fragments.
                    if (c.G <= c.R || c.G <= c.B)
                    {
                        data[i] = c;
                        continue;
                    }
                    float alpha = c.A / 255f;
                    float value = c.G / (float)c.A;
                    var tint = value > .84f ? Color.Lerp(accent, Color.White, (value - .84f) / .20f)
                        : Color.Lerp(Color.Black, accent, value / .84f);
                    data[i] = tint * alpha;
                }
                var texture = new Texture2D(device, original.Width, height);
                texture.SetData(data);
                variants[slot] = texture;
            }
        }
    }

    private void DisposeCombatArt()
    {
        foreach (var sheet in combatSheets) sheet.Dispose();
        for (int i = 1; i < playerStars.Length; i++) playerStars[i].Dispose();
        for (int i = 1; i < orbitSheets.Length; i++)
        {
            orbitSheets[i].Dispose();
            guardSheets[i].Dispose();
        }
    }

    private void DrawCombat(CoopWorld world, ArenaFeedback feedback)
    {
        foreach (var cue in feedback.Combat)
        {
            int slot = (uint)cue.Owner < CoopWorld.PlayerCapacity ? cue.Owner : CoopWorld.PlayerCapacity;
            var texture = cue.Sheet switch
            {
                CombatSheet.Orbit => orbitSheets[slot],
                CombatSheet.Waveguard => guardSheets[slot],
                CombatSheet.Starfall when cue.Row == 0 => playerStars[slot],
                _ => combatSheets[(int)cue.Sheet]
            };
            var cell = cue.Cell(feedback.Age(cue));
            int w = cell.Width, h = cell.Height;
            var pivot = new Vector2(w / 2, h / 2);
            // Mirror left-facing contacts so gravity still pulls fragments down.
            bool mirror = MathF.Abs(cue.Angle) > MathHelper.PiOver2;
            float angle = mirror ? cue.Angle - MathF.CopySign(MathHelper.Pi, cue.Angle) : cue.Angle;
            var flip = mirror ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            if (angle == 0 && cue.Sheet is CombatSheet.Crossfire or CombatSheet.Waveguard or CombatSheet.EmberCut or CombatSheet.Starfall)
            {
                // Cut the lower arc at a nearby floor. Airborne rings stay complete.
                const int scale = CoopWorld.Scale;
                for (int d = 0; d < h / 2; d++)
                {
                    int y = (cue.At.Y + d) * scale;
                    if (!((IMovementWorld)world).BlocksActor(y, cue.At.X * scale, y + scale, false, 1, 1)) continue;
                    cell.Height = h / 2 + d;
                    break;
                }
            }
            int reach = angle == 0 ? w / 2 : (int)MathF.Ceiling(MathF.Sqrt(w * w + h * h) / 2);
            int left = FixedMath.Wrap(cue.At.X - reach, CoopWorld.Width) + reach;
            int top = FixedMath.Wrap(cue.At.Y - reach, CoopWorld.Height) + reach;
            for (int y = top; y > -reach; y -= CoopWorld.Height)
            for (int x = left; x > -reach; x -= CoopWorld.Width)
                batch.Draw(texture, new Vector2(x, y), cell, Color.White * cue.Opacity, angle,
                    pivot, 1, flip, 0);
        }
    }
}
