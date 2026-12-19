using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Session.Playback;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private readonly Texture2D colossus, dawnFist;

    private void DrawGuardian(CoopWorld w, ArenaDisplay display, bool background)
    {
        foreach (ref readonly var boss in w.Bosses)
        {
            if (boss.Mode != BossMode.Colossus || !boss.Pending) continue;
            var actor = w.Actors[boss.ActorSlot];
            if (w.Tick < actor.SpawnStart) continue;
            float alpha = boss.Stage == EncounterStage.Finishing
                ? Math.Clamp((boss.FinishUntil - w.ActionTick) / (float)Math.Max(1, w.Tuning.Boss.FinaleTicks), 0f, 1f)
                : SpawnOpacity(w.Tick, boss.ActorSlot, actor);
            int x = actor.X / Scale, y = actor.Y / Scale - HeadRadius;
            if (background)
            {
                if (display == ArenaDisplay.Hitboxes) continue;
                batch.Draw(colossus, new Vector2(x - 120, y - 46), new Rectangle(0, 0, 240, 132),
                    Color.White * (.83f * alpha));
                for (int i = 0; i < w.Parts.Length; i++)
                {
                    var hand = w.Parts[i];
                    if (hand.Owner != boss.ActorSlot || !hand.IsHand) continue;
                    var palm = w.PartRect(i).Center;
                    DrawHandChain(x, y, new Vector2(palm.X, palm.Y), hand.Role == PartRole.RightHand, alpha);
                }
                continue;
            }
            for (int dy = -Height; dy <= Height; dy += Height)
                for (int dx = -Width; dx <= Width; dx += Width)
                {
                    int cx = x + dx, cy = y + dy;
                    if (cx < -24 || cx > Width + 24 || cy < -24 || cy > Height + 24) continue;
                    if (display != ArenaDisplay.Hitboxes)
                        DrawSeal(cx, cy, Color.White * alpha);
                    DrawPlates(w, boss.ActorSlot, cx, cy, display, alpha);
                }
            for (int i = 0; i < w.Parts.Length; i++)
                if (w.Parts[i].Owner == boss.ActorSlot && w.Parts[i].IsHand)
                    DrawGauntlet(w, i, display);
        }
    }

    private void DrawHandChain(int x, int y, Vector2 palm, bool right, float alpha)
    {
        var shoulder = new Vector2(x + (right ? 79 : -80), y + 32);
        var delta = palm - shoulder;
        int links = (int)(delta.Length() / 13) + 1;
        for (int j = 1; j < links; j++)
        {
            Vector2 at = shoulder + delta * j / links;
            at.Y += 16 * j * (links - j) / (links * links);
            batch.Draw(colossus, new Vector2((int)at.X - 12, (int)at.Y - 12),
                new Rectangle(138, 138, 25, 25), Color.White * (.74f * alpha));
        }
    }

    private void DrawFist(Rectangle bounds, int frame, bool right, Color tint) =>
        batch.Draw(dawnFist, bounds, new Rectangle(frame * 32, 0, 32, 32), tint, 0, Vector2.Zero,
            right ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);

    private void DrawSeal(int x, int y, Color tint) =>
        batch.Draw(colossus, new Vector2(x - 20, y - 20), new Rectangle(0, 136, 40, 40), tint);

    // Use the simulation's octants, including its exact tie break at each boundary.
    private void DrawPlates(CoopWorld world, int id, int x, int y, ArenaDisplay display, float alpha)
    {
        int mask = 0;
        for (int i = 0; i < 8; i++)
            if (world.HeadArmored(id, i)) mask |= 1 << i;
        if (mask == 255 && display != ArenaDisplay.Hitboxes)
        {
            foreach (var part in world.Parts)
                if (part.Owner == id && part.Role == PartRole.Head)
                {
                    float t = part.Age(world.ActionTick) / (float)part.Duration;
                    alpha *= 1 - t;
                    for (int n = 0; n < 8; n++)
                    {
                        float angle = n * MathF.PI / 4;
                        Box(x + (int)(MathF.Cos(angle) * (18 + 16 * t)) - 1,
                            y + (int)(MathF.Sin(angle) * (18 + 16 * t)) - 1, 3, 3, Color.Gold * alpha);
                    }
                }
        }
        if (mask == 0 && display == ArenaDisplay.Sprites) return;
        for (int row = -20; row < 20; row++)
        {
            int start = -20;
            for (int col = -20; col < 20; col++)
            {
                bool plate = (mask & (1 << ArmorSector(col, row))) != 0;
                if (display != ArenaDisplay.Sprites && col * col + row * row is >= 360 and < 400)
                    Box(x + col, y + row, 1, 1, plate ? Color.Gray : Color.Cyan);
                if (col < 19 && plate == ((mask & (1 << ArmorSector(col + 1, row))) != 0)) continue;
                if (plate && display != ArenaDisplay.Hitboxes)
                    batch.Draw(colossus, new Vector2(x + start, y + row),
                        new Rectangle(62 + start, 156 + row, col - start + 1, 1), Color.White * alpha);
                start = col + 1;
            }
        }
    }

    private void DrawGauntlet(CoopWorld w, int i, ArenaDisplay display)
    {
        var p = w.Parts[i];
        var r = w.PartRect(i);
        var c = w.Tuning.Boss.Colossus;
        bool warning = p.Step is PartStep.Warning or PartStep.Pull or PartStep.Hold;
        bool moving = p.Step is PartStep.Slam or PartStep.Clap or PartStep.Sweep;
        bool across = DawnFist.Horizontal(p, c.HomeY);
        if (warning || p.Step == PartStep.Track)
        {
            float pulse = warning ? CrusherWarningPulse(p.Duration - p.Age(w.ActionTick), p.Duration) : .1f;
            bool safe = p.Attack == HandAttack.Offering;
            Color color = (safe ? Ice : p.Step is PartStep.Track or PartStep.Warning ? Brass : Ember)
                * ((.6f + .4f * pulse) * Direction.Warning / 100);
            if (across)
            {
                var area = w.SweepLane(i);
                if (area.Width > 0)
                {
                    Box(area.X, area.Y, area.Width, area.Height, color * .19f);
                    Box(area.X, area.Bottom - 2, area.Width, 2, color);
                    for (int u = 0; u < area.Width; u += 6)
                        Box(area.X + u, area.Y, Math.Min(3, area.Width - u), 1, color);
                }
            }
            else
            {
                var lane = w.HandLane(ArenaDefinition.DynamicCapacity + i);
                int bottom = Math.Min(lane.Bottom, c.FloorY);
                if (bottom > r.Bottom)
                {
                    Box(r.X, r.Bottom, r.Width, bottom - r.Bottom, color * .15f);
                    Box(r.X, bottom - 2, r.Width, 2, color);
                    for (int v = r.Bottom; v < bottom; v += 6)
                    {
                        Box(r.X, v, 1, Math.Min(3, bottom - v), color);
                        Box(r.Right - 1, v, 1, Math.Min(3, bottom - v), color);
                    }
                }
            }
        }
        if (display != ArenaDisplay.Hitboxes)
            DrawFist(new Rectangle(r.X, r.Y, r.Width, r.Height), DawnFist.Frame(p, w.ActionTick, across),
                p.Role == PartRole.RightHand, Color.White);
        if (display == ArenaDisplay.Sprites) return;
        Outline(new Vector2(r.X, r.Y), 0, 0, r.Width, r.Height, moving ? Color.Orange : Color.Cyan);
        Box(r.X, r.Y, r.Width, 1, Color.Aquamarine);
        if (p.Step != PartStep.Idle)
            Outline(new Vector2(p.ToX / Scale, p.ToY / Scale), 0, 0, r.Width, r.Height, Color.White * .6f);
    }
}
