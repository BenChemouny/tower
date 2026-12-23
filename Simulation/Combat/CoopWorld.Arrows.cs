using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private static int MaxArrowAge(ArrowTuning t) => Math.Max(t.ArrowBurstTicks + 1, t.ShooterGraceTicks);

    // Cleared is 0 inside the muzzle, 1 once separated, or 2 while the tip
    // is clear for clashes and catches but the shaft may still overlap its shooter.
    private const int TipClearOnly = 2;

    private void StepArrows(bool seeking)
    {
        for (int i = 0; i < arrows.Length; i++)
        {
            ref Arrow a = ref arrows[i];
            if (a.Mode is 0 or StoredArrow || ActionTick < a.ImpactHoldUntil)
                continue;
            if (!Tuning.LegacyProjectileSafety && a.Mode == 1 &&
                corpses[i].Phase == CorpsePhase.Attached && FullyFaded(corpses[i]))
                corpses[i] = default;
            if (a.Mode == 3)
            {
                if (ActionTick >= a.PendingUntil)
                    ResolveArrowHit(i, a.PendingTarget);
                continue;
            }
            if (a.Mode == 2)
            {
                if (a.SupportTile != 0)
                {
                    var support = tiles[a.SupportTile - 1];
                    int supportedY = support.Y + a.SupportOffsetY;
                    a.X = Wrap(support.X + a.SupportOffsetX, Width * Scale);
                    a.Y = Wrap(supportedY, Height * Scale);
                    if (support.Mode == 3)
                    {
                        if (a.Y != supportedY)
                        {
                            a.Wrapped = 1;
                            counters.Wraps++;
                        }
                        DropArrow(ref a);
                        continue;
                    }
                }
                a.Rest = Math.Min(12, a.Rest + 1);
                if (a.Rest >= 12)
                    TryPickUpArrow(i);
                continue;
            }

            var settings = ProjectileTuning(a);
            int gravityStep = (settings.ArrowGravity * Scale + 1800) / 3600;
            int fallLimit = settings.ArrowTerminalSpeed * Scale / 60;
            if (a.PickupDelay > 0)
                a.PickupDelay--;
            if (a.Ricochet != 0)
            {
                bool bellEyeArmor = a.Ricochet == 4;
                int drag = bellEyeArmor ? BellEyeArmorDragPercent : settings.ArrowBounceHorizontalDragPercent;
                // Keep enough sideways travel for a top hit to clear the seal.
                if (a.Ricochet == SealRebound) drag /= 5;
                // Core returns fly toward the attacker for half a second before falling.
                if (a.Ricochet == CoreReturn && ActionTick < a.DeflectUntil) continue;
                int gravity = bellEyeArmor ? gravityStep * 3 / 2 : gravityStep;
                a.Vx = a.Vx * (100 - drag) / 100;
                a.Vy = Math.Min(fallLimit, a.Vy + gravity);
                if (a.Harmless > 0 && a.Vy > 0)
                    a.Harmless = Math.Max(0, a.Harmless - a.Vy);
                continue;
            }

            a.Age = Math.Min(MaxArrowAge(settings), a.Age + 1);
            if (a.Age > settings.ArrowBurstTicks)
            {
                if (a.SeekTarget > 0)
                    a.SeekTarget = 0;
                a.Vy = Math.Min(fallLimit, a.Vy + gravityStep);
            }
            else if (corpses[i].Phase == CorpsePhase.None && (a.Age > 1 || Tuning.ExpandedArrowContact))
                ApplySeeking(ref a, seeking);
        }

        // Shared substeps keep opposing arrows from skipping each other.
        const int steps = 12;
        Span<(int X, int Y)> previousTips = stackalloc (int, int)[ArrowCapacity];
        for (int step = 0; step < steps; step++)
        {
            for (int i = 0; i < arrows.Length; i++)
            {
                ref Arrow a = ref arrows[i];
                if (a.Mode != 1 || ActionTick < a.ImpactHoldUntil)
                    continue;
                previousTips[i] = (a.X, a.Y);
                int x = a.X + Slice(a.Vx, step, steps);
                int y = a.Y + Slice(a.Vy, step, steps);
                x = Wrap(x, Width * Scale);
                y = Wrap(y, Height * Scale);
                int supportTile = FindArrowTerrain(x, y, a.Y);
                if (supportTile >= 0)
                {
                    if (TrySkimTerrain(ref a, x, y))
                        continue;
                    bool pierce = !Tuning.LegacyProjectileInteractions && IsSpear(a) && CanInterceptProjectile(i);
                    if (HitBreakable(supportTile, pierce, i))
                    {
                        if (pierce)
                            MoveArrowTip(ref a, x, y);
                        else
                            DropArrow(ref a);
                    }
                    else
                    {
                        a.Mode = 2;
                        Sounds |= WorldSound.Terrain;
                        bool side = x != a.X && (y == a.Y || FindArrowTerrain(x, a.Y, a.Y) >= 0);
                        impacts.Add(new WorldImpact(IsSpear(a) ? ImpactKind.SpearTerrain : ImpactKind.ArrowTerrain,
                            a.X, a.Y, a.Vx, a.Vy, source: a.Owner,
                            surfaceX: side ? Math.Sign(a.Vx) : 0, surfaceY: side ? 0 : Math.Sign(a.Vy)));
                        a.SupportTile = supportTile;
                        if (supportTile != 0)
                        {
                            a.SupportOffsetX = Difference(tiles[supportTile - 1].X, a.X, Width);
                            a.SupportOffsetY = a.Y - tiles[supportTile - 1].Y;
                        }
                    }
                    continue;
                }
                MoveArrowTip(ref a, x, y);
            }

            Tink();
            for (int i = 0; i < arrows.Length; i++)
            {
                if (arrows[i].Mode != 1 || ActionTick < arrows[i].ImpactHoldUntil)
                    continue;
                if (!Tuning.LegacyProjectileSafety || corpses[i].Phase == CorpsePhase.None)
                    ArrowContact(i, previousTips[i].X, previousTips[i].Y);
                // v48 allowed pickup after fading at any speed.
                else if (!Tuning.LegacyFadedCarriers && FullyFaded(corpses[i]) && arrows[i].PickupDelay == 0)
                    TryPickUpArrow(i);
            }
        }

        // Actors move a whole tick before the first projectile substep. Compare
        // the shaft and shooter only after both have finished moving for the tick.
        foreach (ref var shot in arrows.AsSpan())
        {
            if (shot.Cleared != TipClearOnly) continue;
            // A pending hit pauses the shaft while its shooter can still move.
            // Only older recordings treat that pause or burst expiry as separation.
            bool ended = Tuning.LegacyPartialLaunchClearance
                ? shot.Mode != 1 || shot.Age >= ProjectileTuning(shot).ArrowBurstTicks
                : shot.Mode is not (1 or 3);
            if (ended || !IsArrowOwner(shot, shot.Owner) || !ArrowBodyOverlapsActor(shot.Owner, shot, padding: 0))
                shot.Cleared = 1;
        }
    }

    // Terrain probes return a one-based dynamic slot, zero for static terrain or -1 for air.
    private bool HitBreakable(int surface, bool pierce = false, int arrow = -1)
    {
        if (surface > DynamicTileCount)
            return SurfaceResponse(surface - 1 - DynamicTileCount, arrow < 0 ? ProjectileKind.Chakram :
                arrows[arrow].Kind) == ComponentResponse.Damage &&
                (arrow < 0 || arrows[arrow].SeekTarget != -1 && CanInterceptProjectile(arrow))
                && StrikeSegment(surface - 1 - DynamicTileCount);
        if (surface <= 0 || Arena.Dynamic[surface - 1].Kind != ArenaPieceKind.BreakableBlock)
            return false;
        int index = surface - 1;
        ref var tile = ref tiles[index];
        if (tile.Mode == 3) return false;
        tile.BreakHits = pierce ? 3 : tile.BreakHits + 1;
        if (tile.BreakHits < 3) return false;
        tile.Mode = 3;
        counters.BrokenTiles++;
        Sounds |= WorldSound.Break;
        impacts.Add(new WorldImpact(ImpactKind.BreakableShatter,
            tile.X + TileWidth(index) * Scale / 2, tile.Y + TileHeight(index) * Scale / 2, 0, -Scale));
        return true;
    }

    private bool TrySkimTerrain(ref Arrow arrow, int x, int y)
    {
        int skim = ProjectileTuning(arrow).ArrowTerrainSkimPercent;
        if (skim == 0 || arrow.Vx == 0 || arrow.Vy == 0 || arrow.Ricochet != 0)
            return false;

        int vx = Math.Abs(arrow.Vx), vy = Math.Abs(arrow.Vy);
        if (vy * 100 <= vx * skim && FindArrowTerrain(x, arrow.Y, arrow.Y) < 0)
        {
            MoveArrowTip(ref arrow, x, arrow.Y);
            arrow.Vy = 0;
        }
        else if (vx * 100 <= vy * skim && FindArrowTerrain(arrow.X, y, arrow.Y) < 0)
        {
            MoveArrowTip(ref arrow, arrow.X, y);
            arrow.Vx = 0;
        }
        else
            return false;

        // Do not let an active seek lock steer straight back into the surface.
        arrow.SeekTarget = -1;
        return true;
    }

    private void MoveArrowTip(ref Arrow arrow, int x, int y)
    {
        if (x != arrow.X || y != arrow.Y)
            TriggerCrushersFromProjectile(x, y);
        if (Math.Abs(x - arrow.X) > Width * Scale / 2 || Math.Abs(y - arrow.Y) > Height * Scale / 2)
        {
            arrow.Wrapped = 1;
            counters.Wraps++;
        }
        arrow.X = x;
        arrow.Y = y;
        if (arrow.Cleared != 0) return;
        int owner = arrow.Owner;
        if (!IsArrowOwner(arrow, owner))
            arrow.Cleared = 1;
        else if (!(Tuning.LegacyProjectileSafety ? ActorContains(owner, x, y) : TipOverlapsActor(owner, arrow)))
        {
            if (!Tuning.LegacyPartialLaunchClearance)
            {
                arrow.Cleared = arrow.Ricochet == 0 ? TipClearOnly : 1;
                return;
            }
            // v61–68 checked the shaft only for moving or crouched players.
            ref var shooter = ref actors[owner];
            bool movingLaunch = !Tuning.LegacyLaunchClearance && owner < PlayerCount &&
                (shooter.Vx != 0 || shooter.Vy != 0 || shooter.Duck != 0) &&
                arrow.Age <= ProjectileTuning(arrow).ArrowBurstTicks;
            arrow.Cleared = movingLaunch ? TipClearOnly : 1;
        }
    }

    private void DropArrow(ref Arrow arrow)
    {
        if (!Tuning.LegacyPartialLaunchClearance)
            arrow.Cleared = 1;
        arrow.Mode = 1;
        arrow.Vx = arrow.Vy = 0;
        arrow.Age = MaxArrowAge(ProjectileTuning(arrow));
        arrow.SeekTarget = -1; // An arrow falling from terrain does not resume seeking.
        arrow.Rest = arrow.SupportTile = arrow.SupportOffsetX = arrow.SupportOffsetY = 0;
    }

    // -1 is empty, 0 is permanent terrain, and positive values identify a tile.
    private int FindArrowTerrain(int x, int y, int previousY, bool blocksOnGlass = false)
    {
        if (blocksOnGlass)
            foreach (var tile in Arena.Glass)
                if (InRect(x, y, tile))
                    return 0;
        foreach (var tile in Arena.Solids)
            if (InRect(x, y, tile))
                return 0;
        foreach (var platform in Arena.OneWays)
        {
            int top = platform.Top * Scale;
            if (previousY <= top && y >= top && Difference(previousY, y, Height) > 0 &&
                x >= platform.Left * Scale && x < platform.Right * Scale)
                return 0;
        }
        for (int i = 0; i < SurfaceCount; i++)
            if (tiles[i].Mode < 3 && ArrowInTile(i, x, y))
                return i + 1;
        return -1;
    }

    private void Tink()
    {
        for (int i = 0; i < arrows.Length; i++)
        {
            ref Arrow a = ref arrows[i];
            if (corpses[i].Phase != CorpsePhase.None || a.Mode != 1 || ActionTick < a.ImpactHoldUntil || a.Cleared == 0 || IsRecoverable(a))
                continue;
            for (int j = i + 1; j < arrows.Length; j++)
            {
                ref Arrow b = ref arrows[j];
                if (corpses[j].Phase != CorpsePhase.None || b.Mode != 1 || ActionTick < b.ImpactHoldUntil || b.Cleared == 0 || IsRecoverable(b) || (a.Owner == b.Owner && a.OwnerGeneration == b.OwnerGeneration) ||
                    (long)a.Vx * b.Vx + (long)a.Vy * b.Vy >= 0)
                    continue;
                int dx = Difference(a.X, b.X, Width);
                int dy = Difference(a.Y, b.Y, Height);
                var first = ProjectileTuning(a);
                var second = ProjectileTuning(b);
                int radius = Math.Max(first.ArrowTinkRadiusPixels, second.ArrowTinkRadiusPixels) * Scale;
                if (Math.Abs(dx) > radius || Math.Abs(dy) > radius ||
                    (long)dx * (b.Vx - a.Vx) + (long)dy * (b.Vy - a.Vy) > 0)
                    continue;
                int middleX = Wrap(a.X + dx / 2, Width * Scale);
                int middleY = Wrap(a.Y + dy / 2, Height * Scale);
                impacts.Add(new WorldImpact(ImpactKind.Tink, middleX, middleY, a.Vx, a.Vy,
                    target: i, source: j, firstArrow: a, secondArrow: b));
                int separation = Math.Sign(Difference(a.X, b.X, Width));
                if (separation == 0)
                    separation = a.Vx < b.Vx ? -1 : 1;
                bool spearA = IsSpear(a), spearB = IsSpear(b);
                if (Tuning.LegacySpearContacts || !spearA || spearB)
                    BounceFromClash(ref a, -separation, first);
                if (Tuning.LegacySpearContacts || !spearB || spearA)
                    BounceFromClash(ref b, separation, second);
                counters.Tinks++;
                Sounds |= WorldSound.Tink;
                break;
            }
        }
    }

    private void ClearArrowHitHistory(int id)
    {
        foreach (ref Arrow arrow in arrows.AsSpan())
        {
            if (arrow.Mode == 3 && arrow.PendingTarget == id)
            {
                DropArrow(ref arrow);
                arrow.PendingTarget = arrow.PendingUntil = 0;
            }
            arrow.HitMask &= ~(1 << id);
            if (arrow.SeekTarget == id + 1)
                arrow.SeekTarget = 0;
        }
    }
    private void BounceFromClash(ref Arrow arrow, int direction, ArrowTuning settings)
    {
        arrow.Vx = direction * (settings.ArrowTinkBounceSpeed * Scale / 60);
        arrow.Vy = -(settings.ArrowTinkHopSpeed * Scale / 60);
        BeginDeflection(ref arrow, 2);
    }

}
