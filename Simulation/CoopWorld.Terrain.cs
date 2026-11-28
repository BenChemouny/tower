using System;

namespace Tower;

public sealed partial class CoopWorld
{
    public enum CrusherPhase { Idle, Warning, Slamming, Holding, Returning, Resetting }

    private void TouchFallingPlatform(int id, Actor actor, int nextY)
    {
        for (int i = 0; i < Arena.Dynamic.Length; i++)
        {
            ref Tile tile = ref Tiles[i];
            if (Arena.Dynamic[i].Kind == ArenaPieceKind.Falling && tile.Mode == 0 &&
                actor.Y <= tile.Y && nextY > tile.Y &&
                OverlapsTileWidth(actor.X, tile.X, BodyWidth(id) * Scale / 2, TileWidth(i) * Scale))
            {
                tile.Mode = 1;
                tile.Timer = 24;
            }
        }
    }

    private void ResetTile(int index)
    {
        var home = Arena.Dynamic[index].StartBounds;
        Tiles[index] = new Tile { X = home.X * Scale, Y = home.Y * Scale };
    }

    private void StepTiles()
    {
        for (int i = 0; i < Arena.Dynamic.Length; i++)
        {
            var definition = Arena.Dynamic[i];
            if (ArenaDefinition.IsMoving(definition.Kind))
                MovePlatform(i, MovingPlatformDestination(definition), definition.Kind == ArenaPieceKind.MovingX);
        }

        for (int i = 0; i < Arena.Dynamic.Length; i++)
        {
            var definition = Arena.Dynamic[i];
            ref Tile tile = ref Tiles[i];
            if (definition.Kind == ArenaPieceKind.Crusher)
            {
                StepCrusher(i, definition);
                continue;
            }
            if (definition.Kind != ArenaPieceKind.Falling)
                continue;
            if (tile.Mode == 1 && --tile.Timer == 0)
            {
                tile.Mode = 2;
                Stats.FallenTiles++;
            }
            if (tile.Mode != 2)
                continue;
            tile.Vy = Math.Min(900, tile.Vy + 38);
            var (travel, hitTile) = PlatformTravel(i, tile.Vy, down: true);
            MovePlatform(i, tile.Y + travel, false, falling: true);
            if (hitTile || tile.Y >= Height * Scale)
            {
                tile.Mode = 3;
                tile.Timer = 0;
                if (hitTile)
                {
                    Stats.BrokenTiles++;
                    Sounds |= WorldSound.Break;
                }
            }
        }
    }

    (int X, int Y)? IMovementWorld.GroundVelocity(int x, int y, int width)
    {
        int halfWidth = width * Scale / 2;
        for (int i = 0; i < Arena.Dynamic.Length; i++)
        {
            var definition = Arena.Dynamic[i];
            var tile = Tiles[i];
            if (definition.Kind != ArenaPieceKind.Crusher && !ArenaDefinition.IsMoving(definition.Kind) ||
                !OnPlatformTop(x, y, halfWidth, tile, TileWidth(i) * Scale))
                continue;

            if (definition.Kind == ArenaPieceKind.Crusher)
                return (0, tile.Crusher == CrusherPhase.Returning ? -CrusherReturnTravel(i, definition) : 0);
            int destination = MovingPlatformDestination(definition);
            return definition.Kind == ArenaPieceKind.MovingX
                ? (destination - tile.X, 0)
                : (0, destination - tile.Y);
        }
        return default;
    }

    private int CrusherReturnTravel(int index, ArenaPiece definition)
    {
        int remaining = Tiles[index].Y - definition.Bounds.Y * Scale;
        int speed = SpeedPerTick(Tuning.Tiles.Crusher.ReturnSpeedPixelsPerSecond);
        return PlatformTravel(index, Math.Min(speed, remaining), down: false).Travel;
    }

    private int FindMovingLedge(int id, int direction, int lipY, int searchDistance)
    {
        var actor = Actors[id];
        int probe = direction * Tuning.Player.LedgeSideProbePixels * Scale;
        for (int i = 0; i < Arena.Dynamic.Length; i++)
        {
            var tile = Tiles[i];
            var kind = Arena.Dynamic[i].Kind;
            if ((ArenaDefinition.IsMoving(kind) || kind == ArenaPieceKind.Crusher) && tile.Y <= lipY &&
                lipY - tile.Y <= searchDistance && TouchesPlatformSide(i, tile, actor, BodyWidth(id), ActorHeight, probe))
                return i;
        }
        return -1;
    }

    private int MovingPlatformDestination(ArenaPiece definition)
    {
        int offset = PingPong(ActionTick, definition.Travel);
        if (definition.Flipped)
            offset = definition.Travel - offset;
        int origin = definition.Kind == ArenaPieceKind.MovingX ? definition.Bounds.X : definition.Bounds.Y;
        return (origin + offset) * Scale;
    }

    private static int PingPong(int tick, int range)
    {
        int step = tick % (range * 4);
        return Math.Min(step, range * 4 - step) / 2;
    }

    private (int Travel, bool HitTile) PlatformTravel(int index, int travel, bool down)
    {
        var tile = Tiles[index];
        int left = tile.X;
        int right = left + TileWidth(index) * Scale;
        int bottom = tile.Y + TileHeight(index) * Scale;
        bool hitTile = false;

        void CheckSurface(int x, int y, int width, int height)
        {
            if (left >= x + width || right <= x || (down ? tile.Y >= y + height : bottom <= y))
                return;
            int distance = Math.Max(0, down ? y - bottom : tile.Y - y - height);
            if (distance <= travel)
            {
                travel = distance;
                hitTile = true;
            }
        }

        foreach (var surface in Arena.Solids)
            CheckSurface(surface.X * Scale, surface.Y * Scale, surface.Width * Scale, surface.Height * Scale);
        foreach (var surface in Arena.MoonGlass)
            CheckSurface(surface.X * Scale, surface.Y * Scale, surface.Width * Scale, surface.Height * Scale);
        if (down)
            foreach (var surface in Arena.OneWays)
                CheckSurface(surface.X * Scale, surface.Y * Scale, surface.Width * Scale, surface.Height * Scale);
        for (int i = 0; i < Arena.Dynamic.Length; i++)
            if (i != index && Tiles[i].Mode <= 2)
                CheckSurface(Tiles[i].X, Tiles[i].Y, TileWidth(i) * Scale, TileHeight(i) * Scale);
        return (travel, hitTile);
    }

    private void StepCrusher(int index, ArenaPiece definition)
    {
        ref var tile = ref Tiles[index];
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
                var (fall, hit) = PlatformTravel(index, Math.Min(SpeedPerTick(tuning.SlamSpeedPixelsPerSecond), limit - tile.Y), down: true);
                MovePlatform(index, tile.Y + fall, horizontal: false, falling: true);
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
        int bottom = TileHeight(index) * Scale + Tiles[index].Y;
        var (travel, _) = PlatformTravel(index, definition.Travel * Scale, down: true);
        return new ArenaRect(definition.Bounds.X, bottom / Scale, definition.Bounds.Width, travel / Scale);
    }

    private bool CrusherBodyInLane(int index)
    {
        var lane = CrusherLane(index);
        if (lane.Height == 0)
            return false;
        for (int id = 0; id < Actors.Length; id++)
        {
            var actor = Actors[id];
            if (IsTangible(id) && actor.Y > lane.Top * Scale &&
                actor.Y - BodyHeight(id, actor) * Scale < lane.Bottom * Scale &&
                OverlapsTileWidth(actor.X, Tiles[index].X, BodyWidth(id) * Scale / 2, TileWidth(index) * Scale))
                return true;
        }
        return false;
    }

    private void TriggerCrushersFromArrow(int x, int y)
    {
        foreach (int i in Arena.Crushers)
        {
            var definition = Arena.Dynamic[i];
            var bounds = definition.Bounds;
            if (definition.Trigger != CrusherTrigger.Bodies &&
                Tiles[i].Crusher == CrusherPhase.Idle && x >= bounds.Left * Scale && x < bounds.Right * Scale &&
                y >= bounds.Bottom * Scale && y < (bounds.Bottom + definition.Travel) * Scale &&
                InRect(x, y, CrusherLane(i)))
                StartCrusherWarning(i);
        }
    }

    private void StartCrusherWarning(int index)
    {
        ref var tile = ref Tiles[index];
        tile.Timer = Tuning.Tiles.Crusher.WarningTicks;
        tile.Crusher = tile.Timer == 0 ? CrusherPhase.Slamming : CrusherPhase.Warning;
        tile.HitMask = 0;
        if (tile.Crusher == CrusherPhase.Warning)
            Sounds |= WorldSound.CrusherWarning;
    }

    private void MovePlatform(int index, int destination, bool horizontal, bool falling = false)
    {
        ref var tile = ref Tiles[index];
        var kind = Arena.Dynamic[index].Kind;
        ref int coordinate = ref (horizontal ? ref tile.X : ref tile.Y);
        while (coordinate != destination)
        {
            Tile previous = tile;
            int delta = Math.Clamp(destination - coordinate, -Scale, Scale);
            coordinate += delta;

            for (int id = 0; id < Actors.Length; id++)
            {
                ref var actor = ref Actors[id];
                if (!IsTangible(id))
                    continue;
                int height = BodyHeight(id, actor), width = BodyWidth(id);
                int halfWidth = width * Scale / 2;
                int tileWidth = TileWidth(index) * Scale;
                int tileHeight = TileHeight(index) * Scale;
                int oldBottom = previous.Y + tileHeight;
                bool riding = !falling && actor.Vy >= 0 &&
                    OnPlatformTop(actor.X, actor.Y, halfWidth, previous, tileWidth);
                int clingDirection = actor.Ledge != 0 ? actor.Ledge : actor.WallSlideDir;
                bool carriesSideContacts = ArenaDefinition.IsMoving(kind) ||
                    kind == ArenaPieceKind.Crusher && (!falling || actor.Ledge != 0);
                bool clinging = carriesSideContacts && clingDirection != 0 &&
                    TouchesPlatformSide(index, previous, actor, width, height, clingDirection * Scale);

                // The hop is simulated relative to its ledge. Apply the tile's actual
                // displacement each tick, including pauses and direction reversals.
                bool ledgeHop = actor.LedgeJumpSupport == index + 1;
                if ((riding || clinging || ledgeHop) && !TryPushActor(id, delta, horizontal, index, height, width) && ledgeHop)
                    actor.LedgeJumpSupport = 0;

                if (!TileOverlapsBody(index, actor.X, actor.Y, height, halfWidth) ||
                    (falling && actor.Y - height * Scale < oldBottom))
                    continue;

                int push;
                if (horizontal)
                {
                    int relativeX = Difference(tile.X, actor.X, Width);
                    push = delta > 0 ? tileWidth + halfWidth - relativeX : -halfWidth - relativeX;
                }
                else
                    push = delta > 0 ? tile.Y + tileHeight + height * Scale - actor.Y : tile.Y - actor.Y;

                if (!TryPushActor(id, push, horizontal, index, height, width))
                {
                    Stats.Hits++;
                    Stats.Crushed++;
                    Kill(id, horizontal ? delta : 0, horizontal ? 0 : delta);
                }
                else if (falling && (tile.HitMask & (1 << id)) == 0)
                {
                    tile.HitMask |= 1 << id;
                    Hurt(id);
                }
            }
        }
    }

    private bool TouchesPlatformSide(int index, Tile tile, Actor actor, int width, int height, int probe) =>
        actor.Y > tile.Y && actor.Y - height * Scale < tile.Y + TileHeight(index) * Scale &&
        OverlapsTileWidth(actor.X + probe, tile.X, width * Scale / 2, TileWidth(index) * Scale);

    // A solid can carry or displace an actor. A blocked displacement is a crush
    // only when the actor still overlaps the moving solid.
    private bool TryPushActor(int id, int amount, bool horizontal, int sourceTile, int height, int width)
    {
        ref var actor = ref Actors[id];
        while (amount != 0)
        {
            int step = Math.Clamp(amount, -Scale, Scale);
            int x = horizontal ? actor.X + step : actor.X;
            int y = horizontal ? actor.Y : actor.Y + step;
            if (MovementWorld.BlocksActor(actor.Y, x, y, false, height, width, sourceTile) || BodyAt(id, x, y))
                return false;

            if (x < 0 || x >= Width * Scale || y < 0 || y >= Height * Scale)
                Stats.Wraps++;
            actor.X = Wrap(x, Width * Scale);
            actor.Y = Wrap(y, Height * Scale);
            amount -= step;
        }
        return true;
    }

    private static bool OnPlatformTop(int x, int y, int halfWidth, Tile tile, int tileWidth) =>
        y <= tile.Y && y >= tile.Y - Scale && OverlapsTileWidth(x, tile.X, halfWidth, tileWidth);

    private static bool OverlapsTileWidth(int x, int tileX, int halfWidth, int tileWidth) =>
        Math.Abs(Difference(tileX + tileWidth / 2, x, Width)) < tileWidth / 2 + halfWidth;

    private bool TileOverlapsBody(int index, int x, int y, int height, int halfWidth)
    {
        var tile = Tiles[index];
        return y > tile.Y && y - height * Scale < tile.Y + TileHeight(index) * Scale &&
            OverlapsTileWidth(x, tile.X, halfWidth, TileWidth(index) * Scale);
    }

    private bool ArrowInTile(int index, int x, int y)
    {
        var tile = Tiles[index];
        int localX = Wrap(x - tile.X, Width * Scale);
        return localX < TileWidth(index) * Scale && y >= tile.Y && y < tile.Y + TileHeight(index) * Scale;
    }
}
