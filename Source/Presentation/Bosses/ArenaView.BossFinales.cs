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
    // The hand and storage colliders have already retired. Only use the last
    // confirmed positions. Split the silhouettes immediately to signal safety.
    private void DrawFinales(CoopWorld w)
    {
        int duration = Math.Max(1, w.Tuning.Boss.FinaleTicks);
        var track = Direction.At(BossMoment.Defeat, ShowTrack.Animation);
        bool reduced = GameFeelTuning.Current.ReducedMotion;
        for (int i = 0; i < bossFilm.Count; i++)
        {
            var c = bossFilm[i];
            if (c.Moment is not (BossMoment.Defeat or BossMoment.Fragment)) continue;
            int age = BossPlayback.Age(w, c);
            float a = Math.Min(1, track.Sample(age, duration) * 2.2f);
            if (a <= 0) continue;
            float t = (age - track.First(duration)) / (float)(track.Last(duration) - track.First(duration));
            float motion = reduced ? 0 : Direction.Motion / 100f;
            int x = c.X / Scale, y = c.Y / Scale;
            var tone = Palette(track.Hue, c.Mode switch
            {
                BossMode.Bell => Brass, BossMode.Collector => Ice, _ => Ember
            });
            if (c.Moment == BossMoment.Defeat)
            {
                int rays = c.Mode == BossMode.Colossus ? 8 : 16;
                for (int k = 0; k < rays; k++)
                {
                    float theta = MathF.Tau * k / rays;
                    if (c.Mode == BossMode.Collector) theta += motion * t * 2;
                    float radius = 12 + (1 - (1 - t) * (1 - t)) * 52 * motion;
                    if (c.Mode == BossMode.Collector) radius = 48 - t * motion * 36;
                    int px = x + (int)(MathF.Cos(theta) * radius);
                    int py = y + (int)(MathF.Sin(theta) * radius);
                    if (c.Mode == BossMode.Bell)
                    {
                        Box(px - 3, py, 7, 1, tone * a);
                        Box(px, py - 3, 1, 7, tone * a);
                    }
                    else
                        Detail(px - 5, py - 5, new Rectangle(c.Mode == BossMode.Collector ? 53 : 5, 50, 11, 11), tone * a);
                }
                if (!GameFeelTuning.Current.ReducedFlashes)
                    Glow(x, y, 28, 66, tone, a * .57f);
                continue;
            }
            bool fist = c.Mode == BossMode.Colossus;
            if (c.Role is PartRole.Head or PartRole.Core) continue;
            int sign = fist ? (c.Role == PartRole.LeftHand ? -1 : 1) : (c.Part & 1) == 1 ? -1 : 1;
            bool lantern = c.Role == PartRole.Container;
            var src = fist ? new Rectangle(0, 0, 32, 32) :
                lantern ? new Rectangle(4 * 48 + 4, 14, 40, 34) : new Rectangle(112, 48, 16, 28);
            if (lantern) y += 7;
            for (int half = 0; half < 2; half++)
            {
                int side = half == 0 ? -1 : 1;
                bool mirror = fist && c.Role == PartRole.RightHand;
                int column = mirror ? 1 - half : half;
                var part = new Rectangle(src.X + column * src.Width / 2, src.Y, src.Width / 2, src.Height);
                int px = x + side * (src.Width / 4 + 2) + (int)((lantern ? side * 35 : sign * 38 + side * 24) * t * motion);
                int py = y + (int)((t * t * 147 - (side + 2) * 21 * t) * motion);
                batch.Draw(fist ? dawnFist : lantern ? oculus : collector, new Vector2(px, py), part,
                    Color.Lerp(tone, Color.White, .68f) * a, t * side * 2.8f * motion,
                    new Vector2(part.Width / 2, part.Height / 2), 1, mirror ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
            }
        }
    }
}
