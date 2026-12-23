using System;
using Microsoft.Xna.Framework;
using Tower.Session.Playback;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    // Continuous cues read the corrected snapshot. Only one-shot audio and
    // impacts use the confirmation queue.
    private void DrawBossTelegraphs(CoopWorld world, ArenaDisplay display)
    {
        foreach (ref readonly var boss in world.Bosses)
        {
            if (boss.Mode is BossMode.Classic or BossMode.Colossus or BossMode.Collector || boss.Stage is not
                (EncounterStage.Active or EncounterStage.Transition or EncounterStage.Finishing)) continue;
            int tick = world.ActionTick;
            if (boss.Mode == BossMode.Bell) DrawBellSuspension(world, boss, display);
            if (boss.HandSlot != 0)
            {
                int slot = boss.HandSlot - 1;
                var bounds = world.TileRect(slot);
                bool warning = boss.Hand.Step == BossStep.Warning;
                bool slam = boss.Hand.Step == BossStep.Slam;
                var lane = world.HandLane(slot);
                if (warning || slam)
                {
                    int remaining = boss.Hand.Duration - boss.Hand.Age(tick);
                    DrawCrusherWarning(lane, remaining, CrusherWarningPulse(remaining, boss.Hand.Duration));
                }
                if (display != ArenaDisplay.Sprites && lane.Height > 0)
                    Outline(new Vector2(lane.X, lane.Y), 0, 0, lane.Width, lane.Height, Color.Orange * .65f);
                var rim = warning ? Color.Gold : slam ? Color.OrangeRed : Color.Turquoise;
                Box(bounds.X, bounds.Y, bounds.Width, 1, rim);
                if (bounds.Width >= 10 && bounds.Height >= 7)
                {
                    int x = bounds.Center.X, y = bounds.Center.Y - 1;
                    for (int i = 0; i < 3; i++)
                    {
                        Box(x - 2 + i, y + i, 1, 1, rim);
                        Box(x + 2 - i, y + i, 1, 1, rim);
                    }
                }
            }
            if (boss.Stage != EncounterStage.Active || boss.Mode == BossMode.Hand) continue;
            if (display != ArenaDisplay.Sprites && !boss.OpenCore)
            {
                for (int i = 0; i <= 24; i++)
                {
                    var at = (boss.FreeSwing
                        ? world.BellSwingPoint(boss.ActorSlot, i * FixedEasing.One / 24)
                        : world.HoverPoint(boss.ActorSlot, i * world.Tuning.Boss.Hover.Duration / 24, false)).Wrapped;
                    Box(at.X / Scale, at.Y / Scale, 1, 1, Color.Cyan * .7f);
                }
            }
            int fan = boss.OpenCore ? EncounterAnimation.NextFan(boss.Emitter, world.Tuning.Boss.Volley, tick) : -1;
            if (fan < 0 && boss.Emitter.Step is not (BossStep.Track or BossStep.Warning)) continue;
            var muzzle = world.BellMuzzle(boss.ActorSlot);
            bool locked = boss.Emitter.Step == BossStep.Warning;
            if (boss.Mode == BossMode.Bell && boss.Emitter.Step != BossStep.Fire)
                WarningRing(muzzle, boss.Emitter.Duration - boss.Emitter.Age(tick), boss.Emitter.Duration, locked);
            if (boss.OpenCore)
            {
                if (fan >= 0)
                    for (int ray = 0; ray < world.Tuning.Boss.Volley.Rays; ray++)
                    {
                        var (vx, vy) = world.CoreRay(boss.Attack, fan, ray);
                        for (int i = 4; i <= 6; i++)
                        {
                            int x = FixedMath.Wrap((muzzle.X + i * vx) / Scale, Width);
                            int y = FixedMath.Wrap((muzzle.Y + i * vy) / Scale, Height);
                            Box(x, y, i == 4 ? 2 : 1, i == 4 ? 2 : 1, Brass * Math.Min(1, Direction.Warning / 100f));
                        }
                    }
                continue;
            }
            DrawVolleyAim(world, muzzle, boss.Attack, boss.LockX, boss.LockY, locked);
            if (boss.SecondTarget != 0) DrawVolleyAim(world, muzzle, boss.Attack, boss.SecondX, boss.SecondY, locked);
        }
    }

    private void DrawVolleyAim(CoopWorld world, MotionPoint muzzle, BossAttack attack, int x, int y, bool locked)
    {
        var settings = world.Tuning.Boss;
        if (settings.Pattern == null || settings.Pattern.Shape == Formation.Fan)
        {
            DrawAim(muzzle, x, y, locked);
            return;
        }

        // Sample the same first pulse as the emitter. In particular, the center
        // of an even parallel volley is a gap, and radial fire has no aim line.
        MotionPoint direction = new(FixedMath.Difference(muzzle.X, x, Width), FixedMath.Difference(muzzle.Y, y, Height));
        if (direction == default) return;
        for (int i = 0; i < settings.Volley.Rays; i++)
        {
            var ray = ProjectileFormation.Ray(muzzle, direction, i, 0, attack, settings.Volley, settings.Pattern);
            var unit = Vector2.Normalize(new Vector2(ray.Direction.X, ray.Direction.Y));
            for (int distance = 5; distance <= 36; distance += 5)
            {
                int px = FixedMath.Wrap(ray.Origin.X / Scale + (int)(distance * unit.X), Width);
                int py = FixedMath.Wrap(ray.Origin.Y / Scale + (int)(distance * unit.Y), Height);
                Box(px, py, 1, 1, locked ? Color.OrangeRed : Color.Gold * .7f);
            }
        }
    }

    private void WarningRing(MotionPoint point, int left, int duration, bool locked)
    {
        int radius = 5 + Math.Clamp(left * 7 / Math.Max(1, duration), 0, 7);
        var color = (locked ? left <= 4 ? Color.White : Ember : Brass) * Math.Clamp(Direction.Warning / 100f, .55f, 1.4f);
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.PI / 4;
            int px = FixedMath.Wrap(point.X / Scale + (int)MathF.Round(MathF.Cos(angle) * radius), Width);
            int py = FixedMath.Wrap(point.Y / Scale + (int)MathF.Round(MathF.Sin(angle) * radius), Height);
            Box(px - 1, py - 1, 3, 3, Color.Black * .46f);
            Box(px, py, locked && i % 2 == 0 ? 2 : 1, 1, color);
        }
    }

    private void DrawAim(MotionPoint muzzle, int x, int y, bool locked)
    {
        int dx = FixedMath.Difference(muzzle.X, x, Width);
        int dy = FixedMath.Difference(muzzle.Y, y, Height);
        int dots = Math.Max(1, Math.Max(Math.Abs(dx), Math.Abs(dy)) / (6 * Scale));
        Color color = locked ? new Color(255, 107, 83) : new Color(255, 205, 112);
        for (int i = 1; i < dots; i++)
        {
            int px = FixedMath.Wrap(muzzle.X + dx * i / dots, Width * Scale);
            int py = FixedMath.Wrap(muzzle.Y + dy * i / dots, Height * Scale);
            if (locked) Box(px / Scale - 1, py / Scale - 1, 3, 3, Color.Black * .6f);
            Box(px / Scale, py / Scale, locked && i % 2 == 1 ? 2 : 1, 1,
                color * ((locked ? 1 : .67f) * Direction.Warning / 100));
        }
        int r = locked ? 5 : 7;
        for (int a = -1; a <= 1; a += 2)
        {
            Box(FixedMath.Wrap(x / Scale + a * r, Width), y / Scale - 2, 1, 5, color);
            Box(x / Scale - 2, FixedMath.Wrap(y / Scale + a * r, Height), 5, 1, color);
        }
    }
}
