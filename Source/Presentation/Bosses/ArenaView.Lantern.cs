using System;
using Microsoft.Xna.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;
using static Tower.Simulation.FixedMath;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    // The center and stored pile stay fixed. The outer leaves compress for
    // a shot, snap out on recoil and spread all the way for overload.
    private int LanternFrame(CoopWorld w, in BossState b, ProjectileKind kind, bool broken)
    {
        bool still = GameFeelTuning.Current.ReducedMotion || Direction.Motion == 0;
        if (b.Stage == EncounterStage.Finishing)
        {
            int total = Math.Max(1, w.Tuning.Boss.FinaleTicks);
            int remaining = Math.Max(0, b.FinishUntil - w.ActionTick);
            return still ? -1 : 41 + Math.Clamp(8 - remaining * 8 / total, 0, 7);
        }
        if (broken) return -1;
        int age = b.Emitter.Age(w.ActionTick);
        int windup = still ? 4 : Math.Min(4, age * 5 / Math.Max(1, b.Emitter.Duration));
        if (b.Emitter.Step == BossStep.Recover)
        {
            if (b.Overloaded) return 33 + (still ? 3 : age < 16 ? age / 4 : 4 + age / 6 % 4);
            return 27 + (still ? 4 : Math.Min(5, age / 3));
        }
        if (b.Emitter.Step == BossStep.Track) return 6 + windup;
        return kind switch
        {
            ProjectileKind.Arrow => 11 + windup,
            ProjectileKind.Spear => 16 + windup,
            ProjectileKind.Chakram => 21 + (still ? 0 : age / 3 % 6),
            _ => still ? 0 : w.ActionTick / Math.Max(4, 11 - b.Phase * 2) % 6
        };
    }

    private void DrawLanternAim(CoopWorld w, in BossState b, in WeaponSocket socket, MotionPoint origin, ProjectileKind kind)
    {
        bool bank = b.ReturnStyle == CollectorShot.Bank;
        int remaining = socket.Release - w.ActionTick;
        var tint = kind switch
        {
            ProjectileKind.Spear => Ember, ProjectileKind.Chakram => new Color(241, 162, 255), _ => Brass
        };
        if (remaining < 5 && !GameFeelTuning.Current.ReducedFlashes) tint = Color.White;
        int span = Math.Max(Math.Abs(b.LockX), Math.Abs(b.LockY));
        // Sample the shot itself. Taking the shortest path here would warn
        // on the opposite side of the room for a wraparound attack.
        var velocity = w.CollectorAim(b, kind, 1);
        int stride = Math.Max(1, 7 * Scale / Math.Max(1, Math.Max(Math.Abs(velocity.X), Math.Abs(velocity.Y))));
        for (int tick = stride; tick < 360; tick += stride)
        {
            var p = w.CollectorAim(b, kind, tick);
            int travel = b.ReturnStyle == CollectorShot.Wrapped ? Math.Abs(p.X) : Math.Max(Math.Abs(p.X), Math.Abs(p.Y));
            if (travel >= span) break;
            int x = Wrap(origin.X + p.X, Width * Scale) / Scale;
            int y = Wrap(origin.Y + p.Y, Height * Scale) / Scale;
            if (x <= 3 || x >= Width - 4) Box(x, y - 2, 2, 5, tint);
            else
            {
                Box(x - 1, y - 1, 3, 3, Color.Black * .5f);
                Box(x, y, kind == ProjectileKind.Spear ? 2 : 1, 1, tint);
            }
        }
        if (bank)
        {
            int bx = Wrap(origin.X + b.LockX, Width * Scale) / Scale;
            int by = Wrap(origin.Y + b.LockY, Height * Scale) / Scale;
            Box(bx - 4, by + 2, 9, 1, tint);
            Box(bx - 1, by, 3, 2, tint);
        }
        int tx = socket.LockX / Scale, ty = socket.LockY / Scale;
        int size = 5 + Math.Clamp(remaining / 5, 0, 6);
        for (int side = -1; side <= 1; side += 2)
        {
            Box(Wrap(tx + side * size, Width), ty - 2, 1, 5, tint);
            Box(tx - 2, Wrap(ty + side * size, Height), 5, 1, ActorColor(socket.Target - 1));
        }
    }
}
