using System;
using Microsoft.Xna.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using Tower.UI;
using static Tower.Simulation.CoopWorld;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private CrownCanvas bossGlass;

    private static string BossName(BossMode mode) => mode switch
    {
        BossMode.Bell => "THE LAST TOLL",
        BossMode.Colossus => "CATHEDRAL COLOSSUS",
        BossMode.Collector => "THE COLLECTOR",
        _ => "OUROBOROS"
    };

    private static Rectangle Crest(BossMode mode) => new(mode switch
    {
        BossMode.Bell => 0, BossMode.Colossus => 32, BossMode.Collector => 64, _ => 96
    }, 0, 32, 32);

    private static bool Crowded(CoopWorld w, Rectangle bounds)
    {
        for (int slot = 0; slot < w.PlayerCount; slot++)
        {
            var a = w.Actors[slot];
            if (w.IsTangible(slot) && bounds.Contains(a.X / Scale, a.Y / Scale - 8)) return true;
        }
        return false;
    }

    // Native UI pass deliberately excludes arena shake. Reuse the Crown Glass font,
    // ornaments and virtual coordinates in play, editor previews and recordings.
    private void DrawBossHud(CoopWorld w)
    {
        int row = 0;
        foreach (ref readonly var b in w.Bosses)
        {
            if (b.Mode is not (BossMode.Bell or BossMode.Colossus or BossMode.Collector) ||
                !b.Pending || b.MaxHealth <= 0 || w.Tick < w.Actors[b.ActorSlot].SpawnStart) continue;
            if (row == 0)
            {
                batch.Begin(samplerState: Microsoft.Xna.Framework.Graphics.SamplerState.PointClamp);
                bossGlass.Bind(batch, new Rectangle(0, 0, Width, Height));
            }
            if (row == 0 && b.Stage == EncounterStage.Introduction) DrawBossTitle(w, b);
            DrawHealth(w, b, row++);
        }
        if (row != 0) batch.End();
    }

    private void DrawBossTitle(CoopWorld w, in BossState b)
    {
        bool quick = w.RunStartTick > 0 || Direction.Entrance == EntranceStyle.Quick;
        int t = w.Tick - w.Actors[b.ActorSlot].SpawnStart;
        int duration = quick ? Math.Min(32, Direction.TitleTicks) : Direction.TitleTicks;
        if (t >= duration) return;
        float fade = Math.Clamp(Math.Min(t / 8f, (duration - t) / 10f), 0, 1);
        int y = quick ? 47 : 147;
        if (!quick)
            for (int i = 0; i < w.PlayerCount; i++)
                if (w.Arena.Spawn(i).Y is > 123 and < 178) { y = 191; break; }
        bool crowded = Crowded(w, new Rectangle(45, y - 24, 330, 50));
        float opacity = fade * (crowded ? .24f : .98f);
        if (!GameFeelTuning.Current.ReducedMotion) y += (int)(10 * (1 - fade) * (1 - fade));
        bossGlass.Opacity = opacity;
        var light = PhaseLight(b.Mode, 1);
        int extent = (int)((quick ? 99 : 155) * (1 - MathF.Pow(1 - fade, 3)));
        int h = quick ? 9 : 20;
        Box(210 - extent, y - h, extent * 2, h * 2, CrownCanvas.Dark * (opacity * .9f));
        for (int sign = -1; sign <= 1; sign += 2)
        {
            int x = 210 + sign * extent;
            Box(210 - extent, y + sign * h, extent * 2, 1, Brass * (opacity * .69f));
            Box(x - 2, y - 2, 5, 5, CrownCanvas.Dark * opacity);
            Box(x - 1, y - 1, 3, 3, Brass * opacity);
            Box(x, y, 1, 1, Color.White * opacity);
            if (!quick)
            {
                Box(x + sign * 6, y - 6, 1, 13, Brass * (opacity * .75f));
                Box(x + sign * 10, y - 2, 1, 5, light * opacity);
            }
        }
        if (!quick)
        {
            bossGlass.Image(bossDetails, Crest(b.Mode), 420, 2 * y - 52, Color.White, 2);
            string hint = b.Mode switch
            {
                BossMode.Bell => "STRIKE THE EYE FROM BELOW",
                BossMode.Colossus => "BREAK THE SEAL FROM EVERY SIDE",
                _ => "FEED THE LANTERN   /   DEFLECT THE RETURN"
            };
            bossGlass.Text(hint, 420, 2 * y + 21, light, outline: true);
        }
        bossGlass.Text(BossName(b.Mode), 420, 2 * y - (quick ? 0 : 9), new Color(255, 236, 196),
            quick ? 1 : 2, outline: true);
        bossGlass.Opacity = 1;
    }

    // Replace only the existing crest, and only for the last two gaps in a cycle.
    private bool DrawSealGaps(CoopWorld world, int id, int x, int y, float alpha)
    {
        if (!GameFeelTuning.Current.ShowSealGaps) return false;
        int mask = 0;
        for (int i = 0; i < 8; i++)
            if (world.HeadArmored(id, i)) mask |= 1 << i;
        if (mask == 255 || System.Numerics.BitOperations.PopCount((uint)mask) < 6) return false;
        ReadOnlySpan<int> axis = [6, 4, 0, -4, -6, -4, 0, 4];
        for (int i = 0; i < 8; i++)
        {
            bool open = (mask & (1 << i)) == 0;
            int dx = axis[i], dy = axis[(i + 6) % 8];
            int size = open ? 3 : 2;
            Box(x + dx - 1, y + dy - 1, size, size, (open ? Color.Wheat : new Color(91, 96, 125)) * alpha);
        }
        Box(x - 1, y - 1, 3, 3, Brass * alpha);
        return true;
    }

    private void DrawHealth(CoopWorld w, in BossState b, int row)
    {
        const int x = 270, length = 139;
        int y = 5 + 23 * row;
        var dark = CrownCanvas.Dark;
        var hp = w.Actors[b.ActorSlot].Health;
        float a = Crowded(w, new Rectangle(x - 30, y - 10, 190, 43)) ? .27f : .94f;
        if (b.Stage == EncounterStage.Finishing)
            a *= Math.Clamp((b.FinishUntil - w.ActionTick) / (float)Math.Max(1, w.Tuning.Boss.FinaleTicks), 0, 1);
        bossGlass.Opacity = a;
        float change = bossFilm.Strength(w, b.ActorSlot, BossMoment.Phase, ShowTrack.Animation);
        if (change > 0)
        {
            int phase = b.Phase + (b.Stage == EncounterStage.Transition ? 1 : 0);
            var light = PhaseLight(b.Mode, phase);
            for (int j = 0; j < 4; j++)
                Box(x - 18 - j * 3, y + 4, 2, 10, light * (a * change));
        }
        Box(x - 16, y - 1, length + 20, 19, dark * (a * .91f));
        Box(x - 15, y - 1, length + 18, 1, Brass * (.54f * a));
        if (b.Mode != BossMode.Colossus || hp <= 0 || !DrawSealGaps(w, b.ActorSlot, x - 8, y + 8, a))
            bossGlass.Image(bossDetails, Crest(b.Mode), 511, 2 * y + 15, Color.White);
        bossGlass.Text(BossName(b.Mode), x * 2 + length, 2 * y + 10, new Color(255, 226, 171));
        int top = y + 11;
        Box(x, top, length, 4, new Color(83, 46, 69) * a);
        int fill = length * Math.Max(0, hp) / b.MaxHealth;
        var color = b.Mode == BossMode.Colossus ? Brass : new Color(251, 112, 100);
        if (fill > 0)
        {
            Box(x, top, fill, 4, color * a);
            Box(x, top, fill, 1, Color.White * (.5f * a));
        }
        float damage = Math.Max(bossFilm.Strength(w, b.ActorSlot, BossMoment.Hit, ShowTrack.Animation),
            bossFilm.Strength(w, b.ActorSlot, BossMoment.Plate, ShowTrack.Animation));
        if (fill < length && damage > 0) Box(x + fill, top, Math.Max(1, length / b.MaxHealth), 4, Color.White * (a * damage));
        if (b.MaxHealth <= 32)
            for (int i = 1; i < b.MaxHealth; i++)
                Box(x + i * length / b.MaxHealth, top, 1, 4, dark * a);
        if (b.Mode == BossMode.Colossus)
        {
            for (int i = 8; i < b.MaxHealth && b.MaxHealth <= 128; i += 8)
                Box(x + i * length / b.MaxHealth - 1, top - 1, 2, 6, Color.White * a);
        }
        else
        {
            for (int phase = 2; phase <= 3; phase++)
            {
                int gate = b.Mode == BossMode.Bell ? w.BellGate(b, phase) :
                    b.MaxHealth * (phase == 2 ? w.Tuning.Boss.PhaseTwoPercent : w.Tuning.Boss.Collector.LastPhasePercent) / 100;
                if (gate > 0) Box(x + gate * length / b.MaxHealth, top - 1, 1, 6, Color.White * a);
            }
        }
        if (b.Mode == BossMode.Collector)
        {
            int total = w.CollectorThreshold(b.ActorSlot);
            for (int i = 0; i < total; i++)
                Box(x + i * length / total, top + 5, length / total - 1, 2,
                    (b.Overloaded || w.Tuning.LegacyCollectorExchange && b.Emitter.Step == BossStep.Recover ? Ice : i < b.Counter ? Brass : new Color(77, 65, 90)) * a);
        }
        bossGlass.Opacity = 1;
    }
}
