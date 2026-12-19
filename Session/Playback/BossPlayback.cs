using System;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Session.Playback;

// Presentation history is private to one view. Sample against action time so
// pause, slow preview and rollback cannot advance cosmetic animation on their own.
internal sealed class BossPlayback
{
    private readonly BossCue[] history = new BossCue[128];
    private readonly bool[] sounded = new bool[128];
    private int cursor, count;
    public BossDirection Direction { get; set; } = BossDirection.Standard;
    public int Count => count;
    public int Revision { get; private set; }
    public BossCue this[int age] => history[(cursor - 1 - age + history.Length) % history.Length];

    public void Remember(ReadOnlySpan<BossCue> cues, CoopWorld live = null, bool silent = false)
    {
        foreach (var cue in cues)
        {
            // Confirmed bursts may arrive several ticks late. Give the impact
            // its full screen time without extending a warning or a collider.
            history[cursor] = live != null && cue.Moment is not (BossMoment.Entrance or BossMoment.Fragment or BossMoment.Defeat)
                ? cue with { ActionTick = Math.Max(cue.ActionTick, live.ActionTick) } : cue;
            sounded[cursor] = silent;
            cursor = (cursor + 1) % history.Length;
            count = Math.Min(history.Length, count + 1);
        }
    }

    // The very first wave is initialized by the world constructor, before
    // frame one can be recorded in the confirmation queue.
    public void Opening(CoopWorld w)
    {
        if (w.Tick > 1 || w.RunStartTick > 0) return;
        foreach (ref readonly var boss in w.Bosses)
        {
            if (boss.Stage != EncounterStage.Introduction ||
                boss.Mode is not (BossMode.Colossus or BossMode.Collector or BossMode.Bell)) continue;
            int id = boss.ActorSlot;
            bool seen = false;
            for (int i = 0; i < count; i++)
                if (this[i].Actor == id && this[i].Moment == BossMoment.Entrance) seen = true;
            if (seen) continue;
            var a = w.Actors[id];
            Remember([new BossCue(BossMoment.Entrance, boss.Mode, id, boss.Generation, 0, 0, 0,
                a.X, a.Y - 18 * CoopWorld.Scale, -1, -1, 0, 0, default, 0)]);
        }
    }

    public bool TakeSound(CoopWorld w, int index)
    {
        int slot = (cursor - index - 1 + history.Length) % history.Length;
        if (sounded[slot]) return false;
        var cue = history[slot];
        var track = Direction.At(cue.Moment, ShowTrack.Sound);
        if (Age(w, cue) < track.First(BossDirection.Duration(cue.Moment, w.Tuning.Boss, cue.Detail))) return false;
        sounded[slot] = true;
        return track.Gain > 0;
    }

    public void Reset()
    {
        cursor = count = 0;
        Revision++;
    }

    public static int Age(CoopWorld w, in BossCue cue) =>
        w.RunStartTick != cue.Run || w.Boss(cue.Actor).Generation != cue.Generation ? -1 :
        (cue.Moment == BossMoment.Entrance ? w.Tick - w.Actors[cue.Actor].SpawnStart : w.ActionTick - cue.ActionTick);

    // Pause secondary animation only. Collision silhouettes and attack timing
    // always draw from the current snapshot, including on the frame of a hit.
    public int AnimationTick(CoopWorld w, int actor)
    {
        for (int i = 0; i < count; i++)
        {
            var cue = this[i];
            if (cue.Actor != actor) continue;
            int hold = cue.Moment switch
            {
                BossMoment.Shatter or BossMoment.Defeat => 5,
                BossMoment.Impact or BossMoment.Plate => 3,
                BossMoment.Hit or BossMoment.Capture => 2,
                _ => 0
            };
            if (hold == 0) continue;
            var track = Direction.At(cue.Moment, ShowTrack.Animation);
            int d = BossDirection.Duration(cue.Moment, w.Tuning.Boss, cue.Detail);
            int age = Age(w, cue) - track.First(d);
            if (age >= 0 && age < Math.Min(hold * track.Gain / 100, track.Last(d) - track.First(d)))
                return w.ActionTick - age;
        }
        return w.ActionTick;
    }

    public (int X, int Y) Shake(CoopWorld w)
    {
        float strongest = 0, x = 0, y = 0;
        for (int i = 0; i < count; i++)
        {
            var c = this[i];
            float power = c.Moment switch
            {
                BossMoment.Defeat or BossMoment.Impact => 4,
                BossMoment.Phase or BossMoment.Shatter => 3,
                BossMoment.Expose or BossMoment.Break or BossMoment.Plate => 2,
                BossMoment.Hit or BossMoment.Ready => 1,
                BossMoment.Fragment => 0,
                _ => 2
            };
            if (power == 0) continue;
            int age = Age(w, c);
            float strength = power * Direction.Motion * .01f * Direction.At(c.Moment, ShowTrack.Shake)
                .Sample(age, BossDirection.Duration(c.Moment, w.Tuning.Boss, c.Detail));
            if (strength <= strongest) continue;
            strongest = strength;
            x = MathF.Sin(age * 2.27f + c.Part) * strength * .7f;
            y = (age % 2 == 0 ? 1 : -1) * strength;
        }
        return ((int)MathF.Round(Math.Clamp(x, -3, 3)), (int)MathF.Round(Math.Clamp(y, -4, 4)));
    }

    public float Strength(CoopWorld w, int id, BossMoment moment, ShowTrack track, int part = -1)
    {
        for (int i = 0; i < count; i++)
        {
            var cue = this[i];
            if (cue.Actor != id || cue.Moment != moment || part >= 0 && part != cue.Part) continue;
            int age = Age(w, cue);
            if (age >= 0)
                return Direction.At(moment, track).Sample(age, BossDirection.Duration(moment, w.Tuning.Boss, cue.Detail));
        }
        return 0;
    }
}
