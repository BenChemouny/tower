using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    internal sealed class HeelPuffs
    {
        // Atlas rows face the direction in which dust travels.
        internal enum Kind { Run, Brake, Turnaround }
        internal readonly record struct Puff(Point Feet, Kind Kind, bool Flip, float Opacity, int Born);
        private const int Frames = 16;
        private readonly List<Puff> active = new(3);
        public IReadOnlyList<Puff> Active => active;
        private PlayerAppearance look;
        private int lastTick = -1, lastAction = -1, runningDirection;

        public void Reset()
        {
            active.Clear();
            lastTick = lastAction = -1;
            runningDirection = 0;
        }

        public void Track(CoopWorld world, CoopWorld.Actor actor, PlayerAppearance appearance,
            Vector2 feet, bool runPose, HeelPuffTuning settings)
        {
            int now = world.ActionTick;
            if (appearance != look || now < lastAction || world.Tick < lastTick || now - lastAction >= Frames)
                Reset();
            if (now == lastAction) return;
            look = appearance;
            for (int i = active.Count - 1; i >= 0; i--)
                if (now - active[i].Born >= Frames) active.RemoveAt(i);

            // Match the two foot plants in the six-frame run, including skipped draws.
            int stride = 3 * PlayerAppearance.Characters[look.Character].RunFrameTicks;
            bool plant = lastTick >= 0 && world.Tick / stride != lastTick / stride;
            lastTick = world.Tick;
            lastAction = now;
            int incoming = runningDirection;
            runningDirection = 0;
            if (!runPose || actor.CatchStop != 0) return;

            // Previous holds the input consumed by the displayed step. Velocity still
            // points into the skid on the first tick of a full-speed reversal.
            var buttons = (CoopInput)actor.Previous;
            int input = ((buttons & CoopInput.Right) != 0 ? 1 : 0) - ((buttons & CoopInput.Left) != 0 ? 1 : 0);
            if (input != 0 && input * actor.Vx >= FixedMath.SpeedPerTick(settings.MinimumSpeedPixelsPerSecond))
                runningDirection = input;

            if (incoming != 0 && input != incoming)
            {
                if (input == 0) Emit(Kind.Brake, incoming, settings.BrakeOpacity);
                else Emit(Kind.Turnaround, incoming, settings.TurnaroundOpacity);
            }
            else if (plant && runningDirection != 0)
                Emit(Kind.Run, -runningDirection, settings.RunOpacity);

            void Emit(Kind kind, int direction, float opacity)
            {
                if (opacity <= 0 || !((IMovementWorld)world).BlocksActor(
                    actor.Y, actor.X, actor.Y + CoopWorld.Scale, false)) return;
                var contact = new Point((int)feet.X, (int)MathF.Ceiling(feet.Y));
                active.Add(new Puff(contact, kind, direction < 0, opacity, now));
            }
        }
    }
}
