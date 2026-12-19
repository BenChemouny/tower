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
    private Texture2D bossDetails;
    private BossPlayback bossFilm;
    private BossDirection Direction => bossFilm.Direction;
    private static readonly Color Brass = new(255, 202, 112), Ice = new(133, 255, 231);
    private static readonly Color Ember = new(255, 96, 69), Violet = new(209, 132, 255);

    private void Detail(int x, int y, Rectangle src, Color tint, bool mirror = false) =>
        batch.Draw(bossDetails, new Vector2(x, y), src, tint, 0, Vector2.Zero, 1,
            mirror ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);

    private void Cog(int x, int y, int time, float intensity) =>
        Detail(x - 7, y - 7, new Rectangle(94 + (time / 5 & 3) * 16, 49, 15, 15), Color.White * intensity);

    private void Awaken(CoopWorld w, in BossState b)
    {
        var actor = w.Actors[b.ActorSlot];
        int t = w.Tick - actor.SpawnStart;
        if (t < 0) return;
        int x = actor.X / Scale, y = actor.Y / Scale - 18;
        var track = Direction.At(BossMoment.Entrance, ShowTrack.Animation);
        float strength = track.Sample(t, WaveIntroTicks);
        int motion = GameFeelTuning.Current.ReducedMotion ? 0 : (int)(strength * Direction.Motion / 100 * 24);
        float fade = Math.Min(1, t / 40f);
        if (b.Mode == BossMode.Bell)
        {
            BellChain(x - 32 - motion, x - 4, y - 14);
            BellChain(x + 32 + motion, x + 4, y - 14);
        }
        if (b.Mode == BossMode.Colossus)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                int cx = x + side * 79;
                Cog(cx, y + 29, side * (t + motion * 3), fade);
                for (int j = 0; j < 5; j++)
                    if (t >= 40 + j * 9)
                        Box(x + side * (72 - j * 12), y + 29 - j * 3, 3, 1, Brass);
            }
        }
        if (b.Mode == BossMode.Collector && !w.Tuning.LegacyCollectorRacks)
        {
            int radius = 12 + motion;
            for (int k = 0; k < 8; k++)
            {
                float angle = k * MathF.PI / 4 + motion * .05f;
                Box(x + (int)(MathF.Cos(angle) * radius), y + 7 + (int)(MathF.Sin(angle) * radius), 2, 2, Ember * fade);
            }
        }
        else if (b.Mode == BossMode.Collector)
        {
            int radius = 20 + motion * 2;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int pos = x + sign * radius;
                Detail(pos - 7, y - 13, new(128, 8, 15, 24), Color.White * fade, sign > 0);
                Box(pos, y - 10 - motion, 1, 20 + 2 * motion, Ice * (.75f * fade));
            }
        }
    }

    private void DrawPhaseChange(CoopWorld w, in BossState b)
    {
        int id = b.ActorSlot;
        int x = w.Actors[id].X / Scale, y = w.Actors[id].Y / Scale - 18;
        float surge = bossFilm.Strength(w, id, BossMoment.Phase, ShowTrack.Animation);
        float exposed = bossFilm.Strength(w, id, BossMoment.Expose, ShowTrack.Animation);
        bool reduced = GameFeelTuning.Current.ReducedMotion;
        if (surge > 0 || exposed > 0)
        {
            int phase = b.Phase + (b.Stage == EncounterStage.Transition ? 1 : 0);
            float a = Math.Min(1, Math.Max(surge, exposed));
            var style = Direction.At(exposed > surge ? BossMoment.Expose : BossMoment.Phase, ShowTrack.Animation);
            var color = Palette(style.Hue, exposed > surge ? Ice : PhaseLight(b.Mode, phase));
            for (int side = -1; side <= 1; side += 2)
            {
                int spread = reduced ? 0 : (int)((1 - a) * 36);
                if (b.Mode == BossMode.Colossus)
                {
                    for (int i = 0; i < 6; i++)
                    {
                        int cx = x + side * (25 + 9 * i);
                        int cy = y + 4 + i * (9 - i);
                        Box(cx, cy, 5, 2, color * Math.Clamp(2 * a - i * .13f, 0, 1));
                    }
                    Glow(x + side * 79, y + 29, 46, 46, color, a * .49f);
                }
                else if (b.Mode == BossMode.Collector)
                {
                    int edge = x + side * (24 + spread);
                    for (int j = -18; j <= 18; j += 3)
                        Box(FixedMath.Wrap(edge - side * Math.Abs(j) / 2, Width),
                            FixedMath.Wrap(y + j, Height), 2, 2, color * a);
                }
                else
                {
                    int at = w.Actors[id].PatrolX / Scale - (phase == 2 ? 32 : 0);
                    for (int j = 0; j < 4; j++)
                        Box(at + side * (spread + j * 3), 8 + j * 2, 2, 2, color * a);
                }
            }
        }
        if (b.Mode != BossMode.Colossus) return;
        float strike = bossFilm.Strength(w, id, BossMoment.Plate, ShowTrack.Animation);
        if (strike <= 0) return;
        for (int i = 0; i < bossFilm.Count; i++)
        {
            var cue = bossFilm[i];
            if (cue.Actor != id || cue.Moment != BossMoment.Plate) continue;
            for (int n = -3; n <= 3; n++)
            {
                float angle = cue.Detail * MathF.PI / 4 + n * .10f;
                int r = 20 + (reduced ? 0 : (int)(strike * 5));
                Box(x + (int)(MathF.Cos(angle) * r), y - 2 + (int)(MathF.Sin(angle) * r), 2, 2, Brass * strike);
            }
            break;
        }
    }

    private void DrawMechanisms(CoopWorld w)
    {

        foreach (ref readonly var b in w.Bosses)
        {
            if (b.Stage == EncounterStage.Introduction) Awaken(w, b);
            if (b.Stage is not (EncounterStage.Active or EncounterStage.Transition)) continue;
            int id = b.ActorSlot;
            int t = bossFilm.AnimationTick(w, id);
            DrawPhaseChange(w, b);
            float hit = Math.Min(1, bossFilm.Strength(w, id, BossMoment.Hit, ShowTrack.Animation));
            int x = w.Actors[id].X / Scale, y = w.Actors[id].Y / Scale;
            if (b.Mode == BossMode.Colossus)
            {
                int cy = y - HeadRadius;
                for (int side = -1; side <= 1; side += 2)
                {
                    Cog(x + side * 79, cy + 31, side * t * b.Phase, .85f);
                    if (b.Phase >= 2)
                        for (int j = 0; j < 4; j++)
                            Box(x + side * (37 + j * 6), cy + 18 + j * 4, 2, 1, b.Phase == 2 ? Brass : Ember);
                }
            }
            if (b.Mode != BossMode.Collector) continue;
            for (int dx = -Width; dx <= Width; dx += Width)
            for (int dy = -Height; dy <= Height; dy += Height)
            {
                int cx = x + dx, cy = y + dy - 18;
                if (cx < -65 || cx > Width + 65 || cy < -38 || cy > Height + 38) continue;
                bool open = b.Emitter.Step == BossStep.Recover;
                if (!w.Tuning.LegacyCollectorRacks)
                {
                    float release = bossFilm.Strength(w, id, BossMoment.Release, ShowTrack.Animation);
                    float energy = bossFilm.Strength(w, id, BossMoment.Capture, ShowTrack.Animation);
                    int lift = GameFeelTuning.Current.ReducedMotion ? 0 : (t / 5) % 5;
                    Box(cx - 4, cy - 21 - lift, 1, 2, Ember * .85f);
                    if (open || hit > 0)
                        Box(cx - 1, cy + 5, 3, 3, Color.Lerp(Ice, Color.White, hit) * Math.Min(1, hit + .6f));
                    // Flash the brass catches, leaving the contents visible.
                    float glint = Math.Max(release, energy);
                    if (glint > 0)
                        for (int side = -1; side <= 1; side += 2)
                            Box(cx + side * 16 - 1, cy + 5, 3, 2, Color.White * glint);
                    continue;
                }
                int flutter = (int)(2 * MathF.Sin(t * .09f)) + (int)(hit * 4);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    int wing = cx + sign * (open ? 22 : 12);
                    Detail(sign == 1 ? wing - 14 : wing, cy + 6 + flutter, new(128, 8, 15, 24), Color.White, sign == 1);
                }
                for (int slot = 0; slot < w.Parts.Length; slot++)
                {
                    var rack = w.Parts[slot];
                    if (rack.Owner != id || rack.Role != PartRole.Rack || rack.Health == 0 || b.Phase == 1 && rack.Target == 1) continue;
                    float recoil = bossFilm.Strength(w, id, BossMoment.Release, ShowTrack.Animation, slot);
                    int rx = cx + rack.Target * w.Tuning.Boss.Collector.RackOffset;
                    int ry = cy - rack.Height / 2 - 2 - (int)(recoil * 4);
                    Cog(rx, ry, t * rack.Target, .85f);
                    float energy = bossFilm.Strength(w, id, BossMoment.Capture, ShowTrack.Animation, slot);
                    if (energy > 0) Box(cx + (int)((rx - cx) * energy) - 1, cy - 1, 3, 3, Color.White);
                }
                if (open || hit > 0)
                    Box(cx - 1, cy - 1, 3, 3, Color.Lerp(Ice, Color.White, hit));
            }
        }
    }
}
