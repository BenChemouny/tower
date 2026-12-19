using System;
using System.Linq;
using Tower.Simulation;

namespace Tower.Session.Configuration;

internal enum ShowTrack { Animation, Debris, Flash, Shake, Light, Sound, Music }
internal enum ShowCurve { Linear, EaseOut, EaseIn, Pulse }
internal enum EntranceStyle { Ceremony, Quick }

// Windows use hundredths of the owning event. Resizing a transition in gameplay
// scales every presentation track without changing its contact or attack tick.
internal sealed record TrackEdit(BossMoment Event, ShowTrack Track, int Start, int Length,
    int Gain, ShowCurve Curve = ShowCurve.EaseOut, int Hue = 0, int Pitch = 0)
{
    public int First(int duration) => duration * Start / 100;
    public int Last(int duration) => Math.Max(First(duration) + 1, duration * (Start + Length) / 100);
    public float Sample(int age, int duration)
    {
        int a = First(duration), b = Last(duration);
        if (age < a || age >= b) return 0;
        float u = (age - a) / (float)(b - a);
        return Gain * .01f * (Curve switch
        {
            ShowCurve.Linear => 1 - u,
            ShowCurve.EaseIn => 1 - u * u,
            ShowCurve.Pulse => MathF.Sin(u * MathF.PI),
            _ => (1 - u) * (1 - u)
        });
    }
}

internal sealed record BossDirection
{
    public EntranceStyle Entrance { get; init; }
    public int TitleTicks { get; init; } = 84;
    public int Ambient { get; init; } = 100;
    public int Warning { get; init; } = 100;
    public int Motion { get; init; } = 100;
    public int Music { get; init; } = 75;
    public int Sound { get; init; } = 100;
    public TrackEdit[] Edits { get; init; } = [];
    public static readonly BossDirection Standard = new();
    private static readonly TrackEdit[,] defaults = Build();

    private static TrackEdit[,] Build()
    {
        var events = Enum.GetValues<BossMoment>();
        var tracks = Enum.GetValues<ShowTrack>();
        var table = new TrackEdit[events.Length, tracks.Length];
        foreach (var e in events)
        foreach (var t in tracks)
        {
            int length = t switch
            {
                ShowTrack.Animation when e == BossMoment.Defeat => 100,
                ShowTrack.Flash => 22, ShowTrack.Shake => 45, ShowTrack.Animation => 72, _ => 100
            };
            bool light = e is BossMoment.Lock or BossMoment.Windup or BossMoment.Capture or BossMoment.Release
                or BossMoment.Fire or BossMoment.Entrance;
            table[(int)e, (int)t] = new(e, t, 0, length, light && t == ShowTrack.Shake ? 0 : 100);
        }
        return table;
    }

    public TrackEdit At(BossMoment e, ShowTrack t)
    {
        foreach (var v in Edits) if (v.Event == e && v.Track == t) return v;
        return defaults[(int)e, (int)t];
    }

    public BossDirection With(TrackEdit edit)
    {
        var entries = Edits.Where(v => v.Track != edit.Track || v.Event != edit.Event).ToArray();
        if (edit != defaults[(int)edit.Event, (int)edit.Track]) entries = [..entries, edit];
        return this with { Edits = entries };
    }

    public BossDirection Validate()
    {
        if (Edits == null || Edits.Length > 128 || !Enum.IsDefined(Entrance) || TitleTicks is < 20 or > 112 ||
            Ambient is < 0 or > 150 || Warning is < 50 or > 150 || Motion is < 0 or > 150 ||
            Music is < 0 or > 100 || Sound is < 0 or > 100 ||
            Edits.Any(v => v == null || !Enum.IsDefined(v.Event) || !Enum.IsDefined(v.Track) ||
                !Enum.IsDefined(v.Curve) || v.Start is < 0 or > 99 || v.Length < 1 || v.Length > 100 - v.Start ||
                v.Gain is < 0 or > 200 || v.Hue is < 0 or > 5 || v.Pitch is < -12 or > 12) ||
            Edits.DistinctBy(v => (v.Event, v.Track)).Count() != Edits.Length)
            throw new ArgumentException("Invalid boss presentation track.");
        return this;
    }

    public static int Duration(BossMoment e, BossTuning tuning, int phase) => Math.Max(1, e switch
    {
        BossMoment.Entrance => CoopWorld.WaveIntroTicks,
        BossMoment.Defeat or BossMoment.Fragment => tuning.FinaleTicks,
        BossMoment.Phase => phase == 3 && tuning.Colossus == null && tuning.Collector == null ?
            tuning.Toll.CrashTicks : tuning.TransitionTicks,
        BossMoment.Shatter => tuning.Colossus?.Stroke?.ShatterTicks ?? 24,
        BossMoment.Expose => 36,
        BossMoment.Impact or BossMoment.Break => 30,
        BossMoment.Fire or BossMoment.Lock => 12,
        _ => 18
    });
}
