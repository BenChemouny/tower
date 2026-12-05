using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private int MaxArrowAge => Math.Max(Tuning.Arrows.ArrowBurstTicks + 1, Tuning.Arrows.ShooterGraceTicks);
    private int ArrowFallLimit => Tuning.Arrows.ArrowTerminalSpeed * Scale / 60;

    private void StepArrows(bool seeking)
    {
        for (int i = 0; i < arrows.Length; i++)
        {
            ref Arrow a = ref arrows[i];
            if (a.Mode == 0 || ActionTick < a.ImpactHoldUntil)
                continue;
            if (a.Mode == 3)
            {
                if (ActionTick >= a.PendingUntil)
                    ResolveArrowHit(ref a, a.PendingTarget);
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
                    TryPickUpArrow(ref a);
                continue;
            }

            if (a.PickupDelay > 0)
                a.PickupDelay--;
            if (a.Ricochet != 0)
            {
                bool bellEyeArmor = a.Ricochet == 4;
                int drag = bellEyeArmor ? BellEyeArmorDragPercent : Tuning.Arrows.ArrowBounceHorizontalDragPercent;
                int gravity = bellEyeArmor ? ArrowGravityStep * 3 / 2 : ArrowGravityStep;
                a.Vx = a.Vx * (100 - drag) / 100;
                a.Vy = Math.Min(ArrowFallLimit, a.Vy + gravity);
                if (a.Harmless > 0 && a.Vy > 0)
                    a.Harmless = Math.Max(0, a.Harmless - a.Vy);
                continue;
            }

            a.Age = Math.Min(MaxArrowAge, a.Age + 1);
            if (a.Age > Tuning.Arrows.ArrowBurstTicks)
            {
                if (a.SeekTarget > 0)
                    a.SeekTarget = 0;
                a.Vy = Math.Min(ArrowFallLimit, a.Vy + ArrowGravityStep);
            }
            else if (a.Age > 1 || Tuning.ExpandedArrowContact)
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
                    if (supportTile != 0 && Arena.Dynamic[supportTile - 1].Kind == ArenaPieceKind.BreakableBlock &&
                        ++tiles[supportTile - 1].BreakHits == 3)
                    {
                        int index = supportTile - 1;
                        ref var tile = ref tiles[index];
                        tile.Mode = 3;
                        counters.BrokenTiles++;
                        Sounds |= WorldSound.Break;
                        impacts.Add(new WorldImpact(ImpactKind.BreakableShatter,
                            tile.X + TileWidth(index) * Scale / 2, tile.Y + TileHeight(index) * Scale / 2, 0, -Scale));
                        DropArrow(ref a);
                    }
                    else
                    {
                        a.Mode = 2;
                        Sounds |= WorldSound.Terrain;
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
                if (arrows[i].Mode == 1 && ActionTick >= arrows[i].ImpactHoldUntil)
                    ArrowContact(ref arrows[i], previousTips[i].X, previousTips[i].Y);
        }
    }

    private bool TrySkimTerrain(ref Arrow arrow, int x, int y)
    {
        int skim = Tuning.Arrows.ArrowTerrainSkimPercent;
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
            TriggerCrushersFromArrow(x, y);
        if (Math.Abs(x - arrow.X) > Width * Scale / 2 || Math.Abs(y - arrow.Y) > Height * Scale / 2)
        {
            arrow.Wrapped = 1;
            counters.Wraps++;
        }
        arrow.X = x;
        arrow.Y = y;
        if (!IsArrowOwner(arrow, arrow.Owner) || !ActorContains(arrow.Owner, x, y))
            arrow.Cleared = 1;
    }

    private void DropArrow(ref Arrow arrow)
    {
        arrow.Mode = 1;
        arrow.Vx = arrow.Vy = 0;
        arrow.Age = MaxArrowAge;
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
        for (int i = 0; i < Arena.Dynamic.Length; i++)
            if (tiles[i].Mode != 3 && ArrowInTile(i, x, y))
                return i + 1;
        return -1;
    }

    private int ArrowGravityStep => (Tuning.Arrows.ArrowGravity * Scale + 1800) / 3600;
    private int LethalArrowSpeed => (Tuning.Arrows.ArrowLethalSpeed * Scale + 59) / 60;
    private int ShieldBounceSpeed => Tuning.Arrows.ArrowShieldBounceSpeed * Scale / 60;

    private void Tink()
    {
        for (int i = 0; i < arrows.Length; i++)
        {
            ref Arrow a = ref arrows[i];
            if (a.Mode != 1 || ActionTick < a.ImpactHoldUntil || a.Cleared == 0 || IsRecoverable(a))
                continue;
            for (int j = i + 1; j < arrows.Length; j++)
            {
                ref Arrow b = ref arrows[j];
                if (b.Mode != 1 || ActionTick < b.ImpactHoldUntil || b.Cleared == 0 || IsRecoverable(b) || (a.Owner == b.Owner && a.OwnerGeneration == b.OwnerGeneration) ||
                    (long)a.Vx * b.Vx + (long)a.Vy * b.Vy >= 0)
                    continue;
                int dx = Difference(a.X, b.X, Width);
                int dy = Difference(a.Y, b.Y, Height);
                int radius = Tuning.Arrows.ArrowTinkRadiusPixels * Scale;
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
                int speed = Tuning.Arrows.ArrowTinkBounceSpeed * Scale / 60;
                a.Vx = -separation * speed;
                b.Vx = separation * speed;
                a.Vy = b.Vy = -Tuning.Arrows.ArrowTinkHopSpeed * Scale / 60;
                BeginDeflection(ref a, 2);
                BeginDeflection(ref b, 2);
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
}
