using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private readonly Texture2D collector;

    private void DrawCollector(CoopWorld w, ArenaDisplay display)
    {
        foreach (ref readonly var boss in w.Bosses)
        {
            if (boss.Mode != BossMode.Collector || !boss.Pending) continue;
            var actor = w.Actors[boss.ActorSlot];
            if (w.Tick < actor.SpawnStart) continue;
            bool exposed = boss.Emitter.Step == BossStep.Recover;
            var c = w.Tuning.Boss.Collector;
            float opacity = boss.Stage == EncounterStage.Finishing
                ? Math.Clamp((boss.FinishUntil - w.ActionTick) / (float)Math.Max(1, w.Tuning.Boss.FinaleTicks), 0, 1)
                : SpawnOpacity(w.Tick, boss.ActorSlot, actor);
            for (int dy = -Height; dy <= Height; dy += Height)
                for (int dx = -Width; dx <= Width; dx += Width)
                {
                    int x = actor.X / Scale + dx, y = actor.Y / Scale - 18 + dy;
                    if (x < -66 || x > Width + 66 || y < -40 || y > Height + 40) continue;
                    if (display != ArenaDisplay.Hitboxes)
                        batch.Draw(collector, new Vector2(x - 24, y - 24),
                            new Rectangle(exposed ? 48 : 0, 0, 48, 48), Color.White * opacity);
                    if (display != ArenaDisplay.Sprites)
                        Outline(new Vector2(x, y), -15, -18, 30, 36, exposed ? Color.Cyan : Color.Orange);
                    Box(x - 22, y - 32, 44, 5, Color.Black * opacity);
                    Box(x - 21, y - 31, 42 * actor.Health / boss.MaxHealth, 2, Color.Salmon * opacity);
                    if (exposed)
                    {
                        int remaining = boss.Emitter.Duration - boss.Emitter.Age(w.ActionTick);
                        Box(x - 20, y + 24, 40 * remaining / boss.Emitter.Duration, 2, Color.Aquamarine);
                    }
                    else
                    {
                        int total = c.Threshold(w.PlayerCount);
                        for (int i = 0; i < total; i++)
                            Box(x - 20 + i * 40 / total, y - 26, Math.Max(1, 40 / total - 1), 2,
                                (i < boss.Counter ? Color.Gold : new Color(75, 54, 68)) * opacity);
                    }
                    foreach (var rack in w.Parts)
                    {
                        if (rack.Role != PartRole.Rack || rack.Owner != boss.ActorSlot) continue;
                        int rx = x + rack.Target * c.RackOffset;
                        bool live = rack.Health > 0 && (boss.Phase > 1 || rack.Target < 0);
                        var rect = new Rectangle(rx - rack.Width / 2, y - rack.Height / 2, rack.Width, rack.Height);
                        if (display != ArenaDisplay.Hitboxes)
                            batch.Draw(collector, rect, new Rectangle(live && !exposed ? 112 : 96, 0, 16, 28),
                                (exposed && boss.Phase == 3 ? Color.Aquamarine : Color.White) * (live ? opacity : .47f));
                        if (display != ArenaDisplay.Sprites) Outline(new Vector2(rect.X, rect.Y), 0, 0, rect.Width, rect.Height, Color.Gold);
                    }
                }

            foreach (var s in w.Sockets)
            {
                if (!s.Occupied || s.Owner != boss.ActorSlot) continue;
                int key = s.Weapon - 1, sign = w.Parts[s.Part].Target;
                var origin = w.WeaponPosition(key);
                int x = origin.X / Scale, y = origin.Y / Scale;
                if (s.Target != 0) DrawAim(origin, s.LockX, s.LockY, true);
                Color rim = s.Target != 0 && w.ActionTick % 8 < 4 ? Color.OrangeRed : Color.Gold;
                Box(x - 3, y - 3, 7, 7, Color.Black * .85f);
                Outline(new Vector2(x, y), -3, -3, 7, 7, rim);
                if (key < ArrowCapacity)
                {
                    var a = w.Arrows[key];
                    a.Vx = -sign * Scale;
                    DrawWrappedArrow(a, w, true, false, tint: Color.Wheat);
                }
                else
                {
                    for (int n = 0; n < 8; n++)
                    {
                        float angle = n * MathF.PI / 4 + w.ActionTick * .12f;
                        Box(x + (int)(MathF.Cos(angle) * 6), y + (int)(MathF.Sin(angle) * 6), 2, 2,
                            n % 2 == 0 ? rim : Color.Azure);
                    }
                }
                if (boss.Phase > 1)
                {
                    int cy = actor.Y / Scale - 18;
                    Box(x - 2, cy - 2, 5, 5, Color.Black);
                    Box(x - 1, cy - 1, 3, 3, Color.Aquamarine);
                }
            }
        }
    }

    private void DrawHazards(CoopWorld w)
    {
        foreach (var h in w.Hazards)
        {
            var stage = w.StageOf(h);
            if (stage == HazardStage.Inactive) continue;
            var (x, y) = w.HazardPosition(h);
            var color = stage == HazardStage.Warning ? Color.Gold :
                stage == HazardStage.Active ? Color.Cyan : Color.Cyan * .25f;
            for (int i = 0; i < h.Width; i++)
            {
                int px = (x / Scale + i) % Width;
                int py = (y / Scale + (i + w.ActionTick) % Math.Max(1, h.Height)) % Height;
                Box(px, py, 1, 1, color);
                Box(px, (y / Scale + h.Height - 1) % Height, 1, 1, color * .6f);
            }
        }
    }
}
