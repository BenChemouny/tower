using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private CollectorShot PatternFor(in BossState boss, ProjectileKind kind, int ahead = 0)
    {
        var rules = Tuning.Boss.Collector.Duel();
        if (boss.Phase <= 1) return CollectorShot.Direct;
        var pattern = boss.Phase == 2 ? rules.Arsenal : rules.Unbound;
        return pattern.At(boss.AttackNumber + ahead) switch
        {
            CollectorShot.Bank when kind != ProjectileKind.Chakram => CollectorShot.Moving,
            CollectorShot.Crossfire when kind != ProjectileKind.Arrow || PlayerCount == 1 => CollectorShot.Delayed,
            var style => style
        };
    }

    private int WarningFor(ProjectileKind kind, CollectorShot style)
    {
        var c = Tuning.Boss.Collector;
        int delay = style == CollectorShot.Delayed ? c.Duel().DelayedTicks : 0;
        return Math.Max(1, Math.Min(c.Deadline - 2, WarningFor(kind) + delay));
    }

    private int LanternSpeed(ProjectileKind kind)
    {
        var c = Tuning.Boss.Collector;
        return kind switch
        {
            ProjectileKind.Spear => c.SpearSpeed, ProjectileKind.Chakram => c.RingSpeed, _ => c.ArrowSpeed
        };
    }

    // The socket remembers the target in arena coordinates. The boss stores
    // the launch vector separately so a long shot survives a seam and a seek.
    private void SetLanternAim(ref BossState boss, MotionPoint origin, int x, int y, CollectorShot style, ProjectileKind kind)
    {
        int dx = Difference(origin.X, x, Width);
        int dy = Difference(origin.Y, y, Height);
        if (style == CollectorShot.Wrapped)
        {
            dx += dx >= 0 ? -Width * Scale : Width * Scale;
            if (kind != ProjectileKind.Chakram)
            {
                int speed = SpeedPerTick(LanternSpeed(kind));
                int flight = Math.Abs(dx) / speed;
                var settings = kind == ProjectileKind.Spear ? Tuning.Peltast.Throw : Tuning.Arrows;
                int falling = Math.Max(0, flight - settings.ArrowBurstTicks);
                int gravity = (settings.ArrowGravity * Scale + 1800) / 3600;
                dy -= (int)Math.Min(Height * Scale, (long)gravity * falling * (falling + 1) / 2);
            }
        }
        else if (style == CollectorShot.Bank && !BankPoint(origin, ref dx, ref dy))
            style = CollectorShot.Direct;
        boss.ReturnStyle = style;
        boss.LockX = dx;
        boss.LockY = dy;
    }

    // Aim at a real surface. Probe the same ring radius and one-way contact
    // as flight. Once launched, terrain and defenders can change the result.
    private bool BankPoint(MotionPoint origin, ref int dx, ref int dy)
    {
        for (int depth = Math.Max(8, dy / Scale + 2); depth <= Height / 2; depth++)
        {
            int drop = depth * Scale;
            int advance = (int)((long)dx * drop / (2 * drop - dy));
            int x = Wrap(origin.X + advance, Width * Scale);
            int y = Wrap(origin.Y + drop, Height * Scale);
            if (ChakramTerrain(x, y, Wrap(y - Scale, Height * Scale), 0, 1) < 0) continue;
            dx = advance;
            dy = drop;
            return true;
        }
        return false;
    }

    // Used by the warning renderer. Predict unimpeded flight from the frozen
    // aim, including fall after the initial straight part of an arrow shot.
    public MotionPoint CollectorAim(in BossState boss, ProjectileKind kind, int ticks)
    {
        var (vx, vy) = ReturnVelocity(boss.LockX, boss.LockY, LanternSpeed(kind));
        int distance = 0;
        if (kind == ProjectileKind.Chakram) distance = vy * ticks;
        else
        {
            var settings = kind == ProjectileKind.Spear ? Tuning.Peltast.Throw : Tuning.Arrows;
            int gravity = (settings.ArrowGravity * Scale + 1800) / 3600;
            int limit = settings.ArrowTerminalSpeed * Scale / 60;
            for (int i = 1; i <= ticks; i++)
            {
                if (i > settings.ArrowBurstTicks) vy = Math.Min(limit, vy + gravity);
                distance += vy;
            }
        }
        return new MotionPoint(vx * ticks, distance);
    }
}
