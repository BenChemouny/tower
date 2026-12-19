using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    // Derived scratch, rebuilt before any ground queries on every action tick.
    // Decisions after this point can only change the next tick's plan.
    private readonly record struct HandPlan(int Owner, int Dx, int Dy, bool Blocked);
    private readonly HandPlan[] handPlans = new HandPlan[DynamicTileCount + PartCapacity];

    public ArenaRect HandLane(int index)
    {
        var tile = tiles[index];
        int limit = index >= DynamicTileCount
            ? (Tuning.Boss.Colossus.FloorY - TileHeight(index)) * Scale
            : (Arena.Dynamic[index].Bounds.Y + Arena.Dynamic[index].Travel) * Scale;
        var (travel, _) = PlatformTravel(index, Math.Max(0, limit - tile.Y), down: true);
        return new ArenaRect(tile.X / Scale, tile.Y / Scale + TileHeight(index), TileWidth(index), travel / Scale);
    }

    private void ReleasePlatform(int slot)
    {
        if (slot == 0 || tiles[slot - 1].Mode != 0) return;
        tiles[slot - 1].Mode = 1;
        tiles[slot - 1].Timer = 1;
    }

    private void BeginHand(ref BossState boss, BossStep step, int duration)
    {
        ref var tile = ref tiles[boss.HandSlot - 1];
        boss.Hand.Begin(step, ActionTick, duration);
        boss.OriginX = tile.X;
        boss.OriginY = tile.Y;
        if (step == BossStep.Track)
        {
            boss.HandTarget = ChooseBossTarget(boss.ActorSlot, boss.HandTarget, hand: true);
            boss.HandX = tile.X;
            TrackHand(ref boss);
        }
        if (step == BossStep.Warning) Sounds |= WorldSound.CrusherWarning;
        if (step == BossStep.Slam) tile.HitMask = 0;
    }

    private void TrackHand(ref BossState boss)
    {
        if (boss.HandTarget == 0 || !IsTangible(boss.HandTarget - 1)) return;
        int width = TileWidth(boss.HandSlot - 1) * Scale;
        boss.HandX = Math.Clamp(actors[boss.HandTarget - 1].X - width / 2, 0, Width * Scale - width);
    }

    private void PlanBossTerrain()
    {
        Array.Clear(handPlans);
        var settings = Tuning.Boss.Hand;
        foreach (ref readonly var boss in bosses.AsSpan())
        {
            if (boss.HandSlot == 0 || boss.Stage is not (EncounterStage.Active or EncounterStage.Transition
                or EncounterStage.Finishing)) continue;
            int index = boss.HandSlot - 1;
            var piece = Arena.Dynamic[index];
            var tile = tiles[index];
            var channel = boss.Hand;
            int age = channel.Age(ActionTick);
            int x = tile.X, y = tile.Y;
            int top = piece.Bounds.Y * Scale;
            switch (channel.Step)
            {
                case BossStep.Raise:
                    y = new FixedTween(channel.Duration, settings.RiseCurve).Sample(boss.OriginY, top, age);
                    break;
                case BossStep.Track:
                    x = Approach(tile.X, boss.HandX, settings.TrackSpeed * Scale);
                    break;
                case BossStep.Slam:
                    y = new FixedTween(channel.Duration, settings.SlamCurve).Sample(boss.OriginY, top + piece.Travel * Scale, age);
                    break;
                case BossStep.Return:
                    x = new FixedTween(channel.Duration, settings.ReturnCurve).Sample(boss.OriginX, piece.Bounds.X * Scale, age);
                    break;
            }
            x = Math.Clamp(x, 0, (Width - piece.Bounds.Width) * Scale);
            y = Math.Clamp(y, top, top + piece.Travel * Scale);
            int dx = HorizontalTravel(index, x - tile.X);
            int dy = y - tile.Y;
            bool blocked = false;
            if (dy != 0)
            {
                var (travel, hit) = PlatformTravel(index, Math.Abs(dy), dy > 0, planningHands: true);
                dy = Math.Sign(dy) * travel;
                blocked = hit;
            }
            handPlans[index] = new HandPlan(boss.ActorSlot, dx, dy, blocked);
        }
        PlanParts();
    }

    // Plan in actor order. Reserve the full sweep of earlier hands so two
    // components cannot take the same gap, regardless of terrain slot order.
    private (int X, int Y, int Width, int Height) HandObstacle(int index)
    {
        var tile = tiles[index];
        var plan = handPlans[index];
        return (tile.X + Math.Min(0, plan.Dx), tile.Y + Math.Min(0, plan.Dy),
            TileWidth(index) * Scale + Math.Abs(plan.Dx), TileHeight(index) * Scale + Math.Abs(plan.Dy));
    }

    private int HorizontalTravel(int index, int dx)
    {
        if (dx == 0) return 0;
        var tile = tiles[index];
        int right = tile.X + TileWidth(index) * Scale;
        int bottom = tile.Y + TileHeight(index) * Scale;
        void Limit(int x, int y, int w, int h)
        {
            if (y >= bottom || y + h <= tile.Y) return;
            if (dx > 0 && x >= right) dx = Math.Min(dx, x - right);
            if (dx < 0 && x + w <= tile.X) dx = Math.Max(dx, x + w - tile.X);
        }
        foreach (var r in Arena.Solids) Limit(r.X * Scale, r.Y * Scale, r.Width * Scale, r.Height * Scale);
        foreach (var r in Arena.Glass) Limit(r.X * Scale, r.Y * Scale, r.Width * Scale, r.Height * Scale);
        for (int i = 0; i < SurfaceCount; i++)
        {
            if (i == index || tiles[i].Mode > 2) continue;
            var obstacle = HandObstacle(i);
            Limit(obstacle.X, obstacle.Y, obstacle.Width, obstacle.Height);
        }
        return dx;
    }

    private void ApplyHandPlan(int index)
    {
        var plan = handPlans[index];
        if (plan.Owner == 0) return;
        ref var boss = ref bosses[plan.Owner - PlayerCapacity];
        ref var tile = ref tiles[index];
        var settings = Tuning.Boss.Hand;
        var step = boss.Hand.Step;
        if (plan.Dx != 0) MovePlatform(index, tile.X + plan.Dx, horizontal: true);
        if (plan.Dy != 0) MovePlatform(index, tile.Y + plan.Dy, horizontal: false,
            striking: step == BossStep.Slam && settings.Dangerous);

        if (step == BossStep.Track) TrackHand(ref boss);
        if (!boss.Hand.Finished(ActionTick) && !plan.Blocked) return;
        switch (step)
        {
            case BossStep.Raise: BeginHand(ref boss, BossStep.Track, settings.Track); break;
            case BossStep.Track: BeginHand(ref boss, BossStep.Warning, settings.Warning); break;
            case BossStep.Warning: BeginHand(ref boss, BossStep.Slam, settings.Slam); break;
            case BossStep.Slam:
                Sounds |= WorldSound.CrusherImpact;
                impacts.Add(new WorldImpact(ImpactKind.CrusherImpact, tile.X + TileWidth(index) * Scale / 2,
                    tile.Y + TileHeight(index) * Scale, 0, plan.Dy, widthPixels: TileWidth(index)));
                BeginHand(ref boss, BossStep.Rest, settings.Rest);
                break;
            case BossStep.Rest: BeginHand(ref boss, BossStep.Return, settings.Return); break;
            case BossStep.Return: BeginHand(ref boss, BossStep.Raise, settings.Raise); break;
        }
    }
}
