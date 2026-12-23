using System;
using Microsoft.Xna.Framework.Audio;
using Tower.Session.Configuration;
using Tower.Session.Playback;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class GameAudio
{
    private readonly SoundEffectInstance[] stems = new SoundEffectInstance[3];
    private readonly record struct Voice(SoundEffectInstance Instance, BossCue Cue, float Level);
    private readonly Voice[] voices = new Voice[12];
    private int nextVoice, revision;
    private CoopWorld scoring;
    private int scoreRun, scoreTick, scoreGeneration, scoreSlot;
    private bool heard, resolved;
    private float duck;

    private static string Theme(BossMode mode) => mode switch
    {
        BossMode.Bell => "bell", BossMode.Colossus => "stone", _ => "vault"
    };

    private void LoadBossAudio()
    {
        foreach (var name in new[] { "toll", "chain", "stroke", "ratchet", "plate", "split", "latch",
            "eject", "reveal", "eye", "fall", "clear", "last", "close", "bronze", "scrape", "clap",
            "brace", "spin", "recoil", "overload", "cascade" })
            Load("boss-" + name);
        if (GameFeelTuning.Current.MusicVolume == 0) return;
        foreach (var theme in new[] { "bell", "stone", "vault" })
            for (int i = 0; i < stems.Length; i++)
                Load($"boss-{theme}-{i}", optional: true);
    }

    public void BeginAudioFrame()
    {
        if (!heard && scoring != null) StopScore();
        heard = false;
    }

    private void StopScore()
    {
        for (int i = 0; i < voices.Length; i++)
        {
            voices[i].Instance?.Dispose();
            voices[i] = default;
        }
        for (int i = 0; i < stems.Length; i++)
        {
            stems[i]?.Dispose();
            stems[i] = null;
        }
        scoring = null;
        resolved = false;
        duck = 0;
    }

    private void StartScore(CoopWorld w, BossState b)
    {
        StopScore();
        scoring = w;
        scoreSlot = b.ActorSlot;
        scoreGeneration = b.Generation;
        scoreRun = w.RunStartTick;
        scoreTick = w.Tick;
        // Allocate first, then start the same-length stems in one audio update.
        // Silent layers keep playing, so changes of phase never restart a bar.
        for (int i = 0; i < stems.Length; i++)
        {
            if (!clips.TryGetValue($"boss-{Theme(b.Mode)}-{i}", out var clip)) continue;
            var s = stems[i] = clip.CreateInstance();
            s.IsLooped = true;
            s.Volume = 0;
        }
        foreach (var s in stems) s?.Play();
    }

    private static string SoundFor(BossCue c) => c.Moment switch
    {
        BossMoment.Entrance or BossMoment.Ready => c.Mode switch
        {
            BossMode.Colossus => "ratchet", BossMode.Collector => "latch", _ => "toll"
        },
        BossMoment.Phase => c.Mode switch
        {
            BossMode.Colossus => "stroke", BossMode.Collector => "reveal", _ => "chain"
        },
        BossMoment.Lock when c.Mode == BossMode.Bell => "bell-eye-lock",
        BossMoment.Fire when c.Mode == BossMode.Bell => "bell-eye-pulse",
        BossMoment.Impact when c.Mode == BossMode.Bell => "bronze",
        BossMoment.Hit when c.Mode == BossMode.Bell && c.Phase < 3 => "close",
        BossMoment.Defeat when c.Mode == BossMode.Bell => "last",
        BossMoment.Impact when c.Detail == (int)PartStep.Clap => "clap",
        BossMoment.Impact when c.Detail == (int)PartStep.Sweep => "scrape",
        BossMoment.Lock when c.Mode == BossMode.Collector => c.Weapon switch
        {
            CoopWorld.ProjectileKind.Spear => "brace",
            CoopWorld.ProjectileKind.Chakram => "spin", _ => "ratchet"
        },
        BossMoment.Expose when c.Mode == BossMode.Collector => c.Detail == 1 ? "overload" : "recoil",
        BossMoment.Defeat when c.Mode == BossMode.Collector => "cascade",
        BossMoment.Lock => "eye",
        BossMoment.Windup => "ratchet",
        BossMoment.Impact => "stroke",
        BossMoment.Fire => "eye",
        BossMoment.Hit => "plate",
        BossMoment.Plate => "plate",
        BossMoment.Break or BossMoment.Shatter => "split",
        BossMoment.Capture => "latch",
        BossMoment.Release => "eject",
        BossMoment.Expose => "reveal",
        BossMoment.Defeat => "fall",
        _ => null
    };

    private void ShapeAccents(CoopWorld w, BossPlayback film, bool paused)
    {
        for (int i = 0; i < voices.Length; i++)
        {
            var (voice, cue, volume) = voices[i];
            if (voice == null) continue;
            var edit = film.Direction.At(cue.Moment, ShowTrack.Sound);
            int duration = BossDirection.Duration(cue.Moment, w.Tuning.Boss, cue.Detail);
            int age = BossPlayback.Age(w, cue);
            if (voice.State == SoundState.Stopped || age < 0 || age >= edit.Last(duration))
            {
                voice.Dispose();
                voices[i] = default;
                continue;
            }
            if (paused && voice.State == SoundState.Playing) voice.Pause();
            if (!paused && voice.State == SoundState.Paused) voice.Resume();
            voice.Volume = Math.Clamp(volume * edit.Sample(age, duration) * film.Direction.Sound / 100f, 0, 1);
        }
    }

    // One hit can complete a cycle, cross a phase threshold and end the fight.
    private static bool StrongerSealSound(BossPlayback film, BossCue cue)
    {
        if (cue.Mode != BossMode.Colossus) return false;
        for (int i = 0; i < film.Count; i++)
        {
            var other = film[i];
            if (other.Actor != cue.Actor || other.ActionTick != cue.ActionTick || other.Run != cue.Run) continue;
            if (other.Moment == BossMoment.Defeat ||
                other.Moment == BossMoment.Shatter && cue.Moment != BossMoment.Shatter) return true;
        }
        return false;
    }

    // Consume only delivered events. Repeated draws and unconfirmed inputs
    // cannot play an accent twice. Group simultaneous volleys by sound.
    private void PlayAccents(CoopWorld w, BossPlayback film)
    {
        Span<int> group = stackalloc int[4];
        int count = 0;
        for (int i = 0; i < film.Count; i++)
        {
            var cue = film[i];
            if (!film.TakeSound(w, i)) continue;
            if (cue.Moment is BossMoment.Plate or BossMoment.Shatter or BossMoment.Phase &&
                StrongerSealSound(film, cue)) continue;
            string key = SoundFor(cue);
            if (key == null || count == group.Length || group[..count].Contains((int)cue.Moment)) continue;
            group[count++] = (int)cue.Moment;
            float level = cue.Moment switch
            {
                BossMoment.Defeat or BossMoment.Shatter or BossMoment.Impact => .62f,
                BossMoment.Ready or BossMoment.Phase or BossMoment.Expose => .46f,
                BossMoment.Hit or BossMoment.Fire or BossMoment.Windup => .21f,
                _ => .34f
            };
            var edit = film.Direction.At(cue.Moment, ShowTrack.Sound);
            float pitch = edit.Pitch / 12f + (cue.Moment == BossMoment.Capture ? cue.Detail / 36f : 0);
            if (cue.Mode == BossMode.Bell)
            {
                if (cue.Moment == BossMoment.Fire) pitch += (1 - cue.Detail % 3) * .125f;
                if (cue.Moment == BossMoment.Phase && cue.Detail == 3) pitch -= .28f;
                if (cue.Moment == BossMoment.Hit && cue.Phase < 3)
                    foreach (var v in voices)
                        if (v.Instance != null && v.Cue.Actor == cue.Actor && v.Cue.Moment is BossMoment.Lock or BossMoment.Fire)
                            v.Instance.Stop();
            }
            string asset = key is "bell-eye-lock" or "bell-eye-pulse" ? key : "boss-" + key;
            if (film.Direction.Sound == 0 || !clips.TryGetValue(asset, out var clip)) continue;
            float volume = level * GameFeelTuning.Current.BossVolume;
            if (volume <= 0) continue;
            int slot = nextVoice;
            nextVoice = (slot + 1) % voices.Length;
            voices[slot].Instance?.Dispose();
            var voice = clip.CreateInstance();
            voices[slot] = new Voice(voice, cue, volume);
            voice.Pitch = Math.Clamp(pitch, -1, 1);
            voice.Volume = Math.Clamp(volume * edit.Gain * film.Direction.Sound / 10000f, 0, 1);
            voice.Play();
            duck = Math.Max(duck, level * .72f);
        }
    }

    public void Score(CoopWorld w, BossPlayback film, bool paused, bool confirmed)
    {
        if (silent) return;
        try
        {
            foreach (ref readonly var b in w.Bosses)
            {
                if (b.Mode is not (BossMode.Bell or BossMode.Colossus or BossMode.Collector) ||
                    !b.Pending && b.Stage != EncounterStage.Completed || w.Tick < w.Actors[b.ActorSlot].SpawnStart) continue;
                if (!b.Pending && !w.RunEnded) continue;
                heard = true;
                if (scoring != w || scoreRun != w.RunStartTick || scoreGeneration != b.Generation ||
                    scoreSlot != b.ActorSlot || revision != film.Revision)
                {
                    StartScore(w, b);
                    revision = film.Revision;
                }
                if (!paused) PlayAccents(w, film);
                ShapeAccents(w, film, paused);
                if (!resolved && w.Phase == CoopWorld.RunPhase.Victory && confirmed)
                {
                    resolved = true;
                    if (!paused && b.Mode != BossMode.Bell && w.Tick - w.RunEndTick < 45) Play("boss-clear", .4f * film.Direction.Sound / 100);
                }
                if (GameFeelTuning.Current.MusicVolume == 0) return;
                float dt = Math.Clamp(w.Tick - scoreTick, 0, 6);
                scoreTick = w.Tick;
                duck = Math.Max(0, duck - dt / 32);
                float mix = GameFeelTuning.Current.MusicVolume * film.Direction.Music * .01f;
                float accent = 0;
                for (int i = 0; i < film.Count; i++)
                {
                    var c = film[i];
                    if (c.Actor != b.ActorSlot || c.Moment == BossMoment.Fragment) continue;
                    var edit = film.Direction.At(c.Moment, ShowTrack.Music);
                    accent = Math.Max(accent, edit.Sample(BossPlayback.Age(w, c),
                        BossDirection.Duration(c.Moment, w.Tuning.Boss, c.Detail)));
                }
                mix *= (1 - duck) * Math.Clamp(1 - accent * .22f, .5f, 1);
                if (confirmed && w.RunEnded) mix = 0;
                if (b.Mode == BossMode.Bell && b.Motion.Step == BossStep.Crash)
                    mix *= Math.Clamp(1 - b.Motion.Age(w.ActionTick) * 2f / Math.Max(1, b.Motion.Duration), 0, 1);
                if (b.Stage == EncounterStage.Finishing) mix *= b.Mode == BossMode.Bell ? 0 : .2f;
                bool exposed = b.Mode == BossMode.Collector && b.Emitter.Step == BossStep.Recover;
                for (int i = 0; i < stems.Length; i++)
                {
                    if (stems[i] is not { } s) continue;
                    if (paused && s.State == SoundState.Playing) s.Pause();
                    if (!paused && s.State == SoundState.Paused) s.Resume();
                    float target = i switch
                    {
                        0 => .75f,
                        1 => exposed ? .14f : b.Phase >= 2 ? .8f : b.Phase == 1 ? .23f : 0,
                        _ => b.Phase >= 3 || exposed ? .66f : b.Phase == 2 ? .17f : 0
                    };
                    s.Volume = Math.Clamp(s.Volume + (target * mix - s.Volume) * (.12f * dt), 0, 1);
                }
                return;
            }
            if (scoring != null) StopScore();
        }
        catch (NoAudioHardwareException)
        {
            StopScore();
            silent = true;
        }
        catch (InstancePlayLimitException)
        {
            // The shared device can run out of voices during a burst. Retry
            // on the next frame instead of disabling every audio bus.
            StopScore();
        }
    }
}
