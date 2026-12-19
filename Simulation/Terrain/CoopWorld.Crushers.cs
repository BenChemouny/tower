using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private (int Travel, bool HitTile) CrusherSlamTravel(int index, ArenaPiece definition)
    {
        int remaining = (definition.Bounds.Y + definition.Travel) * Scale - tiles[index].Y;
        int speed = SpeedPerTick(Tuning.Tiles.Crusher.SlamSpeedPixelsPerSecond);
        return PlatformTravel(index, Math.Min(speed, remaining), down: true);
    }

    private int CrusherReturnTravel(int index, ArenaPiece definition)
    {
        int remaining = tiles[index].Y - definition.Bounds.Y * Scale;
        int speed = SpeedPerTick(Tuning.Tiles.Crusher.ReturnSpeedPixelsPerSecond);
        return PlatformTravel(index, Math.Min(speed, remaining), down: false).Travel;
    }

    private void StepCrusher(int index, ArenaPiece definition)
    {
        ref var tile = ref tiles[index];
        int home = definition.Bounds.Y * Scale;
        var tuning = Tuning.Tiles.Crusher;
        switch (tile.Crusher)
        {
            case CrusherPhase.Idle:
                if (definition.Trigger != CrusherTrigger.Arrows && CrusherBodyInLane(index))
                    StartCrusherWarning(index);
                break;
            case CrusherPhase.Warning:
                if (--tile.Timer != 0)
                    break;
                tile.Crusher = CrusherPhase.Slamming;
                goto case CrusherPhase.Slamming;
            case CrusherPhase.Slamming:
                int limit = home + definition.Travel * Scale;
                var (fall, hit) = CrusherSlamTravel(index, definition);
                MovePlatform(index, tile.Y + fall, horizontal: false, falling: Tuning.LegacyCrushers);
                if (hit || tile.Y == limit)
                {
                    tile.Crusher = CrusherPhase.Holding;
                    tile.Timer = tuning.HoldTicks;
                    Sounds |= hit ? WorldSound.CrusherImpact : WorldSound.CrusherTravelStop;
                    impacts.Add(new WorldImpact(hit ? ImpactKind.CrusherImpact : ImpactKind.CrusherTravelStop,
                        tile.X + definition.Bounds.Width * Scale / 2, tile.Y + definition.Bounds.Height * Scale,
                        0, fall, widthPixels: definition.Bounds.Width));
                }
                break;
            case CrusherPhase.Holding:
                if (--tile.Timer == 0)
                    tile.Crusher = CrusherPhase.Returning;
                break;
            case CrusherPhase.Returning:
                int rise = CrusherReturnTravel(index, definition);
                MovePlatform(index, tile.Y - rise, horizontal: false);
                if (tile.Y == home)
                {
                    tile.Crusher = CrusherPhase.Resetting;
                    tile.Timer = tuning.ResetTicks;
                }
                break;
            case CrusherPhase.Resetting:
                if (--tile.Timer == 0)
                    tile.Crusher = CrusherPhase.Idle;
                break;
        }
    }

    public ArenaRect CrusherLane(int index)
    {
        var definition = Arena.Dynamic[index];
        int bottom = TileHeight(index) * Scale + tiles[index].Y;
        var (travel, _) = PlatformTravel(index, definition.Travel * Scale, down: true);
        return new ArenaRect(definition.Bounds.X, bottom / Scale, definition.Bounds.Width, travel / Scale);
    }

    private bool CrusherBodyInLane(int index)
    {
        var lane = CrusherLane(index);
        if (lane.Height == 0)
            return false;
        for (int id = 0; id < actors.Length; id++)
        {
            var actor = actors[id];
            if (IsTangible(id) && actor.Kind is not (ArenaPieceKind.Colossus or ArenaPieceKind.Collector) && actor.Y > lane.Top * Scale &&
                actor.Y - BodyHeight(id, actor) * Scale < lane.Bottom * Scale &&
                OverlapsTileWidth(actor.X, tiles[index].X, BodyWidth(id) * Scale / 2, TileWidth(index) * Scale))
                return true;
        }
        return false;
    }

    private void TriggerCrushersFromProjectile(int x, int y)
    {
        foreach (int i in Arena.Crushers)
        {
            var definition = Arena.Dynamic[i];
            var bounds = definition.Bounds;
            if (definition.Trigger != CrusherTrigger.Bodies &&
                tiles[i].Crusher == CrusherPhase.Idle && x >= bounds.Left * Scale && x < bounds.Right * Scale &&
                y >= bounds.Bottom * Scale && y < (bounds.Bottom + definition.Travel) * Scale &&
                InRect(x, y, CrusherLane(i)))
                StartCrusherWarning(i);
        }
    }

    private void StartCrusherWarning(int index)
    {
        ref var tile = ref tiles[index];
        tile.Timer = Tuning.Tiles.Crusher.WarningTicks;
        tile.Crusher = tile.Timer == 0 ? CrusherPhase.Slamming : CrusherPhase.Warning;
        tile.HitMask = 0;
        if (tile.Crusher == CrusherPhase.Warning)
            Sounds |= WorldSound.CrusherWarning;
    }
}
