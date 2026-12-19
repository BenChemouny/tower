using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    internal sealed class SlidePuffs
    {
        // ChalkRoll.aseprite is authored for a rightward slide.
        internal enum Kind { PushOff, Skim, Settle }
        internal readonly record struct Puff(Point Feet, Kind Kind, bool Flip, float Opacity, int Born);
        internal const int Frames = 18;
        private readonly List<Puff> active = new(4);
        public IReadOnlyList<Puff> Active => active;
        private PlayerAppearance look;
        private int lastTick = -1, start = -1, nextSkim;
        private bool settled;

        public void Reset()
        {
            active.Clear();
            lastTick = start = -1;
        }

        public void Track(CoopWorld world, CoopWorld.Actor actor, PlayerAppearance appearance,
            Vector2 feet, ChalkRollTuning settings)
        {
            int now = world.ActionTick;
            if (look != appearance || now < lastTick || now - lastTick >= Frames) Reset();
            if (now == lastTick) return;
            lastTick = now;
            look = appearance;
            for (int i = active.Count - 1; i >= 0; i--)
                if (now - active[i].Born >= Frames) active.RemoveAt(i);

            // A slide can continue past a ledge or be held still after its moving phase.
            int age = now - actor.DashStarted;
            int duration = world.Tuning.Player.DodgeTicks;
            if (actor.Slide == 0 || actor.Dash == 0 || age >= duration || actor.CatchStop != 0 ||
                actor.Vx == 0 || actor.Vy != 0 || !((IMovementWorld)world).BlocksActor(
                    actor.Y, actor.X, actor.Y + CoopWorld.Scale, false, 1)) return;

            // A downward diagonal can enter a slide partway through a dash.
            if (start != actor.DashStarted)
            {
                start = actor.DashStarted;
                nextSkim = now + settings.SkimIntervalTicks;
                settled = false;
                Emit(Kind.PushOff, settings.PushOffOpacity, 7);
            }
            else if (!settled && age >= duration * 4 / 5)
            {
                settled = true;
                Emit(Kind.Settle, settings.SettleOpacity, 6);
            }
            else if (now >= nextSkim && age < duration * 3 / 4)
            {
                nextSkim = now + settings.SkimIntervalTicks;
                Emit(Kind.Skim, settings.SkimOpacity, 6);
            }

            void Emit(Kind kind, float opacity, int offset)
            {
                if (opacity <= 0) return;
                int direction = Math.Sign(actor.Vx);
                var heel = new Point((int)MathF.Round(feet.X) - direction * offset, (int)MathF.Ceiling(feet.Y));
                active.Add(new Puff(heel, kind, direction < 0, opacity, now));
            }
        }
    }

    // Keep the dust above the fading Echo poses and behind the live player.
    private void DrawSlidePuffs(CoopWorld world)
    {
        for (int id = 0; id < world.PlayerCount; id++)
        {
            var puffs = playerMotion[id].Slides.Active;
            for (int i = 0; i < puffs.Count; i++)
            {
                var puff = puffs[i];
                int age = world.ActionTick - puff.Born;
                if ((uint)age < SlidePuffs.Frames)
                    DrawPuff(chalkRoll, 48, 16, puff.Feet, age, (int)puff.Kind, puff.Flip, puff.Opacity);
            }
        }
    }
}
