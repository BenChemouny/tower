using System;
using Microsoft.Xna.Framework;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    internal readonly record struct TrailPose(int Tick, Point Feet, int Row, int Frame, bool Flip, Color Light);

    // Sample the displayed pose once per action tick, including any remote smoothing.
    // HUD, projectiles, guard flashes and the barrier always stay with the live player.
    internal sealed class DashTrail
    {
        private readonly TrailPose[] history = new TrailPose[32];
        private int count, newest;
        private PlayerAppearance look;
        public int? Start { get; private set; }
        public int LastDashTick { get; private set; }
        public Point Origin { get; private set; }

        public void Reset()
        {
            count = 0;
            Start = null;
        }

        public void Track(TrailPose pose, PlayerAppearance appearance, int? dashStart)
        {
            int elapsed = pose.Tick - history[newest].Tick;
            if (look != appearance || elapsed < 0 || elapsed >= history.Length) Reset();
            look = appearance;
            if (dashStart.HasValue)
            {
                if (dashStart != Start)
                    Origin = count > 0 ? history[newest].Feet : pose.Feet;
                Start = dashStart;
                LastDashTick = pose.Tick;
            }
            else if (pose.Tick - LastDashTick >= history.Length || pose.Tick <= LastDashTick)
                Start = null;
            if (count == 0 || elapsed != 0)
            {
                newest = (newest + 1) % history.Length;
                count = Math.Min(count + 1, history.Length);
            }
            history[newest] = pose;
        }

        public bool TrySample(int tick, out TrailPose sample)
        {
            // If a draw was skipped, take the nearest preceding pose instead of
            // inventing a point along a line through terrain or across the seam.
            for (int i = 0; i < count; i++)
            {
                sample = history[(newest - i + history.Length) % history.Length];
                if (sample.Tick <= tick) return tick - sample.Tick <= 2;
            }
            sample = default;
            return false;
        }
    }

    internal void ResetMovementEffects()
    {
        foreach (var motion in playerMotion) motion.ResetEffects();
    }

    private void DrawMovementEffects(CoopWorld world, int localSlot, Vector2? remotePosition,
        ArenaFeedback feedback, ArenaLightingRenderer lights)
    {
        var settings = GameFeelTuning.Current.DashTrail;
        for (int id = 0; id < world.PlayerCount; id++)
        {
            var actor = world.Actors[id];
            var motion = playerMotion[id];
            var trail = motion.Trail;
            if (actor.Respawn != 0 || (!PlayerLooks[id].HasValue && !world.UsesPeltast(id) && !world.UsesChakram(id)))
            {
                motion.ResetEffects();
                continue;
            }
            var look = new PlayerAppearance(PlayerLooks[id]?.Character ?? 0,
                world.UsesPeltast(id) ? 1 : world.ChakramOnly(id) ? 2 : 0);
            bool held = feedback.TryGetHeldPose(id, out var frozen) && frozen.Generation == actor.Generation;
            if (held) actor = frozen;
            var position = !held && id == 1 - localSlot && remotePosition is { } smoothed
                ? smoothed : new Vector2(actor.X / (float)CoopWorld.Scale, actor.Y / (float)CoopWorld.Scale);
            var (row, frame, flip) = motion.Pose(look, world, actor);
            int tick = world.ActionTick;
            if (!held)
            {
                motion.Walls.Track(world, actor, look, position, feedback.ChalkBloom);
                motion.Slides.Track(world, actor, look, position, GameFeelTuning.Current.ChalkRoll);
            }
            motion.Footwork.Track(world, actor, look, position, row == 1 && !held, GameFeelTuning.Current.HeelPuff);
            var puffs = motion.Footwork.Active;
            for (int i = 0; i < puffs.Count; i++)
            {
                var puff = puffs[i];
                DrawPuff(heelPuff, 48, 16, puff.Feet, tick - puff.Born, (int)puff.Kind, puff.Flip, puff.Opacity);
            }
            if (settings.Style == "Off") continue;
            Color light = lights?.EntityTint(position, SampleHeight(actor.Kind, actor.Duck != 0)) ?? Color.White;
            trail.Track(new TrailPose(tick, position.ToPoint(), row, frame, flip, light), look,
                actor.Dash > 0 ? actor.DashStarted : null);
            if (trail.Start is not int start) continue;

            // Only the bow uses the movement atlas. A separate shield or ring
            // should never appear to be guarding or available in an afterimage.
            var atlas = look.Weapon == 1 ? look with { Weapon = 2 } : look;
            int duration = world.Tuning.Player.DodgeTicks;
            int age = tick - start;
            Color player = ActorColor(id);
            if (settings.Style == "Echo")
            {
                // Lift the dark ink with 8% pale light before the player tint.
                float mix = .08f + .92f * settings.EchoTint;
                Color highlight = Color.Lerp(new Color(224, 221, 255), player, settings.EchoTint / mix);
                // E3 samples the takeoff and the first two thirds of Quick Tuck.
                int previous = int.MinValue;
                int stop = Math.Min(Math.Min(duration * 2 / 3, age), trail.LastDashTick - start + 1);
                for (int offset = -1; offset < stop; offset += settings.EchoSpacingTicks)
                {
                    if (age - offset >= settings.EchoLifetimeTicks ||
                        !trail.TrySample(start + offset, out var pose) || pose.Tick == previous) continue;
                    previous = pose.Tick;
                    float opacity = settings.EchoOpacity * (1 - (tick - pose.Tick) / (float)settings.EchoLifetimeTicks);
                    DrawTrailPose(atlas, pose, highlight, mix, opacity);
                }
            }
            else if (actor.Dash > 0 && age < duration)
            {
                float fade = Math.Clamp((duration - age + 1) / (duration * .45f), 0, 1);
                if (trail.TrySample(Math.Max(start - 1, tick - settings.PhantomDelayTicks), out var pose))
                    DrawTrailPose(atlas, pose, player, 1, settings.PhantomOpacity * fade);
                DrawPhantomStreaks(actor, position.ToPoint(), trail.Origin, player, fade, settings.PhantomStreakLength);
            }
        }
    }

    private void DrawTrailPose(PlayerAppearance atlas, TrailPose pose, Color player, float tint, float opacity)
    {
        if (opacity <= 0) return;
        // Draw source color and then the existing silhouette. Correct the first
        // pass for source-over blending so tint and total opacity are independent.
        float overlay = opacity * tint;
        float original = tint < 1 ? opacity * (1 - tint) / (1 - overlay) : 0;
        for (int y = pose.Feet.Y - CoopWorld.Height; y <= pose.Feet.Y + CoopWorld.Height; y += CoopWorld.Height)
        for (int x = pose.Feet.X - CoopWorld.Width; x <= pose.Feet.X + CoopWorld.Width; x += CoopWorld.Width)
        {
            if (x < -16 || x >= CoopWorld.Width + 16 || y < -3 || y >= CoopWorld.Height + 23) continue;
            var at = new Vector2(x, y);
            if (original > 0)
                DrawPlayerFrame(atlas, pose.Row, pose.Frame, pose.Flip, at, Vector2.One, false, pose.Light * original);
            if (overlay > 0)
                DrawPlayerFrame(atlas, pose.Row, pose.Frame, pose.Flip, at, Vector2.One, true, player * overlay);
        }
    }

    private void DrawPhantomStreaks(CoopWorld.Actor actor, Point feet, Point origin, Color player, float fade, int reach)
    {
        int dx = actor.DodgeDirX, dy = actor.DodgeDirY;
        if (reach == 0 || dx == 0 && dy == 0) return;
        bool low = actor.Slide != 0 || actor.Duck != 0 && dy == 0;
        float unit = dx != 0 && dy != 0 ? .7071f : 1;
        int distanceX = Math.Abs(feet.X - origin.X), distanceY = Math.Abs(feet.Y - origin.Y);
        int travelled = Math.Max(Math.Min(distanceX, CoopWorld.Width - distanceX),
            Math.Min(distanceY, CoopWorld.Height - distanceY));
        ReadOnlySpan<int> offsets = [-5, 3, 0], lengths = [26, 31, 22], gaps = [4, 3, 7];
        for (int lane = 0; lane < offsets.Length; lane++)
        {
            int side = (int)MathF.Round(offsets[lane] * unit * (low ? .6f : 1));
            int length = Math.Min(travelled + 5, (int)MathF.Round(reach * unit * fade *
                (low ? 1.23f : 1) * lengths[lane] / 31));
            for (int i = gaps[lane]; i <= length; i++)
            {
                float t = i / (float)length;
                int x = feet.X - dx * i - dy * side;
                int y = feet.Y - (low ? 5 : 8) - dy * i + dx * side;
                Color color = Color.Lerp(player, Color.White, (1 - t) * (lane == 1 ? .35f : .75f));
                Box(FixedMath.Wrap(x, CoopWorld.Width), FixedMath.Wrap(y, CoopWorld.Height),
                    1, 1, color * (.85f * fade * (1 - .7f * t * t * t)));
            }
        }
    }
}
