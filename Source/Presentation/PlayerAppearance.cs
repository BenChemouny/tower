using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Simulation;

namespace Tower.Presentation;

internal readonly record struct PlayerAppearance(int Character, int Weapon)
{
    internal static readonly (string Name, int RunFrameTicks)[] Characters =
    [
        ("Smith", 8), ("Diver", 6),
        ("Herder", 8), ("Claw", 6)
    ];
    internal static readonly string[] Weapons = ["Bow", "Peltast", "Chakram"];
}

internal sealed partial class ArenaView
{
    private readonly Dictionary<PlayerAppearance, (Texture2D Body, Texture2D Weapon, Texture2D Flash)> playerAtlases = new();
    internal PlayerAppearance?[] PlayerLooks { get; } = new PlayerAppearance?[CoopWorld.PlayerCapacity];
    private readonly PlayerMotion[] playerMotion = [new(), new(), new(), new()];

    private sealed class PlayerMotion
    {
        public readonly DashTrail Trail = new();
        public readonly HeelPuffs Footwork = new();
        public readonly WallContacts Walls = new();
        public readonly SlidePuffs Slides = new();

        public void ResetEffects()
        {
            Trail.Reset();
            Footwork.Reset();
            Walls.Reset();
            Slides.Reset();
        }

        private CoopWorld animationWorld;
        private int lastAnimationTick = -1, lastRunStart;
        private int airDirection, airStarted, landStarted;
        private bool landed;
        private int slideSide, slideStarted, ledgeSide, ledgeStarted;
        private int wallJumpSide, wallJumpStarted;
        private int aimStarted;
        private bool wasAiming;

        public void Track(CoopWorld world, int id)
        {
            bool reset = animationWorld != world || world.Tick < lastAnimationTick || lastRunStart != world.RunStartTick;
            if (reset) ResetEffects();
            lastRunStart = world.RunStartTick;
            if (!reset && world.Tick == lastAnimationTick)
                return;
            var actor = world.Actors[id];
            int direction = Math.Sign(actor.Vy);
            if (reset || direction != airDirection)
                airStarted = world.ActionTick;
            if (reset || direction != 0 || actor.Respawn != 0)
                landed = false;
            if (reset || actor.WallSlideDir != slideSide)
                slideStarted = world.ActionTick;
            if (reset || actor.Ledge != ledgeSide)
                ledgeStarted = world.ActionTick;
            slideSide = actor.WallSlideDir;
            ledgeSide = actor.Ledge;
            if (reset || actor.Respawn != 0 || actor.Dash != 0 || actor.Vy >= 0)
                wallJumpSide = 0;
            foreach (var impact in world.Impacts)
            {
                if (impact.Target == id && impact.Kind == ImpactKind.WallJump)
                {
                    wallJumpSide = -Math.Sign(impact.Vx);
                    wallJumpStarted = world.ActionTick;
                }
                if (direction == 0 && impact.Kind == ImpactKind.Land && impact.Target == id)
                {
                    landed = true;
                    landStarted = world.ActionTick;
                }
            }
            // Multiple updates can occur between draws. The forced push still identifies the launch.
            if (wallJumpSide == 0 && actor.WallForce > 0 && actor.Vy < 0 && actor.Vx != 0)
            {
                wallJumpSide = -Math.Sign(actor.Vx);
                wallJumpStarted = world.ActionTick - (world.Tuning.Player.WallForceTicks - actor.WallForce);
            }
            airDirection = direction;
            lastAnimationTick = world.Tick;
            bool aiming = actor.Aiming != 0;
            if (!wasAiming || reset)
                aimStarted = world.Tick;
            wasAiming = aiming;
            animationWorld = world;
        }

        // Six 120 ms cels on the 60 Hz action clock.
        private static int WallContactFrame(int ticks) => (int)((long)ticks * 5 / 36 % 6);

        public (int Row, int Frame, bool Flip) Pose(PlayerAppearance appearance, CoopWorld world, CoopWorld.Actor actor)
        {
            int row, frame;
            bool flip = actor.Facing < 0;
            if (actor.Dash > 0)
            {
                int age = Math.Max(0, world.ActionTick - actor.DashStarted);
                int phase = age * 20 / Math.Max(1, world.Tuning.Player.DodgeTicks);
                frame = phase < 2 ? 0 : phase < 5 ? 1 : phase < 9 ? 2 : phase < 15 ? 3 : 4;
                int dx = actor.DodgeDirX, dy = actor.DodgeDirY;
                if (dx == 0 && dy == 0)
                    dx = flip ? -1 : 1;
                if (actor.Slide != 0 || actor.Duck != 0 && dy == 0)
                {
                    row = 14;
                    flip = dx < 0;
                }
                else
                {
                    // Eight authored numpad rows follow ledge_hang. Vertical clips face right.
                    int key = 5 + dx - 3 * dy;
                    row = key < 5 ? 17 + key : 16 + key;
                    flip = dx == 0 && flip;
                }
            }
            else if (actor.Duck != 0)
                (row, frame) = (2, world.Tick / 14 % 2);
            else if (actor.Aiming != 0)
            {
                int key = 5 + Math.Sign(actor.AimX) - 3 * Math.Sign(actor.AimY);
                if (key == 5)
                    key = flip ? 4 : 6;
                // Atlas rows after crouch are aim_1 through aim_9, skipping neutral (5).
                row = key < 5 ? key + 2 : key + 1;
                frame = Math.Clamp((world.Tick - aimStarted) / 6, 0, 3);
                flip = actor.AimX == 0 && flip && key is 2 or 8;
            }
            else if (actor.Ledge != 0)
            {
                int age = world.ActionTick - ledgeStarted;
                (row, frame) = (17, WallContactFrame(age));
                flip = actor.Ledge < 0;
            }
            else if (wallJumpSide != 0 && actor.Vy < 0 && world.ActionTick - wallJumpStarted < 16)
            {
                int age = world.ActionTick - wallJumpStarted;
                (row, frame) = (16, age < 3 ? 0 : age < 6 ? 1 : age < 10 ? 2 : 3);
                flip = wallJumpSide < 0;
            }
            else if (actor.WallSlideDir != 0 && actor.Vy >= 0)
            {
                (row, frame) = (15, WallContactFrame(world.ActionTick - slideStarted));
                flip = actor.WallSlideDir < 0;
            }
            else if (actor.Vy != 0)
            {
                int age = Math.Max(0, world.ActionTick - airStarted);
                row = actor.Vy < 0 ? 11 : 12;
                frame = age < 3 ? 0 : age < (row == 11 ? 6 : 7) ? 1 : age < (row == 11 ? 10 : 11) ? 2 : 3;
            }
            else if (landed && world.ActionTick - landStarted < 12)
            {
                int age = world.ActionTick - landStarted;
                (row, frame) = (13, age < 2 ? 0 : age < 5 ? 1 : age < 8 ? 2 : 3);
            }
            else if (actor.Vx != 0)
                (row, frame) = (1, world.Tick / PlayerAppearance.Characters[appearance.Character].RunFrameTicks % 6);
            else
                (row, frame) = (0, world.Tick / 10 % 4);

            return (row, frame, flip);
        }
    }

    private (Texture2D Body, Texture2D Weapon, Texture2D Flash) PlayerAtlas(PlayerAppearance appearance)
    {
        if (playerAtlases.TryGetValue(appearance, out var cached))
            return cached;
        string stem = PlayerAppearance.Characters[appearance.Character].Name;
        string folder = Path.Combine(AppContext.BaseDirectory, "Content", "Players");
        Texture2D Load(string name)
        {
            using var stream = File.OpenRead(Path.Combine(folder, name + ".png"));
            return Texture2D.FromStream(pixel.GraphicsDevice, stream, DefaultColorProcessors.PremultiplyAlpha);
        }

        var body = Load(stem);
        var weapon = appearance.Weapon == 2 ? null : Load(stem + PlayerAppearance.Weapons[appearance.Weapon]);
        return playerAtlases[appearance] = (body, weapon, WhiteSilhouette(body, weapon));
    }

    private static Texture2D WhiteSilhouette(Texture2D body, Texture2D weapon = null)
    {
        var mask = new Color[body.Width * body.Height];
        var overlay = new Color[mask.Length];
        body.GetData(mask);
        weapon?.GetData(overlay);
        for (int i = 0; i < mask.Length; i++)
            mask[i] = mask[i].A != 0 || overlay[i].A != 0 ? Color.White : Color.Transparent;
        var flash = new Texture2D(body.GraphicsDevice, body.Width, body.Height);
        flash.SetData(mask);
        return flash;
    }

    private void DrawPlayer(int id, PlayerAppearance appearance, CoopWorld world, CoopWorld.Actor actor,
        int x, int y, Vector2 scale, bool flash, float alpha, Color tint, bool shieldFlash)
    {
        var (row, frame, flip) = playerMotion[id].Pose(appearance, world, actor);
        if (row is 15 or 17)
        {
            // Snap toward the touching face. A nine-pixel body rests on half-pixel centers.
            if (!flip && actor.X % CoopWorld.Scale != 0)
                x++;
            // A landing or wall-jump stretch must not pull a planted hand off the lip.
            scale = Vector2.One;
        }

        if (world.UsesChakram(id))
        {
            if (DrawChakramPose(id, appearance.Character, world, actor, new Vector2(x, y), tint, alpha)) return;
            if (world.HeldChakrams(id) > 0 && actor.Dash == 0)
            {
                int hip = x - actor.Facing * 5;
                int belt = y - (actor.Duck != 0 ? 5 : 9);
                batch.Draw(ChakramTexture("Chakram"), new Vector2(hip - 8, belt - 8),
                    new Rectangle(0, 0, 16, 16), ActorColor(id) * alpha);
            }
        }
        if (world.UsesPeltast(id))
        {
            DrawPeltast(id, appearance.Character, actor, new Vector2(x, y), row, frame, flip, scale,
                (flash ? Color.White : tint) * alpha, flash, shieldFlash, world.PerfectBlockActive(id));
            return;
        }
        DrawPlayerFrame(appearance with { Weapon = world.ChakramOnly(id) ? 2 : 0 }, row, frame, flip, new Vector2(x, y), scale, flash, (flash ? Color.White : tint) * alpha);
    }

    private void DrawPlayerFrame(PlayerAppearance appearance, int row, int frame, bool flip, Vector2 feet,
        Vector2 scale, bool flash, Color color)
    {
        var atlas = PlayerAtlas(appearance);
        var source = new Rectangle(frame * 32, row * 26, 32, 26);
        void Draw(Texture2D texture) => batch.Draw(texture, feet, source, color,
            0, new Vector2(16, 23), scale, flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        if (flash)
            Draw(atlas.Flash);
        else
        {
            Draw(atlas.Body);
            if (atlas.Weapon != null) Draw(atlas.Weapon);
        }
    }
}
