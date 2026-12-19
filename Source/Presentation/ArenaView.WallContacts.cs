using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    // ChalkBloom.aseprite faces a left wall. Each extra row adds one falling fleck.
    internal enum BloomRow { Slide, Jump, Grab, FirstFleck }

    internal sealed class WallContacts
    {
        internal readonly record struct Bloom(Point Anchor, BloomRow Row, bool Flip, int Born);
        private readonly List<Bloom> active = new(3);
        public IReadOnlyList<Bloom> Active => active;
        private PlayerAppearance look;
        private int lastTick = -1, ledge, slide, nextSlide;

        public void Reset()
        {
            active.Clear();
            lastTick = -1;
            ledge = slide = 0;
        }

        public void Track(CoopWorld world, CoopWorld.Actor actor, PlayerAppearance appearance,
            Vector2 feet, ChalkBloomTuning settings)
        {
            int now = world.ActionTick;
            if (appearance != look || now < lastTick || now - lastTick >= ArenaFeedback.PuffFrames)
                Reset();
            if (now == lastTick) return;
            lastTick = now;
            look = appearance;
            for (int i = active.Count - 1; i >= 0; i--)
                if (now - active[i].Born >= ArenaFeedback.PuffFrames) active.RemoveAt(i);

            int side = actor.Ledge;
            if (side != 0 && side != ledge && settings.LedgeGrabOpacity > 0)
            {
                int lip = (int)MathF.Round(feet.Y) - world.Tuning.Player.LedgeHangDepthPixels;
                active.Add(new Bloom(new Point(Face(side), lip), BloomRow.Grab, side > 0, now));
            }
            ledge = side;

            int sliding = ledge == 0 && actor.Vy > 0 ? actor.WallSlideDir : 0;
            if (sliding != slide) nextSlide = now;
            slide = sliding;
            if (slide == 0 || now < nextSlide || settings.SlideOpacity == 0) return;
            nextSlide = now + settings.SlideIntervalTicks;

            // The torso can still touch a wall after the boot has passed its lower edge.
            // Find the last few pixels of rock near the boot, then stop emitting.
            const int scale = CoopWorld.Scale;
            int probeX = actor.X + slide * (world.ActorWidth + 1) * scale / 2;
            for (int offset = 2; offset <= 6; offset++)
            {
                int y = (actor.Y / scale - offset + 1) * scale;
                if (!((IMovementWorld)world).BlocksActor(y, probeX, y, true, 1, 1)) continue;
                var anchor = new Point(Face(slide), (int)MathF.Floor(feet.Y) - offset);
                active.Add(new Bloom(anchor, BloomRow.Slide, slide > 0, now));
                break;
            }

            int Face(int direction) => (int)MathF.Round(feet.X + direction * world.ActorWidth * .5f);
        }
    }

    private void DrawWallContacts(CoopWorld world, ChalkBloomTuning settings)
    {
        for (int id = 0; id < world.PlayerCount; id++)
        {
            var contacts = playerMotion[id].Walls.Active;
            for (int i = 0; i < contacts.Count; i++)
            {
                var bloom = contacts[i];
                int age = world.ActionTick - bloom.Born;
                if ((uint)age >= ArenaFeedback.PuffFrames) continue;
                bool slide = bloom.Row == BloomRow.Slide;
                DrawBloom(bloom.Anchor, age, bloom.Row, bloom.Flip, slide ? settings.SlideOpacity : settings.LedgeGrabOpacity);
                if (slide)
                    for (int j = 0; j < settings.ExtraSlideFlecks; j++)
                        DrawBloom(bloom.Anchor, age, BloomRow.FirstFleck + j, bloom.Flip, settings.SlideOpacity);
            }
        }
    }

    private void DrawBloom(Point anchor, int age, BloomRow row, bool flip, float opacity)
    {
        // DrawPuff anchors the bottom edge. The wall contact is the center of a 32x32 cel.
        DrawPuff(chalkBloom, 32, 32, new Point(anchor.X, anchor.Y + 16), age, (int)row, flip, opacity);
    }
}
