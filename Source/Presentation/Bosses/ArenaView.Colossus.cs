using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Session.Configuration;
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
                    DrawHandChain(x, y, new Vector2(palm.X, palm.Y), hand.Role == PartRole.RightHand, alpha, hand, w.ActionTick);
                }
                continue;
            }
            for (int dy = -Height; dy <= Height; dy += Height)
                for (int dx = -Width; dx <= Width; dx += Width)
                {
                    int cx = x + dx, cy = y + dy;
                    if (cx < -24 || cx > Width + 24 || cy < -24 || cy > Height + 24) continue;
                    if (display != ArenaDisplay.Hitboxes)
                        DrawLivingSeal(w, boss, cx, cy, alpha);
                    DrawPlates(w, boss.ActorSlot, cx, cy, display, alpha);
                }
            for (int i = 0; i < w.Parts.Length; i++)
                if (w.Parts[i].Owner == boss.ActorSlot && w.Parts[i].IsHand)
                    DrawGauntlet(w, i, display);
        }
    }

    private void DrawHandChain(int x, int y, Vector2 palm, bool right, float alpha, BossPart hand = default, int tick = 0)
    {
        var shoulder = new Vector2(x + (right ? 79 : -80), y + 32);
        var delta = palm - shoulder;
        int links = (int)(delta.Length() / 13) + 1;
        for (int j = 1; j < links; j++)
        {
            Vector2 at = shoulder + delta * j / links;
            float f = (float)j / links;
            float sag = hand.Step switch
            {
                PartStep.Pull or PartStep.Hold or PartStep.Slam or PartStep.Sweep or PartStep.Clap => .3f,
                PartStep.Impact or PartStep.Rest => 2,
                _ => 5
            };
            float ripple = 0;
            if (!GameFeelTuning.Current.ReducedMotion)
            {
                sag += MathF.Sin(tick * .061f + (right ? 2 : 0) + f) * .75f;
                if (hand.Step is PartStep.Impact or PartStep.Recoil)
                    ripple = MathF.Sin((1 - f) * 7 - hand.Age(tick) * .55f) * 3;
            }
            at.Y += (sag + ripple) * 4 * f * (1 - f);
            batch.Draw(colossus, new Vector2((int)at.X - 12, (int)at.Y - 12),
                new Rectangle(138, 138, 25, 25), Color.White * (.74f * alpha));
        }
    }

    private void DrawFist(Rectangle bounds, int frame, bool right, Color tint) =>
        batch.Draw(dawnFist, bounds, new Rectangle(frame * 32, 0, 32, 32), tint, 0, Vector2.Zero,
            right ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);

    private void DrawSeal(int x, int y, Color tint) =>
        batch.Draw(colossus, new Vector2(x - 20, y - 20), new Rectangle(0, 136, 40, 40), tint);

    private void DrawLivingSeal(CoopWorld w, in BossState boss, int x, int y, float alpha)
    {
        int frame = 9;
        int id = boss.ActorSlot;
        if (boss.Stage == EncounterStage.Introduction)
            frame = Math.Clamp((w.Tick - w.Actors[id].SpawnStart - 46) / 8, 0, 5);
        else if (boss.Stage == EncounterStage.Finishing)
        {
            int duration = Math.Max(1, w.Tuning.Boss.FinaleTicks);
            int age = duration - boss.FinishUntil + w.ActionTick;
            frame = 21 + Math.Min(7, age * 14 / duration);
            alpha *= Math.Clamp(2 - 3f * age / duration, 0, 1);
        }
        else
        {
            foreach (var p in w.Parts)
            {
                if (p.Owner != id || !p.IsHand) continue;
                if (p.Step is PartStep.Pull or PartStep.Hold)
                {
                    frame = p.Step == PartStep.Hold ? 16 : 13 + 3 * p.Age(w.ActionTick) / Math.Max(1, p.Duration);
                    break;
                }
                if (p.Step is PartStep.Track or PartStep.Warning or PartStep.Sweep)
                    frame = p.Role == PartRole.LeftHand ? 6 : 12;
            }
            if (!GameFeelTuning.Current.ReducedFlashes)
            {
                float hit = bossFilm.Strength(w, id, BossMoment.Plate, ShowTrack.Animation);
                if (hit > 0) frame = 17 + Math.Clamp((int)(4 * (1 - hit)), 0, 3);
            }
        }
        batch.Draw(sunSeal, new Vector2(x - 20, y - 20), new Rectangle(frame * 40, 0, 40, 40), Color.White * alpha);
    }

    private void BreakPlates(int x, int y, float t, float alpha)
    {
        bool still = GameFeelTuning.Current.ReducedMotion;
        float progress = Math.Clamp((t - .22f) / .78f, 0, 1);
        float distance = still ? 0 : 32 * progress * (2 - progress) * Direction.Motion / 100f;
        for (int n = 0; n < 8; n++)
        {
            float angle = n * MathF.PI / 4;
            int px = x + (int)(MathF.Cos(angle) * distance);
            int py = y + (int)(MathF.Sin(angle) * distance + progress * distance * .31f);
            batch.Draw(sunSeal, new Vector2(px - 20, py - 20), new Rectangle((29 + n) * 40, 0, 40, 40),
                Color.White * (alpha * (1 - progress * progress)));
            if (t < .4f && !GameFeelTuning.Current.ReducedFlashes)
                Box(px + (int)(MathF.Cos(angle) * 16) - 1, py + (int)(MathF.Sin(angle) * 16) - 1, 3, 3, Brass * alpha);
        }
    }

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
                    BreakPlates(x, y, part.Age(world.ActionTick) / (float)Math.Max(1, part.Duration), alpha);
                    if (display == ArenaDisplay.Sprites) return;
                    alpha = 0;
                }
        }
        if (display != ArenaDisplay.Hitboxes && mask != 255 && System.Numerics.BitOperations.PopCount((uint)mask) >= 6)
        {
            // Mark only gaps close to the rim. No target arrow or remote aim proxy.
            float light = GameFeelTuning.Current.ReducedFlashes ? .85f : .79f + .19f * MathF.Cos(world.ActionTick * .13f);
            for (int n = 0; n < 8; n++)
            {
                if ((mask & (1 << n)) != 0) continue;
                for (int j = -3; j <= 3; j++)
                {
                    float angle = n * MathF.PI / 4 + j * .087f;
                    Box(x + (int)(MathF.Cos(angle) * 18) - 1, y + (int)(MathF.Sin(angle) * 18) - 1, 2, 2, Color.Wheat * (alpha * light));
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
        {
            var bounds = new Rectangle(r.X, r.Y, r.Width, r.Height);
            bool right = p.Role == PartRole.RightHand;
            int recovery = EncounterAnimation.Recovery(p, w.ActionTick);
            if (recovery >= 0)
                batch.Draw(dawnRecovery, bounds, new Rectangle(recovery * 32, 0, 32, 32), Color.White, 0,
                    Vector2.Zero, right ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
            else DrawFist(bounds, DawnFist.Frame(p, w.ActionTick, across), right, Color.White);
        }
        if (display == ArenaDisplay.Sprites) return;
        Outline(new Vector2(r.X, r.Y), 0, 0, r.Width, r.Height, moving ? Color.Orange : Color.Cyan);
        Box(r.X, r.Y, r.Width, 1, Color.Aquamarine);
        if (p.Step != PartStep.Idle)
            Outline(new Vector2(p.ToX / Scale, p.ToY / Scale), 0, 0, r.Width, r.Height, Color.White * .6f);
    }
}
