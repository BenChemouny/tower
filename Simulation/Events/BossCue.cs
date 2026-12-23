using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Tower.Simulation;

public enum BossMoment
{
    Entrance, Ready, Windup, Lock, Fire, Impact, Hit, Plate, Shatter, Capture, Release,
    Break, Expose, Phase, Defeat, Fragment
}

// An observation of a completed operation. Position and pose belong to this tick,
// even if the part has already retired when the peer confirms it.
public readonly record struct BossCue(BossMoment Moment, BossMode Mode, int Actor, int Generation,
    int Run, int ActionTick, int Phase, int X, int Y, int Source, int Part, int Width, int Height,
    CoopWorld.ProjectileKind Weapon, int Detail, PartRole Role = default, BossPart LastPose = default);

public sealed partial class CoopWorld
{
    private readonly List<BossCue> bossCues = new(8);
    public ReadOnlySpan<BossCue> BossCues => CollectionsMarshal.AsSpan(bossCues);

    private void Cue(int id, BossMoment moment, int? x = null, int? y = null, int source = -1,
        int part = -1, ProjectileKind weapon = default, int detail = 0)
    {
        var state = Boss(id);
        if (state.Mode is not (BossMode.Bell or BossMode.Colossus or BossMode.Collector)) return;
        var p = part < 0 ? default : parts[part];
        var surface = part < 0 ? default : tiles[DynamicTileCount + part];
        bossCues.Add(new(moment, state.Mode, id, state.Generation, RunStartTick, ActionTick, state.Phase,
            x ?? (part < 0 ? actors[id].X : surface.X + p.Width * Scale / 2),
            y ?? (part < 0 ? actors[id].Y - 18 * Scale : surface.Y + p.Height * Scale / 2),
            source, part, p.Width, p.Height, weapon, detail, p.Role,
            moment == BossMoment.Fragment && p.IsHand ? p : default));
    }

    private void CaptureDefeat(int id, int source)
    {
        Cue(id, BossMoment.Defeat, source: source);
        for (int i = 0; i < partCount; i++)
            if (parts[i].Owner == id && parts[i].Generation == actors[id].Generation)
                Cue(id, BossMoment.Fragment, part: i, detail: parts[i].Armor);
    }
}
