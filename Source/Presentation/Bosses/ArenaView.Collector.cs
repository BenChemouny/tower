using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Session.Playback;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private readonly Texture2D collector, oculus;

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
            if (!w.Tuning.LegacyCollectorRacks)
            {
                DrawLantern(w, boss, display, exposed, opacity);
                continue;
            }

            // The lower row preserves both shoulder targets for pre-lantern recordings.
            for (int dy = -Height; dy <= Height; dy += Height)
                for (int dx = -Width; dx <= Width; dx += Width)
                {
                    int x = actor.X / Scale + dx, y = actor.Y / Scale - 18 + dy;
                    if (x < -66 || x > Width + 66 || y < -40 || y > Height + 40) continue;
                    if (display != ArenaDisplay.Hitboxes)
                        batch.Draw(collector, new Vector2(x - 24, y - 24),
                            new Rectangle(exposed ? 48 : 0, 48, 48, 48), Color.White * opacity);
                    if (display != ArenaDisplay.Sprites)
                        Outline(new Vector2(x, y), -15, -18, 30, 36, exposed ? Color.Cyan : Color.Orange);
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
                            batch.Draw(collector, rect, new Rectangle(live && !exposed ? 112 : 96, 48, 16, 28),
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
                if (s.Target != 0)
                {
                    DrawAim(origin, s.LockX, s.LockY, true);
                    int warning = c.WarningTicks + (w.Weapon(key).Kind == ProjectileKind.Spear ? c.SpearWindup : 0);
                    WarningRing(origin, s.Release - w.ActionTick, warning, true);
                }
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

    private void DrawLantern(CoopWorld w, in BossState boss, ArenaDisplay display, bool exposed, float opacity)
    {
        int id = boss.ActorSlot;
        var actor = w.Actors[id];
        bool broken = false;
        foreach (ref readonly var part in w.Parts)
            if (part.Owner == id && part.Role == PartRole.Container) broken = part.Health <= 0;
        Span<StoredSprite> pile = stackalloc StoredSprite[SocketCapacity];
        int count = OculusStack.Layout(w, id, pile, GameFeelTuning.Current.ReducedMotion);
        int untilShot = int.MaxValue;
        // Behind the glass so multiple simultaneous locks cannot obscure the pile.
        foreach (var item in pile[..count])
        {
            var socket = w.Sockets[item.Slot];
            if (socket.Target == 0) continue;
            DrawAim(w.WeaponPosition(socket.Weapon - 1), socket.LockX, socket.LockY, true);
            untilShot = Math.Min(untilShot, Math.Max(0, socket.Release - w.ActionTick));
        }
        bool locked = untilShot != int.MaxValue;
        var frame = exposed ? OculusFrame.Exposed : broken ? OculusFrame.Broken :
            locked ? OculusFrame.Locked : count > 0 ? OculusFrame.Occupied : OculusFrame.Empty;
        var settings = w.Tuning.Boss.Collector;
        for (int dy = -Height; dy <= Height; dy += Height)
        for (int dx = -Width; dx <= Width; dx += Width)
        {
            int x = actor.X / Scale + dx, y = actor.Y / Scale - 18 + dy;
            if (x < -38 || x > Width + 38 || y < -30 || y > Height + 30) continue;
            if (display != ArenaDisplay.Sprites)
                Outline(new Vector2(x, y), -LanternWidth / 2, -LanternHeight / 2, LanternWidth, LanternHeight,
                    exposed ? Color.Cyan : Color.Orange);
            if (display != ArenaDisplay.Hitboxes)
            {
                batch.Draw(oculus, new Vector2(x - 24, y - 24), new Rectangle((int)frame * 48, 0, 48, 48), Color.White * opacity);
                foreach (var item in pile[..count])
                    DrawStoredWeapon(w, item, x + item.X, y + 6 + item.Y, opacity);
            }
            if (locked)
                for (int side = -1; side <= 1; side += 2)
                {
                    int radius = 16 + Math.Min(7, untilShot / 3);
                    Box(x + side * radius - 1, y + 5, 3, 2, (untilShot <= 4 ? Color.White : Ember) * opacity);
                }
            if (exposed)
            {
                int remaining = boss.Emitter.Duration - boss.Emitter.Age(w.ActionTick);
                Box(x - 20, y + 24, 40 * remaining / boss.Emitter.Duration, 2, Color.Aquamarine * opacity);
            }
            else
            {
                int total = settings.Threshold(w.PlayerCount);
                for (int i = 0; i < total; i++)
                    Box(x - 20 + i * 40 / total, y - 26, Math.Max(1, 40 / total - 1), 2,
                        (i < boss.Counter ? Color.Gold : new Color(75, 54, 68)) * opacity);
            }
        }
    }

    private void DrawStoredWeapon(CoopWorld w, StoredSprite item, int x, int y, float opacity)
    {
        if (item.Kind == ProjectileKind.Chakram)
        {
            int age = w.ActionTick - w.Sockets[item.Slot].Stored;
            int frame = GameFeelTuning.Current.ReducedMotion ? 0 : age / 4 % 8;
            batch.Draw(ChakramTexture("Chakram"), new Vector2(x - 8, y - 8),
                new Rectangle(frame * 16, 0, 16, 16), ActorColor(item.Source) * opacity);
            return;
        }
        int owner = Math.Clamp(item.Source, 0, PlayerCapacity);
        var sprite = item.Kind == ProjectileKind.Spear ? spearSprites[owner] : arrowSprites[owner];
        batch.Draw(sprite, new Vector2(x - sprite.Width / 2, y - sprite.Height / 2), null, Color.White * opacity,
            0, Vector2.Zero, 1, item.Flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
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
                if (stage == HazardStage.Warning)
                {
                    if (i % 3 != 1) Box(px, y / Scale, 1, 1, Brass);
                    if (i == 0 || i == h.Width - 1) Box(px, y / Scale, 1, h.Height, Brass);
                    continue;
                }
                if (stage == HazardStage.Active)
                {
                    Box(px, y / Scale, 1, h.Height, Violet * .36f);
                    Box(px, py, 1, 2, (i & 1) == 0 ? Violet : Color.White);
                }
                Box(px, (y / Scale + h.Height - 1) % Height, 1, 1, color * .6f);
            }
        }
    }
}
