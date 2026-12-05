using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private void DrawActors(CoopWorld world, int localSlot, Vector2? remotePosition, ArenaDisplay display,
        ArenaFeedback feedback = null, bool predicted = false)
    {
        for (int i = 0; i < world.Actors.Length; i++)
        {
            var actor = world.Actors[i];
            CoopWorld.Actor pose = default;
            bool held = display != ArenaDisplay.Hitboxes && feedback != null && feedback.TryGetHeldPose(i, out pose);
            if (actor.Respawn != 0 && i >= CoopWorld.PlayerCapacity && display != ArenaDisplay.Hitboxes &&
                feedback != null && feedback.TryGetEnemyDefeatPose(i, out var defeated))
            {
                pose = defeated;
                held = true;
            }
            held &= pose.Generation == actor.Generation;
            if (actor.Respawn == 0 || held || display != ArenaDisplay.Hitboxes && world.BellEyeDefeatAge(actor) >= 0)
                WrappedActor(world, i, localSlot, held ? null : remotePosition, display, predicted,
                    held ? pose : actor, feedback);
        }
    }

    private void DrawBullets(CoopWorld world, ArenaDisplay display, bool predicted = false)
    {
        foreach (var shot in world.Bullets)
        {
            if (shot.Expires == 0)
                continue;
            var center = new Vector2(shot.X / CoopWorld.Scale, shot.Y / CoopWorld.Scale);
            for (int dy = -CoopWorld.Height; dy <= CoopWorld.Height; dy += CoopWorld.Height)
                for (int dx = -CoopWorld.Width; dx <= CoopWorld.Width; dx += CoopWorld.Width)
                {
                    var at = center + new Vector2(dx, dy);
                    if (display != ArenaDisplay.Hitboxes)
                        batch.Draw(bullet, at - new Vector2(bullet.Width / 2, bullet.Height / 2), BulletColor);
                    if (display != ArenaDisplay.Sprites)
                        Cross(at, predicted ? ForecastDamage : BulletColor, 1);
                }
        }
    }

    private void DrawArrows(CoopWorld world, ArenaDisplay display, ArenaFeedback feedback = null, bool predicted = false)
    {
        for (int i = 0; i < world.Arrows.Length; i++)
        {
            var arrow = world.Arrows[i];
            if (arrow.Mode == 0)
                continue;
            if (display != ArenaDisplay.Hitboxes)
                DrawWrappedArrow(feedback?.DrawnArrow(i, arrow) ?? arrow, world, drawSprite: true, predicted);
            if (display != ArenaDisplay.Sprites)
                DrawWrappedArrow(arrow, world, drawSprite: false, predicted);
        }
    }

    private void DrawMovementGhost(CoopWorld world)
    {
        var actor = world.Actors[0];
        if (actor.Respawn == 0)
        {
            int left = actor.X / CoopWorld.Scale - world.BodyWidth(0) / 2;
            int height = world.BodyHeight(0, actor);
            int top = actor.Y / CoopWorld.Scale - height;
            int width = world.BodyWidth(0);
            for (int y = -CoopWorld.Height; y <= CoopWorld.Height; y += CoopWorld.Height)
                for (int x = -CoopWorld.Width; x <= CoopWorld.Width; x += CoopWorld.Width)
                {
                    int drawX = left + x, drawY = top + y;
                    Box(drawX - 2, drawY - 1, width + 4, 1, MovementGhostColor);
                    Box(drawX - 2, drawY + height, width + 4, 1, MovementGhostColor);
                    Box(drawX - 2, drawY, 1, height, MovementGhostColor);
                    Box(drawX + width + 1, drawY, 1, height, MovementGhostColor);
                    Box(drawX, drawY, width, height, MovementGhostColor * (actor.Dash > 0 ? .8f : .45f));
                    Box(drawX + width / 2 + actor.Facing - 1, drawY + 2, 2, 2, new Color(40, 29, 57));
                }
        }
        foreach (var arrow in world.Arrows)
            if (arrow.Mode != 0)
                DrawWrappedArrow(arrow, world, drawSprite: true, predicted: false, tint: MovementGhostColor * .65f);
    }

    private void DrawWrappedArrow(CoopWorld.Arrow arrow, CoopWorld world, bool drawSprite, bool predicted, Color? tint = null)
    {
        var tuning = world.Tuning;
        var at = new Vector2(arrow.X / (float)CoopWorld.Scale, arrow.Y / (float)CoopWorld.Scale);
        float rotation = MathF.Atan2(arrow.Vy, arrow.Vx);
        if (drawSprite && arrow.Mode == 1 && arrow.Ricochet == 4)
            rotation += Math.Clamp(world.ActionTick - arrow.ImpactHoldUntil + 1, 0, 12) * MathHelper.Pi / 6;
        float length = tuning.Arrows.ArrowLengthPixels;
        float halfThickness = tuning.Arrows.ArrowThicknessPixels / 2f;
        int margin = Math.Max(tuning.Arrows.ArrowLengthPixels, tuning.Arrows.ArrowThicknessPixels);
        for (int y = -CoopWorld.Height; y <= CoopWorld.Height; y += CoopWorld.Height)
            for (int x = -CoopWorld.Width; x <= CoopWorld.Width; x += CoopWorld.Width)
            {
                var position = at + new Vector2(x, y);
                if (position.X < -margin || position.X >= CoopWorld.Width + margin ||
                    position.Y < -margin || position.Y >= CoopWorld.Height + margin)
                    continue;
                if (drawSprite)
                    batch.Draw(arrowSprites[Math.Min(arrow.Owner, CoopWorld.PlayerCapacity)], position, null, tint ?? Color.White, rotation,
                        new Vector2(13, 3), new Vector2(length / 14f, halfThickness / 3f), SpriteEffects.None, 0);
                else
                {
                    Outline(position, -length * 13 / 14, -halfThickness, length, 2 * halfThickness,
                        predicted ? ForecastPickup : Color.LimeGreen, rotation);
                    if (tuning.ExpandedArrowContact)
                        Outline(position, -1, -1, 2, 2, predicted ? ForecastDamage : Color.OrangeRed);
                    else
                        Cross(position, predicted ? ForecastDamage : Color.OrangeRed, 1);
                }
            }
    }

    private void WrappedActor(CoopWorld world, int id, int localSlot, Vector2? remotePosition,
        ArenaDisplay display, bool predicted, CoopWorld.Actor pose, ArenaFeedback feedback)
    {
        var actor = world.Actors[id];
        if (world.Tick < actor.SpawnStart && id >= CoopWorld.PlayerCapacity)
            return;
        float alpha = SpawnOpacity(world.Tick, id, actor);
        Vector2 at = id == 1 - localSlot && remotePosition is { } position
            ? position
            : new Vector2(pose.X / (float)CoopWorld.Scale, pose.Y / (float)CoopWorld.Scale);
        for (int dy = -CoopWorld.Height; dy <= CoopWorld.Height; dy += CoopWorld.Height)
            for (int dx = -CoopWorld.Width; dx <= CoopWorld.Width; dx += CoopWorld.Width)
            {
                Vector2 drawn = new((int)at.X + dx, (int)at.Y + dy);
                if (display != ArenaDisplay.Hitboxes && pose.Kind == ArenaPieceKind.FlyingEye)
                    DrawFlyer(world, id, pose, drawn, alpha);
                else if (display != ArenaDisplay.Hitboxes && pose.Kind == ArenaPieceKind.BellEye)
                    DrawBellEye(world, id, pose, drawn, alpha);
                else if (display != ArenaDisplay.Hitboxes)
                    DrawActor(world, pose, feedback, id, localSlot, (int)drawn.X, (int)drawn.Y,
                        feedback?.GetScale(id) ?? Vector2.One, feedback?.IsFlashing(id) == true, alpha);
                if (display != ArenaDisplay.Sprites && world.IsTangible(id))
                {
                    var simulated = new Vector2(actor.X / (float)CoopWorld.Scale + dx, actor.Y / (float)CoopWorld.Scale + dy);
                    DrawActorZones(world, id, actor, simulated, drawn, predicted);
                }
            }
    }

    private static float SpawnOpacity(int tick, int id, CoopWorld.Actor actor)
    {
        if (id < CoopWorld.PlayerCapacity || actor.Respawn != 0 || tick >= actor.SpawnUntil)
            return 1f;

        int duration = actor.SpawnUntil - actor.SpawnStart;
        int slot = id - CoopWorld.PlayerCapacity;
        int stagger = (int)((5L * slot + 3L * actor.Generation) % 7);
        int delay = stagger * Math.Min(18, duration / 4) / 6;
        return Math.Clamp((tick - actor.SpawnStart - delay) / (float)(duration - delay), 0f, 1f);
    }

    private void DrawFlyer(CoopWorld world, int id, CoopWorld.Actor pose, Vector2 position, float alpha)
    {
        int shotFrame = pose.Health > 0 ? EnemyAnimation.FlyerShotFrame(world, pose) : -1;
        int frame = shotFrame >= 0 ? FlyerShootStart + shotFrame : FlyerFlightFrame(world.Tick, id, pose);
        DrawFlyerFrame(position, frame, pose.Facing, alpha);
    }

    private void DrawFlyerFrame(Vector2 position, int frame, int direction, float alpha)
    {
        int columns = flyer.Width / FlyerCellSize;
        var source = new Rectangle(frame % columns * FlyerCellSize, frame / columns * FlyerCellSize,
            FlyerCellSize, FlyerCellSize);
        // The sheet faces left. The shared pivot keeps the eye near the center of the collision body.
        var facing = direction > 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
        batch.Draw(flyer, position, source, Color.White * alpha, 0, new Vector2(16, 18), 1, facing, 0);
    }

    private void DrawBellEye(CoopWorld world, int id, CoopWorld.Actor pose, Vector2 position, float alpha)
    {
        var (frame, flash, defeated) = EnemyAnimation.BellEyePose(world, id, pose);
        Color color = flash ? new Color(255, 170, 145) : Color.White;
        DrawBellEyeFrame(position, frame, color * alpha);
        if (!defeated)
            for (int i = 0; i < pose.Health; i++)
                Box((int)position.X - (pose.Health * 5 - 2) / 2 + i * 5, (int)position.Y - 44, 3, 2, BulletColor * alpha);
    }

    private void DrawBellEyeFrame(Vector2 position, int frame, Color color)
    {
        const int cellWidth = 56, cellHeight = 52;
        int columns = bellEye.Width / cellWidth;
        var source = new Rectangle(frame % columns * cellWidth, frame / columns * cellHeight, cellWidth, cellHeight);
        // The exposed eye ends at the simulation's bottom edge in the neutral pose.
        batch.Draw(bellEye, position, source, color, 0, new Vector2(28, 44), 1, SpriteEffects.None, 0);
    }

    private static int FlyerFlightFrame(int tick, int id, CoopWorld.Actor pose)
    {
        const int cycle = 2 * (FlyerFlightFrames - 1);
        int slot = id - CoopWorld.PlayerCapacity;
        // Stable across rollback and replay. Reusing a slot starts the next Flyer at a different phase.
        int frameTicks = 4 + (int)((slot + (long)pose.Generation) % 3);
        long offsetTicks = 19L * slot + 7L * pose.Generation;
        int phase = (int)((Math.Max(0, tick - pose.SpawnStart) + offsetTicks) / frameTicks % cycle);
        return Math.Min(phase, cycle - phase);
    }

    private void DrawActor(CoopWorld world, CoopWorld.Actor a, ArenaFeedback feedback, int id, int localSlot, int x, int y, Vector2 scale, bool flash, float alpha)
    {
        Color color = ActorColor(id, a.Kind);
        if (flash || a.Dash != 0)
            color = Color.White;
        color *= alpha;
        int height = (int)MathF.Round(world.BodyHeight(id, a) * scale.Y);
        int width = (int)MathF.Round(world.BodyWidth(id) * scale.X);
        if (id < world.PlayerCount && PlayerLooks[id] is { } appearance)
            DrawPlayer(id, appearance, world, a, x, y, scale, flash, alpha);
        else if (id >= CoopWorld.PlayerCapacity && ArenaDefinition.IsArcher(a.Kind))
            DrawEnemyArcher(world, id, a, feedback, new Vector2(x, y), scale, flash, alpha);
        else
        {
            Box(x - width / 2, y - height, width, height, color);
            if (!flash)
                Box(x + a.Facing - 1, y - height + 2, 2, 2, new Color(35, 24, 49) * alpha);
        }
        if (a.Shield != 0)
        {
            Box(x - width / 2 - 1, y - height, 1, height, Color.LightSkyBlue);
            Box(x - width / 2 + width, y - height, 1, height, Color.LightSkyBlue);
        }
        if (a.Aiming != 0)
        {
            int aimX = x + a.AimX * 14, aimY = y - world.ArrowOriginHeight(id, a) + a.AimY * 14;
            Box(aimX - 2, aimY, 5, 1, Color.White);
            Box(aimX, aimY - 2, 1, 5, Color.White);
        }
        if (alpha == 1f && !CoopWorld.IsFlyer(a.Kind))
            DrawAmmo(x, y - height - (id == localSlot ? 13 : 9), a.Ammo, ActorColor(id, a.Kind));
        if (id == localSlot)
            Box(x - 2, y - height - 4, 4, 2, color);
    }

    private void DrawAmmo(int x, int y, int ammo, Color color)
    {
        for (int i = 0; i < ammo; i++)
        {
            int at = x - ammo * 2 + i * 4;
            Box(at, y + 1, 3, 5, Color.Black);
            Box(at + 1, y, 1, 4, Color.White);
            Box(at, y + 4, 3, 1, color);
        }
    }

    internal static Color ActorColor(int id, ArenaPieceKind kind = ArenaPieceKind.Archer) => id switch
    {
        0 => Accent,
        1 => Peer,
        2 => new Color(151, 163, 255),
        3 => new Color(249, 145, 215),
        _ when ArenaDefinition.IsArcher(kind) => new Color(236, 64, 74),
        _ => new Color(236, 148, 92)
    };
}
