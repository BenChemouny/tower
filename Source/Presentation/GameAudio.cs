using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework.Audio;

using Tower.Session.Netcode;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class GameAudio : IDisposable
{
    private static readonly (WorldSound Event, string Clip, float Volume)[] worldClips =
    {
        (WorldSound.Bow, "bow-release", .31f),
        (WorldSound.SpearRelease, "spear-release", .29f),
        (WorldSound.ChakramRelease, "chakram-release", .29f),
        (WorldSound.Catch, "arrow-catch", .94f),
        (WorldSound.ChakramRicochet, "chakram-brass-tap", .17f),
        (WorldSound.Tink, "arcade-clash", .42f),
        (WorldSound.Shield, "arcade-block", .31f),
        (WorldSound.PerfectBlock, "arcade-perfect", .55f),
        (WorldSound.Terrain, "terrain-hit", .18f),
        (WorldSound.Pickup, "arrow-pickup", .72f),
        (WorldSound.Break, "terrain-break", .25f),
        (WorldSound.Hit, "actor-hit", .38f),
        (WorldSound.Miracle, "miracle", .13f),
        (WorldSound.Dash, "dash", .30f),
        (WorldSound.Jump, "jump", .26f),
        (WorldSound.PowerUp, "power-up", .35f),
        (WorldSound.BossLock, "bell-eye-lock", .24f),
        (WorldSound.BossPhase, "ui-final-wave", .29f),
        (WorldSound.BossPulse, "bell-eye-pulse", .19f),
        (WorldSound.CrusherWarning, "crusher-warning", 1f),
        (WorldSound.CrusherImpact, "crusher-slam", 1f),
        (WorldSound.CrusherTravelStop, "crusher-stop", 1f)
    };

    private readonly Dictionary<string, SoundEffect> clips = new();
    private bool silent;

    public GameAudio()
    {
        foreach (var cue in worldClips)
            Load(cue.Clip);
        LoadBossAudio();
        foreach (string name in new[] { "ui-focus", "ui-confirm", "ui-back", "ui-ready", "ui-final-wave" })
            Load(name);
    }

    private void Load(string clip, bool optional = false)
    {
        if (silent || clips.ContainsKey(clip))
            return;
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Content", "Audio", clip + ".wav");
            if (optional && !File.Exists(path)) return;
            using var stream = File.OpenRead(path);
            clips.Add(clip, SoundEffect.FromStream(stream));
        }
        catch (NoAudioHardwareException)
        {
            silent = true;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine($"Could not load sound {clip}: {failure.Message}");
        }
    }

    public void Play(FeedbackFrame frame, int killChain = 0, int catchChain = 0, bool enhanced = true)
    {
        var sounds = frame.Sounds;
        if (enhanced && frame.BossCues is { Length: > 0 })
        {
            sounds &= ~(WorldSound.BossLock | WorldSound.BossPulse | WorldSound.BossPhase);
            if (Array.Exists(frame.BossCues, c => c.Moment == BossMoment.Capture) &&
                !Array.Exists(frame.Impacts, i => i.Kind == ImpactKind.Catch && i.Target < CoopWorld.PlayerCapacity))
                sounds &= ~WorldSound.Catch;
            if (Array.Exists(frame.BossCues, c => c.Moment == BossMoment.Impact) &&
                !Array.Exists(frame.Impacts, i => i.Kind == ImpactKind.CrusherImpact &&
                    !Array.Exists(frame.BossCues, c => c.Moment == BossMoment.Impact && c.X == i.X && c.Y == i.Y)))
                sounds &= ~WorldSound.CrusherImpact;
        }
        var tuning = GameFeelTuning.Current;
        foreach (var cue in worldClips)
        {
            if ((sounds & cue.Event) == 0)
                continue;
            float pitch = cue.Event switch
            {
                WorldSound.ChakramRicochet => ChakramPitch(frame.Impacts),
                _ when !enhanced => 0,
                WorldSound.Bow or WorldSound.SpearRelease or WorldSound.ChakramRelease or
                    WorldSound.Terrain or WorldSound.Pickup or WorldSound.Tink or WorldSound.Dash or
                    WorldSound.Jump => VariedPitch(tuning.PitchVariationPercent),
                WorldSound.Catch => ComboPitch(catchChain, tuning),
                WorldSound.Hit when (sounds & WorldSound.BellEyeWeakHit) != 0 => .24f,
                WorldSound.Hit => ComboPitch(killChain, tuning),
                _ => 0
            };
            float volume = cue.Event switch
            {
                WorldSound.CrusherWarning => tuning.CrusherWarningVolume,
                WorldSound.CrusherImpact => tuning.CrusherSlamVolume,
                WorldSound.CrusherTravelStop => tuning.CrusherSlamVolume * .7f,
                _ => cue.Volume
            };
            Play(cue.Clip, volume, pitch);
        }
        if (!enhanced)
            return;
        if ((sounds & WorldSound.Catch) != 0 && (sounds & WorldSound.Pickup) == 0)
            Play("arrow-pickup", tuning.CatchLayerVolume, ComboPitch(catchChain, tuning));
        if ((sounds & WorldSound.Hit) != 0 && (sounds & WorldSound.Terrain) == 0)
            Play("terrain-hit", tuning.DefeatLayerVolume, ComboPitch(killChain, tuning) - .18f);
    }

    // Half a semitone per step at the default six bounces. Keep the total
    // drop bounded for longer custom budgets. A shared impact plays once.
    internal static float ChakramPitch(ReadOnlySpan<WorldImpact> impacts)
    {
        float pitch = 0;
        foreach (ref readonly var hit in impacts)
        {
            if (hit.Kind != ImpactKind.ChakramRicochet || hit.SpinCapacity <= 1) continue;
            int spent = hit.SpinCapacity - hit.SpinBefore;
            float semitones = 2.5f * spent / Math.Max(5, hit.SpinCapacity - 1);
            pitch = Math.Min(pitch, -semitones / 12);
        }
        return pitch;
    }

    // MonoGame pitch uses octaves, while the JSON exposes playback-rate percent and semitones.
    private static float VariedPitch(float percent) => MathF.Log2(1 + (Random.Shared.NextSingle() * 2 - 1) * percent / 100);
    internal static float ComboPitch(int chain, GameFeelTuning tuning) =>
        Math.Min(1, Math.Clamp(chain - 1, 0, tuning.ComboPitchSteps) * tuning.ComboPitchSemitones / 12);

    public void Play(string clip, float volume, float pitch = 0)
    {
        if (silent || volume <= 0 || !clips.TryGetValue(clip, out var sound))
            return;
        try
        {
            var mix = GameFeelTuning.Current;
            float bus = clip.StartsWith("ui-", StringComparison.Ordinal) ? mix.InterfaceVolume :
                clip.StartsWith("boss-", StringComparison.Ordinal) ? mix.BossVolume : mix.CombatVolume;
            sound.Play(Math.Clamp(volume * bus, 0, 1), Math.Clamp(pitch, -1, 1), 0);
        }
        catch (InstancePlayLimitException)
        {
            // Drop a single low-priority voice during a burst.
        }
        catch (NoAudioHardwareException)
        {
            silent = true;
        }
    }

    public void Dispose()
    {
        StopScore();
        foreach (var clip in clips.Values)
            clip.Dispose();
    }
}
