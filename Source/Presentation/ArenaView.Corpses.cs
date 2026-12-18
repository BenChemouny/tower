using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private void DrawCorpses(CoopWorld world, ArenaLightingRenderer lights)
    {
        foreach (var body in world.Corpses)
        {
            if (body.Phase == CoopWorld.CorpsePhase.None) continue;
            var fade = world.Tuning.CorpseRules.Fade;
            int age = world.ActionTick - body.Born;
            float alpha = fade != null
                ? Math.Clamp((fade.DelayTicks + fade.DurationTicks - age) / (float)fade.DurationTicks, 0, 1)
                : body.Phase == CoopWorld.CorpsePhase.Attached ? 1 : Math.Clamp((CoopWorld.CorpseLifetime - age) / 30f, 0, 1);
            if (world.IsReturnBody(body)) alpha = 1;
            if (alpha <= 0) continue;
            // Native pivots and right floor edges from Art/Defeated/Defeated.tsv.
            var origin = new Vector2(15, 14);
            Texture2D texture;
            Rectangle cell;
            int floorEdge;
            if (body.Target < CoopWorld.PlayerCapacity)
            {
                var look = PlayerLooks[body.Target] ?? default;
                texture = PlayerAtlas(look with { Weapon = 0 }).Body;
                cell = new Rectangle(0, 26 * 26, 32, 26);
                floorEdge = look.Character == 0 ? 23 : 25;
            }
            else if (body.Kind == ArenaPieceKind.FlyingEye)
            {
                texture = flyer;
                cell = new Rectangle(32, 96, 32, 32);
                origin.Y = 13;
                floorEdge = 26;
            }
            else if (body.Kind == ArenaPieceKind.BellEye)
            {
                texture = bellEye;
                cell = new Rectangle(12 * 56, 7 * 52, 56, 52);
                origin = new Vector2(28, 31);
                floorEdge = 51;
            }
            else
            {
                bool armored = body.Kind == ArenaPieceKind.ArmorArcher;
                texture = armored ? armorArcherBody : archerBody;
                cell = new Rectangle(23 * 32, 0, 32, 26);
                floorEdge = armored ? 23 : 22;
            }
            var at = new Vector2(body.X, body.Y) / CoopWorld.Scale;
            int looseStart = fade != null && body.OffsetX > 0 ? body.OffsetX : body.Born;
            int tilt = body.Phase == CoopWorld.CorpsePhase.Attached ? 0 : Math.Min(90, 6 * (world.ActionTick - looseStart + 1));
            at.Y += (8 - (floorEdge - origin.X)) * tilt / 90f;
            float rotation = body.Facing * MathHelper.ToRadians(tilt);
            var flip = body.Facing < 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            if (body.Facing < 0) origin.X = cell.Width - origin.X;
            Color tint = (lights?.EntityTint(at) ?? Color.White) * alpha;
            for (int y = -CoopWorld.Height; y <= CoopWorld.Height; y += CoopWorld.Height)
                for (int x = -CoopWorld.Width; x <= CoopWorld.Width; x += CoopWorld.Width)
                {
                    var position = new Vector2(MathF.Round(at.X) + x, MathF.Round(at.Y) + y);
                    if (position.X >= -cell.Width && position.X < CoopWorld.Width + cell.Width &&
                        position.Y >= -cell.Height && position.Y < CoopWorld.Height + cell.Height)
                        batch.Draw(texture, position, cell, tint, rotation, origin, 1f, flip, 0);
                }
        }
    }
}
