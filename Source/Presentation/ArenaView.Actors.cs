using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Session.Playback;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private void DrawActors(CoopWorld world, int localSlot, Vector2? remotePosition, ArenaDisplay display,
        ArenaFeedback feedback = null, bool predicted = false, ArenaLightingRenderer lights = null, bool shadowsOnly = false)
    {
        if (!predicted && !shadowsOnly) DrawBossTelegraphs(world, display);
        for (int i = 0; i < world.Actors.Length; i++)
        {
            var actor = world.Actors[i];
            if (actor.Kind is ArenaPieceKind.Colossus or ArenaPieceKind.Collector) continue;
            if (actor.Respawn != 0 && world.UsesCorpse(i)) continue;
            if (i >= CoopWorld.PlayerCapacity && world.Tick < actor.SpawnStart)
                continue;
            CoopWorld.Actor pose = default;
            bool held = display != ArenaDisplay.Hitboxes && feedback != null && feedback.TryGetHeldPose(i, out pose);
            if (actor.Respawn != 0 && i >= CoopWorld.PlayerCapacity && display != ArenaDisplay.Hitboxes &&
                feedback != null && feedback.TryGetEnemyDefeatPose(i, out var defeated))
            {
                pose = defeated;
                held = true;
            }
            held &= pose.Generation == actor.Generation;
            if (actor.Respawn != 0 && !held && (display == ArenaDisplay.Hitboxes || world.BellEyeDefeatAge(actor) < 0))
                continue;
            if (!held)
                pose = actor;
            Vector2 feet = !held && i == 1 - localSlot && remotePosition is { } position
                ? position
                : new Vector2(pose.X / (float)CoopWorld.Scale, pose.Y / (float)CoopWorld.Scale);
            float alpha = SpawnOpacity(world.Tick, i, actor);
            int protection = world.ProtectionLeft(i);
            if (protection > 0 && protection % 10 < 4) alpha *= .54f;
            if (shadowsOnly)
            {
                if (pose.Respawn == 0)
                    DrawContactShadow(world, feet, pose.Kind, alpha);
            }
            else
                WrappedActor(world, i, localSlot, feet, display, predicted, pose, feedback, lights, alpha);
        }
    }

    private void DrawBullets(CoopWorld world, ArenaDisplay display, bool predicted = false, ArenaLightingRenderer lights = null)
    {
        foreach (var shot in world.Bullets)
        {
            if (shot.Expires == 0)
                continue;
            var center = new Vector2(shot.X / CoopWorld.Scale, shot.Y / CoopWorld.Scale);
            var color = shot.Reflected ? ActorColor(shot.Owner) : BulletColor;
            var rim = new Color(color.ToVector3() * (lights?.EntityTint(center) ?? Color.White).ToVector3());
            for (int dy = -CoopWorld.Height; dy <= CoopWorld.Height; dy += CoopWorld.Height)
                for (int dx = -CoopWorld.Width; dx <= CoopWorld.Width; dx += CoopWorld.Width)
                {
                    var at = center + new Vector2(dx, dy);
                    if (display != ArenaDisplay.Hitboxes)
                    {
                        var origin = at - new Vector2(bullet.Width / 2, bullet.Height / 2);
                        batch.Draw(bullet, origin, rim);
                        batch.Draw(bulletCore, origin, color);
                    }
                    if (display != ArenaDisplay.Sprites)
                        Cross(at, predicted ? ForecastDamage : color, 1);
                }
        }
    }

    private void DrawArrows(CoopWorld world, ArenaDisplay display, ArenaFeedback feedback = null, bool predicted = false, ArenaLightingRenderer lights = null)
    {
        for (int i = 0; i < world.Arrows.Length; i++)
        {
            var arrow = world.Arrows[i];
            if (arrow.Mode is 0 or CoopWorld.StoredArrow)
                continue;
            if (display != ArenaDisplay.Hitboxes)
                DrawWrappedArrow(feedback?.DrawnArrow(i, arrow) ?? arrow, world, drawSprite: true, predicted, lights: lights);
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
            if (arrow.Mode is not (0 or CoopWorld.StoredArrow))
                DrawWrappedArrow(arrow, world, drawSprite: true, predicted: false, tint: MovementGhostColor * .65f);
    }

    private void DrawWrappedArrow(CoopWorld.Arrow arrow, CoopWorld world, bool drawSprite, bool predicted, Color? tint = null, ArenaLightingRenderer lights = null)
    {
        var tuning = world.Tuning;
        var at = new Vector2(arrow.X / (float)CoopWorld.Scale, arrow.Y / (float)CoopWorld.Scale);
        Color arrowColor = tint ?? lights?.EntityTint(at) ?? Color.White;
        float rotation = MathF.Atan2(arrow.Vy, arrow.Vx);
        if (drawSprite && arrow.Mode == 1 && arrow.Ricochet == 4)
            rotation += Math.Clamp(world.ActionTick - arrow.ImpactHoldUntil + 1, 0, 12) * MathHelper.Pi / 6;
        var projectile = world.ProjectileTuning(arrow);
        float length = projectile.ArrowLengthPixels;
        float halfThickness = projectile.ArrowThicknessPixels / 2f;
        const float tipAnchor = (float)ArrowTuning.TipAnchorNumerator / ArrowTuning.TipAnchorDenominator;
        int margin = Math.Max(projectile.ArrowLengthPixels, projectile.ArrowThicknessPixels);
        for (int y = -CoopWorld.Height; y <= CoopWorld.Height; y += CoopWorld.Height)
            for (int x = -CoopWorld.Width; x <= CoopWorld.Width; x += CoopWorld.Width)
            {
                var position = at + new Vector2(x, y);
                if (position.X < -margin || position.X >= CoopWorld.Width + margin ||
                    position.Y < -margin || position.Y >= CoopWorld.Height + margin)
                    continue;
                if (drawSprite)
                {
                    int color = Math.Min(arrow.Ejected ? arrow.OriginalOwner : arrow.Owner, CoopWorld.PlayerCapacity);
                    var sprite = world.IsSpear(arrow) ? spearSprites[color] : arrowSprites[color];
                    if (arrow.Ejected && arrow.Mode == 1 && arrow.Vy < CoopWorld.Scale && !predicted)
                        Outline(position, -3, -3, 7, 7, Color.Aquamarine * .8f);
                    batch.Draw(sprite, position, null, arrowColor, rotation,
                        new Vector2(sprite.Width * tipAnchor, sprite.Height / 2f),
                        new Vector2(length / sprite.Width, 2 * halfThickness / sprite.Height), SpriteEffects.None, 0);
                }
                else
                {
                    Outline(position, -length * tipAnchor, -halfThickness, length, 2 * halfThickness,
                        predicted ? ForecastPickup : Color.LimeGreen, rotation);
                    if (tuning.ExpandedArrowContact)
                        Outline(position, -1, -1, 2, 2, predicted ? ForecastDamage : Color.OrangeRed);
                    else
                        Cross(position, predicted ? ForecastDamage : Color.OrangeRed, 1);
                }
            }
    }

    private void WrappedActor(CoopWorld world, int id, int localSlot, Vector2 at,
        ArenaDisplay display, bool predicted, CoopWorld.Actor pose, ArenaFeedback feedback, ArenaLightingRenderer lights, float alpha)
    {
        var actor = world.Actors[id];
        var tint = lights?.EntityTint(at, SampleHeight(pose.Kind, pose.Duck != 0)) ?? Color.White;
        for (int dy = -CoopWorld.Height; dy <= CoopWorld.Height; dy += CoopWorld.Height)
            for (int dx = -CoopWorld.Width; dx <= CoopWorld.Width; dx += CoopWorld.Width)
            {
                Vector2 drawn = new((int)at.X + dx, (int)at.Y + dy);
                if (display != ArenaDisplay.Hitboxes && pose.Kind == ArenaPieceKind.FlyingEye)
                    DrawFlyer(world, id, pose, drawn, alpha, tint);
                else if (display != ArenaDisplay.Hitboxes && pose.Kind == ArenaPieceKind.BellEye)
                    DrawBellEye(world, id, pose, drawn, alpha, tint);
                else if (display != ArenaDisplay.Hitboxes)
                    DrawActor(world, pose, feedback, id, localSlot, (int)drawn.X, (int)drawn.Y,
                        feedback?.GetScale(id) ?? Vector2.One, feedback?.IsFlashing(id) == true, alpha, tint);
                if (display != ArenaDisplay.Sprites && world.IsTangible(id))
                {
                    var simulated = new Vector2(actor.X / (float)CoopWorld.Scale + dx, actor.Y / (float)CoopWorld.Scale + dy);
                    DrawActorZones(world, id, actor, simulated, drawn, predicted);
                }
            }
    }

    private static int SampleHeight(ArenaPieceKind kind, bool crouched = false) => kind switch
    {
        ArenaPieceKind.BellEye => 20,
        ArenaPieceKind.FlyingEye => 5,
        _ => crouched ? 5 : 12
    };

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

    private void DrawFlyer(CoopWorld world, int id, CoopWorld.Actor pose, Vector2 position, float alpha, Color tint)
    {
        int shotFrame = pose.Health > 0 ? EnemyAnimation.FlyerShotFrame(world, pose) : -1;
        int frame = shotFrame >= 0 ? FlyerShootStart + shotFrame : FlyerFlightFrame(world.Tick, id, pose);
        DrawFlyerFrame(position, frame, pose.Facing, tint * alpha);
    }

    private void DrawFlyerFrame(Vector2 position, int frame, int direction, Color color)
    {
        int columns = flyer.Width / FlyerCellSize;
        var source = new Rectangle(frame % columns * FlyerCellSize, frame / columns * FlyerCellSize,
            FlyerCellSize, FlyerCellSize);
        // The sheet faces left. The shared pivot keeps the eye near the center of the collision body.
        var facing = direction > 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
        batch.Draw(flyer, position, source, color, 0, new Vector2(16, 18), 1, facing, 0);
    }

    private void DrawBellEye(CoopWorld world, int id, CoopWorld.Actor pose, Vector2 position, float alpha, Color tint)
    {
        var (frame, flash, defeated) = EnemyAnimation.BellEyePose(world, id, pose);
        Color color = flash ? new Color(255, 170, 145) : Color.White;
        var boss = world.Boss(id);
        if (boss.Mode == BossMode.Bell && !defeated)
        {
            float pulse = bossFilm.Strength(world, id, BossMoment.Fire, Tower.Session.Configuration.ShowTrack.Animation);
            float hit = bossFilm.Strength(world, id, BossMoment.Hit, Tower.Session.Configuration.ShowTrack.Animation);
            color = Color.Lerp(color, new Color(255, 199, 108), Math.Min(1, pulse));
            tint = Color.Lerp(tint, new Color(255, 187, 147), Math.Min(1, hit));
            if (pulse > 0)
                for (int side = -1; side <= 1; side += 2)
                    Box((int)position.X + side * (24 - (int)(pulse * 6)), (int)position.Y - 5, 2, 2, Brass * pulse);
        }
        if (boss.OpenCore)
            DrawOpenBell(world, boss, position, tint, flash, alpha);
        else
        {
            int offset = world.BellWeakOffset(id) / CoopWorld.Scale;
            int tilt = boss.Mode == BossMode.Bell && !defeated
                ? EncounterAnimation.Swing(boss, world.ActionTick, offset, GameFeelTuning.Current.ReducedMotion) : -1;
            DrawBellEyeFrame(position, frame, (flash ? color : tint) * alpha, color * alpha, offset, tilt);
            if (boss.Mode == BossMode.Bell && world.BossVulnerable(id))
            {
                int half = world.WeakWidth(id) / 2;
                int x = (int)position.X + offset, y = (int)position.Y + 3;
                Box(x - half, y, 3, 1, Ice * alpha);
                Box(x + half - 3, y, 3, 1, Ice * alpha);
                Box(x - half, y - 2, 1, 2, Ice * alpha);
                Box(x + half - 1, y - 2, 1, 2, Ice * alpha);
            }
        }
        if (boss.Mode == BossMode.Bell) return;
        if (!defeated && boss.Mode != BossMode.Classic)
        {
            int x = (int)position.X - 18, y = (int)position.Y - 43;
            Box(x - 1, y - 1, 38, 4, Color.Black * (.7f * alpha));
            Box(x, y, 36 * pose.Health / boss.MaxHealth, 2, BulletColor * alpha);
            Box(x + 36 * world.Tuning.Boss.PhaseTwoPercent / 100, y, 1, 2, Color.White * alpha);
        }
        else if (!defeated)
            for (int i = 0; i < pose.Health; i++)
                Box((int)position.X - (pose.Health * 5 - 2) / 2 + i * 5, (int)position.Y - 44, 3, 2, BulletColor * alpha);
    }

    private void DrawBellEyeFrame(Vector2 position, int frame, Color color, Color iris, int offset = 0, int tilt = -1)
    {
        const int cellWidth = 56, cellHeight = 52;
        int columns = bellEye.Width / cellWidth;
        var source = new Rectangle(frame % columns * cellWidth, frame / columns * cellHeight, cellWidth, cellHeight);
        // The exposed eye ends at the simulation's bottom edge in the neutral pose.
        var pivot = new Vector2(28, 44);
        if (tilt >= 0)
        {
            // Replace only the crown. The lower lip uses the authored closing frames.
            batch.Draw(bellSwing, position, new Rectangle(56 * tilt, 0, 56, 52), color, 0, pivot, 1, SpriteEffects.None, 0);
            var lip = new Rectangle(source.X, source.Y + 37, 56, 15);
            batch.Draw(bellEye, position, lip, color, 0, new Vector2(28, 7), 1, SpriteEffects.None, 0);
        }
        else batch.Draw(bellEye, position, source, color, 0, pivot, 1, SpriteEffects.None, 0);
        if (offset != 0)
            batch.Draw(bellEyeIris, position, source, new Color(33, 17, 42), 0, pivot, 1, SpriteEffects.None, 0);
        batch.Draw(bellEyeIris, position + Vector2.UnitX * offset, source, iris, 0, pivot, 1, SpriteEffects.None, 0);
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

    private void DrawActor(CoopWorld world, CoopWorld.Actor a, ArenaFeedback feedback, int id, int localSlot, int x, int y, Vector2 scale, bool flash, float alpha, Color tint)
    {
        Color color = ActorColor(id, a.Kind);
        if (flash || a.Dash != 0)
            color = Color.White;
        color *= alpha;
        int height = (int)MathF.Round(world.BodyHeight(id, a) * scale.Y);
        int width = (int)MathF.Round(world.BodyWidth(id) * scale.X);
        if (id < world.PlayerCount && (PlayerLooks[id].HasValue || world.UsesPeltast(id) || world.UsesChakram(id)))
            DrawPlayer(id, PlayerLooks[id] ?? default, world, a, x, y, scale, flash, alpha, tint,
                feedback?.IsShieldFlashing(id) == true);
        else if (id >= CoopWorld.PlayerCapacity && ArenaDefinition.IsArcher(a.Kind))
            DrawEnemyArcher(world, id, a, feedback, new Vector2(x, y), scale, flash, alpha, tint);
        else
        {
            Box(x - width / 2, y - height, width, height, flash ? color : new Color(color.ToVector4() * tint.ToVector4()));
            if (!flash)
                Box(x + a.Facing - 1, y - height + 2, 2, 2, new Color(35, 24, 49) * alpha);
        }
        if (a.Shield != 0)
        {
            int frame = world.ActionTick / 4 % (halfMoon.Width / 21);
            batch.Draw(halfMoon, new Vector2(x - 10, y - 18), new Rectangle(frame * 21, 0, 21, 19),
                ActorColor(id, a.Kind) * alpha);
        }
        if (a.Aiming != 0 && !world.UsesPeltast(id))
        {
            int aimX = x + a.AimX * 14, aimY = y - world.ArrowOriginHeight(id, a) + a.AimY * 14;
            Box(aimX - 2, aimY, 5, 1, Color.White);
            Box(aimX, aimY - 2, 1, 5, Color.White);
        }
        if (alpha == 1f && !CoopWorld.IsFlyer(a.Kind))
        {
            Color playerColor = ActorColor(id, a.Kind);
            int top = y - height;
            if (world.UsesPeltast(id))
                DrawWeaponAmmo(x, top - 14, a.Ammo, playerColor, ring: false);
            else if (world.ChakramOnly(id))
                DrawWeaponAmmo(x, top - 14, world.HeldChakrams(id), playerColor, ring: true);
            else
                DrawAmmo(x, top - (id == localSlot ? 13 : 9), a.Ammo, playerColor);
        }
        if (id == localSlot)
            Box(x - 2, y - height - 4, 4, 2, color);
    }

    private void DrawWeaponAmmo(int x, int y, int count, Color color, bool ring)
    {
        // Each 7×8 cell has fixed ink and glints above its player-color mask.
        count = Math.Clamp(count, 0, CoopWorld.MaxWeaponCapacity);
        var face = new Rectangle(ring ? 7 : 0, 0, 7, 8);
        var mask = new Rectangle(face.X, 8, 7, 8);
        for (int i = 0; i < count; i++)
        {
            var at = new Vector2(x - 3 * count + i * 6, y);
            batch.Draw(ammoIcons, at, face, Color.White);
            batch.Draw(ammoIcons, at, mask, color);
        }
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
