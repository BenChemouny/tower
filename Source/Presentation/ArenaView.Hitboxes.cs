using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private void DrawActorZones(CoopWorld world, int id, CoopWorld.Actor actor, Vector2 simulated, Vector2 drawn,
        bool predicted)
    {
        float halfWidth = world.BodyWidth(id) / 2f;
        int height = world.BodyHeight(id, actor);
        int pad = world.Tuning.Arrows.ArrowPickupPaddingPixels;
        int inset = world.ArrowDamageInset(id);
        Outline(simulated, -halfWidth - pad, -height - pad, (halfWidth + pad) * 2, height + pad * 2,
            predicted ? ForecastPickup : Color.LimeGreen);
        Outline(simulated, -halfWidth, -height, halfWidth * 2, height, predicted ? ForecastBody : Color.Cyan);
        if (actor.Kind == ArenaPieceKind.BellEye && world.BossVulnerable(id) && !world.Boss(id).OpenCore)
        {
            int bevel = CoopWorld.BellEyeWeakBevelPixels;
            int halfEye = world.WeakWidth(id) / 2;
            int eye = (int)simulated.X + world.BellWeakOffset(id) / CoopWorld.Scale;
            Box(eye - halfEye - bevel, (int)simulated.Y - bevel,
                (halfEye + bevel) * 2, bevel, (predicted ? ForecastDamage : Color.OrangeRed) * .45f);
            Box(eye - halfEye, (int)simulated.Y - 1,
                world.WeakWidth(id), 1, predicted ? ForecastDamage : Color.OrangeRed);
        }
        else if (actor.Kind != ArenaPieceKind.BellEye || world.Boss(id).OpenCore && world.BossVulnerable(id))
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
}
