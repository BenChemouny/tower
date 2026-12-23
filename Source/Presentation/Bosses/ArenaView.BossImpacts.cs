using System;
using Microsoft.Xna.Framework;
using Tower.Session.Configuration;
using Tower.Session.Playback;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private static Color Palette(int hue, Color original) => hue switch
    {
        1 => Brass, 2 => Ice, 3 => Ember, 4 => Violet, 5 => Color.White, _ => original
    };

    private static Color Material(BossCue c) => c.Moment switch
    {
        BossMoment.Expose or BossMoment.Break => Ice,
        BossMoment.Release or BossMoment.Fire => Ember,
        BossMoment.Impact when c.Mode == BossMode.Colossus => new Color(193, 167, 156),
        _ => Brass
    };

    // Birth velocities come from event identity. The trajectory can be sampled
    // at any age without accumulating time or re-spawning particles on redraw.
    private void DrawBossImpacts(CoopWorld w)
    {
        int budget = Math.Clamp(GameFeelTuning.Current.BossParticleBudget, 0, 256);
        if (GameFeelTuning.Current.ReducedMotion) budget /= 3;
        for (int pass = 0; pass < 2; pass++)
        for (int i = 0; i < bossFilm.Count; i++)
        {
            var cue = bossFilm[i];
            bool major = cue.Moment is BossMoment.Shatter or BossMoment.Defeat or BossMoment.Impact
                or BossMoment.Expose or BossMoment.Phase or BossMoment.Break;
            if (major != (pass == 0) || cue.Moment == BossMoment.Fragment) continue;
            int age = BossPlayback.Age(w, cue);
            int duration = BossDirection.Duration(cue.Moment, w.Tuning.Boss, cue.Detail);
            if (age < 0 || age >= duration) continue;
            int x = cue.X / Scale, y = cue.Y / Scale;
            // A moving accent on the part works even for cues that do not
            // change the base pose, such as a locked target or a returned shot.
            var animation = Direction.At(cue.Moment, ShowTrack.Animation);
            float accent = animation.Sample(age, duration);
            if (accent > 0 && cue.Moment is not (BossMoment.Defeat or BossMoment.Entrance))
            {
                int lift = GameFeelTuning.Current.ReducedMotion ? 0 :
                    (int)(Math.Min(1, accent) * 5 * Direction.Motion / 100);
                var edge = Palette(animation.Hue, Material(cue)) * Math.Min(.9f, accent);
                for (int side = -1; side <= 1; side += 2)
                {
                    int px = FixedMath.Wrap(x + (8 + lift) * side, Width);
                    Box(px, y - 2, 1, 5, edge);
                    Box(px - side, y - 3, 1, 1, edge);
                    Box(px - side, y + 3, 1, 1, edge);
                }
            }
            var flash = Direction.At(cue.Moment, ShowTrack.Flash);
            float amount = flash.Sample(age, duration);
            if (amount > 0 && !GameFeelTuning.Current.ReducedFlashes)
            {
                int size = major ? 10 : 4;
                var c = Palette(flash.Hue, Color.White) * Math.Min(1, amount);
                Box(x - size, y, 2 * size + 1, 1, c);
                Box(x, y - size, 1, 2 * size + 1, c);
            }
            var track = Direction.At(cue.Moment, ShowTrack.Debris);
            float alpha = track.Sample(age, duration);
            if (alpha <= 0 || budget == 0) continue;
            int elapsed = age - track.First(duration);
            bool ground = cue.Moment == BossMoment.Impact;
            bool inward = cue.Moment is BossMoment.Capture or BossMoment.Plate;
            bool chips = cue.Mode == BossMode.Bell && cue.Moment is BossMoment.Hit or BossMoment.Impact;
            int count = Math.Min(budget, (major ? 26 : 8) * track.Gain / 100);
            budget -= count;
            Color tint = Palette(track.Hue, Material(cue));
            for (int j = 0; j < count; j++)
            {
                int seed = unchecked(cue.ActionTick * 119 + j * 4093 + cue.Actor * 17 + cue.Part * 33);
                float theta = seed * .0161f;
                float speed = .35f + ((seed >> 2) & 15) * .119f;
                float t = inward ? Math.Max(0, 10 - elapsed) : elapsed;
                float tx = t / (1 + t * .021f);
                float vx = MathF.Cos(theta) * speed;
                float vy = MathF.Sin(theta) * speed;
                if (ground) { vx *= 1.9f; vy = -.2f - Math.Abs(vy); }
                int px = FixedMath.Wrap(x + (int)(tx * vx), Width);
                int py = y + (int)(tx * vy + (inward ? 0 : t * t * .036f));
                if (ground && py >= y) py = y - 1;
                py = FixedMath.Wrap(py, Height);
                bool glint = (j & 3) == 0;
                var color = Color.Lerp(tint, Color.White, glint ? .65f : 0) * Math.Clamp(alpha * 1.8f, 0, 1);
                if (chips && (j & 3) == 0)
                    Metal(10 + (j / 4 + elapsed / 4) % 4, px, py, Color.White * alpha);
                else if (glint && major && (j & 7) == 0)
                    Detail(px - 5, py - 5, new Rectangle(5 + (track.Hue == 2 || tint == Ice ? 48 : 0), 50, 11, 11), color * .78f);
                else
                    Box(px, py, glint ? 2 : 1, ground && !glint ? 2 : 1, color);
            }
        }
    }
}
