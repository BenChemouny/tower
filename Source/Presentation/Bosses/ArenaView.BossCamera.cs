using System;
using Microsoft.Xna.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private void FrameBoss(CoopWorld w, bool confirmed, ref Matrix transform, ref Rectangle backdrop)
    {
        if (GameFeelTuning.Current.ReducedMotion)
        {
            transform.M41 = transform.M42 = 0;
            return;
        }
        foreach (ref readonly var b in w.Bosses)
        {
            if (b.Mode is not (BossMode.Bell or BossMode.Colossus or BossMode.Collector) ||
                !b.Pending && b.Stage != EncounterStage.Completed) continue;
            var actor = w.Actors[b.ActorSlot];
            int age = w.Tick - actor.SpawnStart;
            if (age < 0 || b.Stage == EncounterStage.Completed && !w.RunEnded) continue;
            var shake = bossFilm.Shake(w);
            transform.M41 = Math.Clamp(transform.M41 + shake.X, -4, 4);
            transform.M42 = Math.Clamp(transform.M42 + shake.Y, -4, 4);
            if (b.Stage == EncounterStage.Introduction && w.RunStartTick == 0 &&
                Direction.Entrance == EntranceStyle.Ceremony)
            {
                // Intro players can still move. Move only the scenery.
                float strength = Direction.At(BossMoment.Entrance, ShowTrack.Animation).Sample(age, WaveIntroTicks);
                int pull = (int)(12 * strength * Direction.Motion / 100);
                backdrop.Inflate(pull * 7 / 4, pull);
            }
            if (confirmed && w.Phase == RunPhase.Victory && b.Stage == EncounterStage.Completed)
            {
                float u = Math.Clamp((w.Tick - w.RunEndTick) / 60f, 0, 1);
                float zoom = .055f * u * u * (3 - 2 * u) * Direction.Motion / 100;
                transform = Matrix.CreateScale(1 + zoom, 1 + zoom, 1) * Matrix.CreateTranslation(
                    -Math.Clamp(actor.X / Scale, 0, Width) * zoom, -Math.Clamp(actor.Y / Scale, 0, Height) * zoom, 0);
            }
            return;
        }
    }
}
