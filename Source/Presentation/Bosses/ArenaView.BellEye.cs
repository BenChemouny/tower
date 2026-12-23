using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Session.Playback;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private readonly Texture2D bellSwing, bellCore, metal, sunSeal, dawnRecovery;

    private void Metal(int frame, int x, int y, Color color) =>
        batch.Draw(metal, new Vector2(x - 12, y - 10), new Rectangle(frame * 24, 0, 24, 20), color);

    private void DrawBellSuspension(CoopWorld world, in BossState boss, ArenaDisplay display)
    {
        int tick = world.ActionTick;
        var actor = world.Actors[boss.ActorSlot];
        int anchor = actor.PatrolX / Scale;
        int x = actor.X / Scale, y = actor.Y / Scale - 32;
        bool breaking = boss.Stage == EncounterStage.Transition;
        bool still = GameFeelTuning.Current.ReducedMotion;
        int pose = EncounterAnimation.Swing(boss, tick, world.BellWeakOffset(boss.ActorSlot) / Scale, still);
        int attach = x + (pose is >= 0 and < 5 ? (2 - pose) * 3 : 0);
        if (pose is >= 5 and < 9) y -= pose - 5;
        if (pose is >= 9 and < 13) y += 12 - pose;
        if (display != ArenaDisplay.Hitboxes)
        {
            // The right chain takes the full weight as its mount slides inward.
            int snap = Math.Min(10, boss.Motion.Duration / 4);
            bool strained = breaking && boss.Motion.Age(tick) < snap;
            if (boss.Phase == 1 && (!breaking || strained))
                BellChain(anchor - 32, x - 4, y);
            else
                BellChain(anchor - 32, anchor - 32, 12);
            if (boss.Phase == 1 || boss.Phase == 2 && (!breaking || strained))
            {
                int travel = boss.Phase == 2 ? 0 : breaking
                    ? 32 * (boss.Motion.Duration - boss.Motion.Age(tick)) / boss.Motion.Duration : 32;
                BellChain(anchor + travel, attach + travel / 8, y);
            }
            else
                BellChain(anchor, anchor, 9);
            if (breaking && !still)
            {
                int age = tick - boss.PhaseStart - snap;
                int from = boss.Phase == 1 ? anchor - 32 : anchor;
                for (int i = 0; i < 5; i++)
                {
                    if (age < 0) { Box(from - 1, 8, 3, 3, Color.Wheat); break; }
                    int py = 14 + i * 7 + age * age / 5;
                    if (py > Height) break;
                    int px = from + (i % 2 == 0 ? age : -age) / 2;
                    Metal(6 + (age / 3 + i) % 4, px, py, Color.White);
                }
            }
        }

        int distance = world.BellWaveDistance(boss);
        bool warning = boss.Motion.Step is BossStep.Warning or BossStep.Slam or BossStep.Crash;
        if (!warning && distance < 0) return;
        int floor = world.BellLanding(boss.ActorSlot).Y / Scale;
        if (warning)
        {
            int remaining = boss.Motion.Duration - boss.Motion.Age(tick);
            var light = remaining % 12 < 6 ? Color.Gold : Color.OrangeRed;
            Box(anchor - 18, floor - 1, 36, 1, light);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(anchor + side * 18, floor - 5, 1, 5, light);
                for (int i = 0; i < 4; i++)
                    Box(anchor + side * i, floor - 6 - i - remaining % 6, 1, 1, light);
            }
        }
        if (distance < 0) return;
        for (int side = -1; side <= 1; side += 2)
        {
            int center = FixedMath.Wrap(anchor + side * distance, Width);
            for (int wrap = -Width; wrap <= Width; wrap += Width)
            {
                int at = center + wrap;
                if (at < -20 || at >= Width + 20) continue;
                if (display != ArenaDisplay.Hitboxes)
                {
                    var src = new Rectangle(tick / 3 % 6 * 24, 0, 24, 20);
                    var pos = new Vector2(at - (side > 0 ? 17 : 6), floor - 19);
                    batch.Draw(metal, pos, src, Color.White, 0, Vector2.Zero, 1,
                        side > 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally, 0);
                }
                if (display != ArenaDisplay.Sprites)
                    Outline(new Vector2(at, floor), -TollWaveWidth / 2, -TollWaveHeight, TollWaveWidth, TollWaveHeight, Color.OrangeRed);
            }
        }
    }

    private void BellChain(int anchor, int x, int y)
    {
        int dx = FixedMath.Wrap(x - anchor + Width / 2, Width) - Width / 2;
        int steps = Math.Max(Math.Abs(dx), y);
        for (int i = 0; i < steps; i++)
        {
            int px = FixedMath.Wrap(anchor + i * dx / steps, Width), py = i * y / steps;
            int link = i % 6;
            int w = link < 4 ? 3 : 1;
            Box(px - w / 2 - 1, py, w + 2, 1, new Color(38, 24, 45));
            Box(px - w / 2, py, w, 1, new Color(145, 96, 78));
            if (link is 1 or 2) Box(px, py, 1, 1, new Color(48, 30, 48));
            if (link is 0 or 1 or 4) Box(px - w / 2, py, 1, 1, new Color(244, 187, 121));
        }
    }

    private void DrawOpenBell(CoopWorld w, in BossState b, Vector2 position, Color tint, bool flash, float alpha)
    {
        int frame = EncounterAnimation.Core(b, w.ActionTick, w.Tuning.Boss.Volley, w.Tuning.Boss.FinaleTicks);
        var color = flash && !GameFeelTuning.Current.ReducedFlashes ? Color.White : Color.Lerp(tint, Color.White, .8f);
        batch.Draw(bellCore, position - new Vector2(40, 44), new Rectangle(frame * 80, 0, 80, 52), color * alpha);
    }
}
