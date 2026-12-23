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
    private readonly Texture2D radiance;

    // A premultiplied, zero-alpha light adds radiance in the normal sprite pass.
    // Keep the static shadow map cached even when many lights are moving.
    private static Texture2D LightFalloff(GraphicsDevice device)
    {
        const int size = 96;
        var pixels = new Color[size * size];
        for (int i = 0; i < pixels.Length; i++)
        {
            float x = (i % size + .5f) * 2 / size - 1, y = (i / size + .5f) * 2 / size - 1;
            float v = Math.Max(0, 1 - MathF.Sqrt(x * x + y * y));
            pixels[i] = new Color(v * v, v * v, v * v, 0f);
        }
        var result = new Texture2D(device, size, size);
        result.SetData(pixels);
        return result;
    }

    private void Glow(int x, int y, int rx, int ry, Color tint, float level, bool wrap = true)
    {
        if (level <= .005f) return;
        var color = tint * Math.Min(.64f, level);
        for (int j = wrap && y + ry > Height ? -Height : 0; j <= (wrap && y < ry ? Height : 0); j += Height)
        for (int i = wrap && x + rx > Width ? -Width : 0; i <= (wrap && x < rx ? Width : 0); i += Width)
            batch.Draw(radiance, new Rectangle(x + i - rx, y + j - ry, rx * 2, ry * 2), color);
    }

    private static Color PhaseLight(BossMode mode, int phase) => mode switch
    {
        BossMode.Colossus => phase >= 3 ? Ember : phase == 2 ? Brass : new Color(130, 172, 255),
        BossMode.Collector => phase >= 3 ? Violet : phase == 2 ? Ember : Brass,
        _ => phase >= 3 ? Ember : phase == 2 ? Violet : Ice
    };

    private void DrawAtmosphere(CoopWorld w)
    {
        bool scene = false;
        bool steady = GameFeelTuning.Current.ReducedFlashes;
        foreach (ref readonly var b in w.Bosses)
        {
            if (!b.Pending || b.Mode is not (BossMode.Bell or BossMode.Colossus or BossMode.Collector)) continue;
            int id = b.ActorSlot;
            ref readonly var actor = ref w.Actors[id];
            int age = w.Tick - actor.SpawnStart;
            if (age < 0) continue;
            int x = actor.X / Scale, y = actor.Y / Scale - 18;
            float a = Direction.Ambient * .01f * Math.Clamp(age / 30f, 0, 1);
            if (b.Stage == EncounterStage.Finishing)
                a *= Math.Clamp((b.FinishUntil - w.ActionTick) / (float)Math.Max(1, w.Tuning.Boss.FinaleTicks), 0, 1);
            int phase = b.Phase + (b.Stage == EncounterStage.Transition ? 1 : 0);
            int t = w.ActionTick;
            float u = b.Stage == EncounterStage.Transition ? b.Motion.Age(t) / (float)Math.Max(1, b.Motion.Duration)
                : (t - b.PhaseStart) / 30f;
            var tint = Color.Lerp(PhaseLight(b.Mode, Math.Max(phase - 1, 1)), PhaseLight(b.Mode, phase), Math.Clamp(u, 0, 1));
            if (b.Mode == BossMode.Collector && w.BossVulnerable(b.ActorSlot))
                tint = b.Overloaded || w.Tuning.LegacyCollectorExchange ? Ice : Color.Lerp(tint, Ice, .56f);
            float pulse = steady ? 1 : 1 + .11f * MathF.Sin(t * .065f);
            if (b.Mode == BossMode.Bell && b.Motion.Step == BossStep.Crash && !steady)
                Box(0, 0, Width, Height, new Color(7, 5, 25) * (Math.Clamp(u, 0, 1) * a * .39f));
            if (!scene)
            {
                scene = true;
                Box(0, 0, Width, Height, new Color(7, 4, 28) * (a * (.16f + phase * .055f)));
                Glow(210, 35, 240, 193, tint, a * .18f * pulse, false);
                for (int side = -1; side <= 1; side += 2)
                {
                    int window = 210 + 134 * side;
                    Glow(window, 92, 51, 107, tint, a * (phase * .07f + .18f), false);
                    Glow(window, 198, 58, 12, tint, a * .27f, false);
                    // Thin beams through the two nave windows.
                    if (b.Mode == BossMode.Bell) continue;
                    for (int j = 0; j < 120; j++)
                    {
                        int start = window - side * (j / 3);
                        var lit = tint * (a * (1 - j / 120f) * .065f);
                        Box(start - 12, j + 76, 16, 1, lit);
                        Box(start + 7, j + 76, 3, 1, lit);
                    }
                }
                if (!GameFeelTuning.Current.ReducedMotion)
                    for (int i = 0; i < 27; i++)
                    {
                        int k = (i * 71 + t / (2 + i % 4)) % 180;
                        int px = (i * 137 + (int)(MathF.Sin((t + i * 47) * .033f) * 6) + Width) % Width;
                        Box(px, 200 - k, 1, 1, tint * (a * .43f * MathF.Sin(k * MathF.PI / 180)));
                    }
            }
            Glow(x, y, 100, 81, tint, a * pulse * .46f);
            if (b.Mode == BossMode.Bell && w.BossVulnerable(id))
            {
                var eye = w.BellMuzzle(id);
                Glow(eye.X / Scale, eye.Y / Scale, b.OpenCore ? 47 : 22, b.OpenCore ? 28 : 13,
                    b.OpenCore ? Ember : Brass, a * pulse * .43f);
            }
            for (int i = 0; i < w.Parts.Length; i++)
            {
                var p = w.Parts[i];
                if (p.Owner == id && p.Role == PartRole.Container && p.Health > 0)
                    Glow(x, y + 7, 42, 44, b.Emitter.Step == BossStep.Recover ? Ice : Ember, a * pulse * .39f);
                if (p.Owner != id || !p.IsHand && (p.Role != PartRole.Rack || p.Health == 0 || b.Phase == 1 && p.Target > 0)) continue;
                var pos = w.PartRect(i).Center;
                Glow(pos.X, pos.Y, 42, 44, p.IsHand ? Ember : tint, a * pulse * .39f);
            }
        }
        if (!scene || steady) return;
        int limit = 8;
        for (int i = 0; i < bossFilm.Count && limit > 0; i++)
        {
            var cue = bossFilm[i];
            if (cue.Moment == BossMoment.Fragment) continue;
            var track = Direction.At(cue.Moment, ShowTrack.Light);
            int duration = BossDirection.Duration(cue.Moment, w.Tuning.Boss, cue.Detail);
            float amount = track.Sample(BossPlayback.Age(w, cue), duration);
            if (amount <= 0) continue;
            int size = cue.Moment is BossMoment.Phase or BossMoment.Defeat or BossMoment.Shatter ? 185 : 64;
            Glow(cue.X / Scale, cue.Y / Scale, size, size, Palette(track.Hue, Material(cue)), .47f * amount);
            limit--;
        }
    }
}
