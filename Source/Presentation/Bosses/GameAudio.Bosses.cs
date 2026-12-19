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
            "eject", "reveal", "eye", "fall", "clear" })
            Load("boss-" + name);
        foreach (var theme in new[] { "bell", "stone", "vault" })
            for (int i = 0; i < stems.Length; i++)
                Load($"boss-{theme}-{i}");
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
        BossMoment.Lock => c.Mode == BossMode.Collector ? "ratchet" : "eye",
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
            if (film.Direction.Sound == 0 || !clips.TryGetValue("boss-" + key, out var clip)) continue;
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
                    if (!paused && w.Tick - w.RunEndTick < 45) Play("boss-clear", .4f * film.Direction.Sound / 100);
                }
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
                if (b.Stage == EncounterStage.Finishing) mix *= .2f;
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
