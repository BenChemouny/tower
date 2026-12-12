using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private readonly Texture2D archerBody, archerBow, armorArcherBody, armorArcherBow;

    internal static (int Frame, int Facing, int AimX, int AimY) EnemyArcherPose(
        CoopWorld world, int id, CoopWorld.Actor actor, ArenaFeedback.ArcherRelease release)
    {
        int time = world.ActionTick + id * 7;
        bool ready = actor.Health > 0 && world.IsTangible(id);
        int age = world.Tick - release.Tick;
        if (ready && release.Tick > 0 && actor.Generation == release.Generation && age is >= 0 and < CoopWorld.ArcherRecoveryTicks)
        {
            int frame = age switch { < 3 => 17, < 6 => 18, < 11 => 19, < 16 => 20, < 23 => 21, _ => 22 };
            int facing = actor.Kind == ArenaPieceKind.ArmorArcher || release.X == 0 ? actor.Facing : release.X;
            return (frame, facing, release.X, frame < 21 ? release.Y : 0);
        }

        int remaining = world.ArcherTicksUntilShot(id);
        if (ready && actor.Ammo > 0 && remaining is > 0 and <= CoopWorld.ArcherDrawTicks)
        {
            var (x, y) = world.ArcherAim(id);
            if (x != 0 || y != 0)
            {
                int frame = remaining switch { > 32 => 12, > 27 => 13, > 21 => 14, > 14 => 15, _ => 16 };
                int facing = x == 0 || actor.Kind == ArenaPieceKind.ArmorArcher ? actor.Facing : x;
                return (frame, facing, x, frame == 12 ? 0 : y);
            }
        }

        int idle = (time % 43) switch { < 13 => 0, < 22 => 1, < 34 => 2, _ => 3 };
        int stride = 4 + time / 5 % 8;
        return (ready && actor.Vx != 0 ? stride : idle, actor.Facing, 1, 0);
    }

    private void DrawEnemyArcher(CoopWorld world, int id, CoopWorld.Actor actor, ArenaFeedback feedback,
        Vector2 feet, Vector2 scale, bool flash, float alpha, Color tint)
    {
        var pose = EnemyArcherPose(world, id, actor, feedback?.LastArcherRelease(id) ?? default);
        bool armored = actor.Kind == ArenaPieceKind.ArmorArcher;
        int? stride = !armored && pose.Frame >= 12 && actor.Vx != 0 && actor.Vy == 0
            ? 4 + (world.ActionTick + id * 7) / 5 % 8 : null;
        var color = (flash ? Color.LightSkyBlue : tint) * alpha;
        DrawEnemyArcherFrame(armored, pose, feet, scale, color, stride);
    }

    private void DrawEnemyArcherFrame(bool armored, (int Frame, int Facing, int AimX, int AimY) pose,
        Vector2 feet, Vector2 scale, Color color, int? stride = null)
    {
        var (frame, facing, aimX, aimY) = pose;
        var source = new Rectangle(frame * 32, 0, 32, 26);
        var flip = facing < 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
        if (stride is { } movingFrame)
        {
            // The archer can patrol through a draw. Keep the authored upper-body pose over the moving feet.
            batch.Draw(archerBody, feet, new Rectangle(source.X, 0, 32, 19), color, 0,
                new Vector2(16, 23), scale, flip, 0);
            batch.Draw(archerBody, feet, new Rectangle(movingFrame * 32, 19, 32, 7), color, 0,
                new Vector2(16, 4), scale, flip, 0);
        }
        else
            batch.Draw(armored ? armorArcherBody : archerBody, feet, source, color, 0, new Vector2(16, 23), scale, flip, 0);
        float angle = aimY == 0 ? 0 : facing * MathF.Atan2(aimY, Math.Abs(aimX));
        batch.Draw(armored ? armorArcherBow : archerBow, feet - new Vector2(0, 9 * scale.Y), source, color, angle,
            new Vector2(16, 14), scale, flip, 0);
    }
}
