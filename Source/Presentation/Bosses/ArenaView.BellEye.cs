using System;
using Microsoft.Xna.Framework;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private void DrawBellSuspension(CoopWorld world, in BossState boss, ArenaDisplay display)
    {
        int tick = world.ActionTick;
        var actor = world.Actors[boss.ActorSlot];
        int anchor = actor.PatrolX / Scale;
        int x = actor.X / Scale, y = actor.Y / Scale - 32;
        bool breaking = boss.Stage == EncounterStage.Transition;
        if (display != ArenaDisplay.Hitboxes)
        {
            // The right chain takes the full weight as its mount slides inward.
            if (boss.Phase == 1 && !breaking)
                BellChain(anchor - 32, x - 4, y);
            else
                BellChain(anchor - 32, anchor - 32, 12);
            if (boss.Phase == 1 || boss.Phase == 2 && !breaking)
            {
                int travel = boss.Phase == 2 ? 0 : breaking
                    ? 32 * (boss.Motion.Duration - boss.Motion.Age(tick)) / boss.Motion.Duration : 32;
                BellChain(anchor + travel, x + travel / 8, y);
            }
            else
                BellChain(anchor, anchor, 9);
            if (breaking)
            {
                int age = tick - boss.PhaseStart;
                int from = boss.Phase == 1 ? anchor - 32 : anchor;
                for (int i = 0; i < 5; i++)
                {
                    int py = 14 + i * 6 + age * age / 5;
                    if (py > Height) break;
                    int px = from + (i % 2 == 0 ? age : -age) / 2;
                    Box(px - 1, py, 3, 3, new Color(82, 51, 64));
                    Box(px - 1, py, 2, 1, Color.Wheat);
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
                    for (int i = -4; i <= 13; i++)
                    {
                        int h = Math.Max(1, TollWaveHeight - Math.Abs(i));
                        int px = at - side * i;
                        Box(px, floor - h, 1, h, new Color(249, 74, 73) * (i > 5 ? .5f : 1f));
                        if (h > 3) Box(px, floor - h + 1, 1, h - 3, Color.Gold);
                        if (h > 5) Box(px, floor - h + 3, 1, h - 5, Color.White);
                    }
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

    private void DrawOpenBell(CoopWorld world, in BossState boss, Vector2 position, Color tint, bool flash, bool defeated, float alpha)
    {
        int x = (int)position.X, y = (int)position.Y;
        int age = world.ActionTick - boss.PhaseStart;
        int death = defeated ? Math.Max(0, world.BellEyeDefeatAge(world.Actors[boss.ActorSlot])) : 0;
        int gap = Math.Min(9, age) + death / 2;
        float opacity = alpha * Math.Clamp(1 - death / 25f, 0, 1);
        // Keep the two fractured halves of the existing defeat clip on the
        // platform. The final hit scatters them instead of replaying a whole bell.
        int frame = 93 + Math.Min(5, age / 2);
        int sx = frame % 16 * 56, sy = frame / 16 * 52;
        for (int half = 0; half < 2; half++)
        {
            var src = new Rectangle(sx + half * 28, sy, 28, 44);
            int offset = (2 * half - 1) * gap;
            var dest = new Rectangle(x + (half - 1) * 28 + offset, y - 36, 28, 36);
            batch.Draw(bellEye, dest, src, tint * (.8f * opacity));
        }
        if (defeated) return;

        int r = BellCoreSize / 2;
        int pulse = boss.Emitter.Step is BossStep.Warning or BossStep.Fire ? 2 : world.ActionTick / 12 % 2;
        var rim = flash ? Color.White : pulse == 2 ? Color.Gold : BulletColor;
        for (int i = -r; i < r; i++)
        {
            int inset = Math.Max(0, Math.Abs(i) - 5);
            Box(x + i, y - 2 * r + inset - 1 - pulse, 1, 2 * (r - inset) + 1 + pulse, new Color(56, 18, 56) * alpha);
            Box(x + i, y - 2 * r + inset, 1, 2 * (r - inset), rim * alpha);
            if (Math.Abs(i) < r - 1)
                Box(x + i, y - 2 * r + inset + 2, 1, 2 * (r - inset - 2), new Color(99, 22, 66) * alpha);
        }
        var eye = new Rectangle(x - 9, y - 16, 18, 13);
        batch.Draw(bellEyeIris, eye, new Rectangle(19, 39, 18, 8), Color.White * alpha);
    }
}
