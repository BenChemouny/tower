using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    public enum ChakramMode { Held, Flying, Exhausted }
    public struct Chakram
    {
        public ChakramMode Mode;
        public int X, Y, Vx, Vy, Controller, Energy, Cleared, IgnoreActor;
        public int LaunchTick, AimX, AimY, BounceTick;
        public int AimStart { readonly get; internal set; }
        public readonly ProjectileKind Kind => ProjectileKind.Chakram;
    }

    // Old recordings used the aim word as a bitmask in flight. Reproduce those
    // snapshot bytes only for playback. The renderer always uses Controller.
    private void LegacyChakramContact(ref Chakram ring, int player)
    {
        if (Tuning.LegacyReflections) ring.Controller = player;
        if (Tuning.LegacyChakramQuarters && player >= 0) ring.AimStart |= 1 << player;
    }

    private int ChakramEnergy => Tuning.Chakram.Ricochets;
    public int ChakramRadius => Tuning.Chakram.CollisionRadiusPixels;
    private readonly int chakramSpeed;
    private readonly (int QuarterTurns, int SlopeMillionths) chakramSpin;
    public bool ChakramOnly(int id) => UsesChakram(id) && !Tuning.LegacyHaloBow;
    private readonly Chakram[] chakrams = new Chakram[PlayerCapacity];
    public ReadOnlySpan<Chakram> Chakrams => chakrams;
    public bool UsesChakram(int id) => (uint)id < PlayerCount && actors[id].PatrolX == 2;
    public int WeaponMask
    {
        get
        {
            int mask = PeltastMask;
            for (int i = 0; i < PlayerCount; i++)
                if (UsesChakram(i)) mask |= 16 << i;
            return mask;
        }
    }

    private void ThrowChakram(int id, Actor actor)
    {
        if (chakrams[id].Mode != ChakramMode.Held) return;
        ref var ring = ref chakrams[id];
        ring = new Chakram
        {
            Mode = ChakramMode.Flying,
            Controller = id,
            Energy = ChakramEnergy,
            IgnoreActor = -1,
            X = actor.X,
            Y = Wrap(actor.Y - ArrowOriginHeight(id, actor) * Scale, Height * Scale),
            LaunchTick = ActionTick,
            BounceTick = ActionTick,
            AimX = actor.AimX,
            AimY = actor.AimY
        };
        if (Tuning.LegacyChakramQuarters) ring.AimStart = 1 << id;
        SetChakramVelocity(ref ring, actor.AimX * Scale, actor.AimY * Scale);
        counters.Shots++;
        Sounds |= WorldSound.Bow;
    }

    private void SetChakramVelocity(ref Chakram ring, int dx, int dy)
    {
        long length = Math.Max(1, IntegerSquareRoot((long)dx * dx + (long)dy * dy));
        ring.Vx = (int)(dx * (long)chakramSpeed / length);
        ring.Vy = (int)(dy * (long)chakramSpeed / length);
    }

    private void BounceChakram(ref Chakram ring, int dx, int dy, bool applySpin = true)
    {
        // A small clockwise bias on a natural reflection. An arrow explicitly picks the new heading.
        if (applySpin)
        {
            (dx, dy) = chakramSpin.QuarterTurns switch
            {
                1 => (-dy, dx), 2 => (-dx, -dy), 3 => (dy, -dx), _ => (dx, dy)
            };
            int slope = chakramSpin.SlopeMillionths;
            (dx, dy) = (dx - (int)((long)dy * slope / 1_000_000), dy + (int)((long)dx * slope / 1_000_000));
        }
        SetChakramVelocity(ref ring, dx, dy);
        ring.BounceTick = ActionTick;
        Sounds |= WorldSound.ChakramRicochet;
        impacts.Add(new WorldImpact(ImpactKind.ChakramRicochet, ring.X, ring.Y, ring.Vx, ring.Vy,
            spinBefore: ring.Energy, spinCapacity: ChakramEnergy));
        if (--ring.Energy == 0)
        {
            ring.Mode = ChakramMode.Exhausted;
            ring.Vx /= 3;
            ring.Vy /= 3;
        }
    }

    private static bool ProjectilesNear(int ax, int ay, int bx, int by, int pixels)
    {
        long x = Difference(ax, bx, Width), y = Difference(ay, by, Height);
        return x * x + y * y <= (long)pixels * pixels * Scale * Scale;
    }

    private bool SpearChakramContact(ref Chakram ring, in Arrow spear, int oldRingX, int oldRingY, int oldTipX, int oldTipY)
    {
        // Both projectiles substep independently. Only charge the entry into contact,
        // even if the spear travels alongside the reflected ring for several ticks.
        int radius = ChakramRadius + 1;
        if (ring.Mode != ChakramMode.Flying || !ProjectilesNear(ring.X, ring.Y, spear.X, spear.Y, radius) ||
            ProjectilesNear(oldRingX, oldRingY, oldTipX, oldTipY, radius)) return false;
        int dx = Difference(oldRingX, oldTipX, Width), dy = Difference(oldRingY, oldTipY, Height);
        if ((long)(ring.Vx - spear.Vx) * dx + (long)(ring.Vy - spear.Vy) * dy <= 0) return false;
        LegacyChakramContact(ref ring, spear.Owner);
        BounceChakram(ref ring, -ring.Vx, -ring.Vy);
        counters.Tinks++;
        return true;
    }

    private bool ChakramArrowContact(ref Chakram ring, int slot)
    {
        ref var arrow = ref arrows[slot];
        if (ring.Mode != ChakramMode.Flying || (arrow.Vx == 0 && arrow.Vy == 0) ||
            !ProjectilesNear(ring.X, ring.Y, arrow.X, arrow.Y, ChakramRadius + 1) ||
            !Tuning.LegacyProjectileInteractions && !CanInterceptProjectile(slot)) return false;
        LegacyChakramContact(ref ring, arrow.Owner < PlayerCount ? arrow.Owner : -1);
        BounceChakram(ref ring, arrow.Vx, arrow.Vy, false);
        counters.Tinks++;
        BounceFromClash(ref arrow, -Math.Sign(arrow.Vx), ProjectileTuning(arrow));
        return true;
    }

    // As with resting arrows, zero means free and positive slots are one-based.
    private struct ChakramSupport
    {
        public int Slot, OffsetX, OffsetY;
    }

    private readonly ChakramSupport[] chakramSupports = new ChakramSupport[PlayerCapacity];

    private void RestChakram(int owner, int index, ref Chakram ring)
    {
        var tile = tiles[index];
        // Keep the bottom probe just outside the solid, including across a seam.
        int offsetY = -ChakramRadius * Scale - 1;
        ring.Y = Wrap(tile.Y + offsetY, Height * Scale);
        ring.Vx = ring.Vy = 0;
        chakramSupports[owner] = new ChakramSupport
        {
            Slot = index + 1, OffsetX = Difference(tile.X, ring.X, Width), OffsetY = offsetY
        };
    }

    // Tiles move before projectiles. Catch a descending ring if the top surface
    // sweeps through its bottom between projectile steps.
    private void LiftExhaustedChakrams(int index, int previousY)
    {
        if (Tuning.LegacyFreeChakrams) return;
        var tile = tiles[index];
        for (int owner = 0; owner < PlayerCount; owner++)
        {
            ref var ring = ref chakrams[owner];
            if (ring.Mode != ChakramMode.Exhausted || ring.Vy < 0 || chakramSupports[owner].Slot != 0) continue;
            int bottom = ring.Y + ChakramRadius * Scale;
            int gap = Difference(bottom, previousY, Height);
            if (gap >= 0 && gap <= previousY - tile.Y && ArrowInTile(index, ring.X, tile.Y))
                RestChakram(owner, index, ref ring);
        }
    }

    private void StepChakrams()
    {
        for (int owner = 0; owner < PlayerCount; owner++)
        {
            ref var ring = ref chakrams[owner];
            if (ring.Mode == ChakramMode.Held) continue;
            if (ring.Mode == ChakramMode.Exhausted)
            {
                ref var support = ref chakramSupports[owner];
                if (support.Slot != 0)
                {
                    var tile = tiles[support.Slot - 1];
                    ring.X = Wrap(tile.X + support.OffsetX, Width * Scale);
                    ring.Y = Wrap(tile.Y + support.OffsetY, Height * Scale);
                    if (tile.Mode != 3)
                    {
                        ChakramActorContact(owner, ref ring, ring.X, ring.Y);
                        continue;
                    }
                    support = default;
                }
                ring.Vy = Math.Min(3 * Scale, ring.Vy + 36);
            }
            int steps = 1 + Math.Max(Math.Abs(ring.Vx), Math.Abs(ring.Vy)) / Scale;
            for (int sub = 0; sub < steps; sub++)
            {
                int x = Wrap(ring.X + Slice(ring.Vx, sub, steps), Width * Scale);
                int y = Wrap(ring.Y + Slice(ring.Vy, sub, steps), Height * Scale);
                int side = x != ring.X ? ChakramTerrain(x, ring.Y, ring.Y, Math.Sign(ring.Vx), 0) : -1;
                bool blockX = side >= 0;
                int surface = y != ring.Y ? ChakramTerrain(ring.X, y, ring.Y, 0, Math.Sign(ring.Vy)) : -1;
                bool blockY = surface >= 0;
                int corner = -1;
                if (!blockX && !blockY && x != ring.X && y != ring.Y)
                {
                    corner = ChakramTerrain(x, y, ring.Y, Math.Sign(ring.Vx), Math.Sign(ring.Vy));
                    blockY = corner >= 0;
                }
                int startX = ring.X, startY = ring.Y;
                if (!blockX) ring.X = x;
                if (!blockY) ring.Y = y;
                if (!Tuning.LegacyProjectileInteractions && ring.Mode == ChakramMode.Flying)
                {
                    TriggerCrushersFromProjectile(ring.X, ring.Y);
                    BreakBulletsNear(ring.X, ring.Y, ChakramRadius);
                    // One bounce can involve both axes. Charge each distinct block only once.
                    if (blockX) HitBreakable(side);
                    if (blockY && surface != side) HitBreakable(surface);
                    if (corner >= 0) HitBreakable(corner);
                }
                if (blockX || blockY)
                {
                    if (ring.Mode == ChakramMode.Flying)
                        BounceChakram(ref ring, blockX ? -ring.Vx : ring.Vx, blockY ? -ring.Vy : ring.Vy);
                    else if (!Tuning.LegacyFreeChakrams && surface > 0 && ring.Vy > 0 &&
                        Difference(ring.Y + ChakramRadius * Scale, tiles[surface - 1].Y, Height) >= 0 &&
                        ArrowInTile(surface - 1, ring.X, tiles[surface - 1].Y))
                        RestChakram(owner, surface - 1, ref ring);
                    else
                    {
                        if (blockX || blockY && ring.Vy > 0) ring.Vx = 0;
                        if (blockY) ring.Vy = 0;
                    }
                }
                if (ChakramActorContact(owner, ref ring, startX, startY) || blockX || blockY) break;
                if (ring.Mode != ChakramMode.Flying) continue;
                bool redirected = false;
                for (int i = 0; i < arrows.Length; i++)
                {
                    ref var arrow = ref arrows[i];
                    if (arrow.Mode != 1 || arrow.Ricochet != 0) continue;
                    redirected = IsSpear(arrow)
                        ? !Tuning.LegacySpearPassThrough && CanInterceptProjectile(i) &&
                          SpearChakramContact(ref ring, arrow, startX, startY, arrow.X, arrow.Y)
                        : ChakramArrowContact(ref ring, i);
                    if (redirected) break;
                }
                if (redirected) break;
                for (int other = owner + 1; other < PlayerCount; other++)
                {
                    ref var second = ref chakrams[other];
                    if (second.Mode != ChakramMode.Flying ||
                        !ProjectilesNear(ring.X, ring.Y, second.X, second.Y, 2 * ChakramRadius)) continue;
                    int nx = Difference(ring.X, second.X, Width), ny = Difference(ring.Y, second.Y, Height);
                    if ((long)(ring.Vx - second.Vx) * nx + (long)(ring.Vy - second.Vy) * ny <= 0) continue;
                    BounceChakram(ref ring, -nx, -ny);
                    BounceChakram(ref second, nx, ny);
                    counters.Tinks++;
                    redirected = true;
                    break;
                }
                if (redirected) break;
            }
        }
    }

    private int ChakramTerrain(int x, int y, int oldY, int nx, int ny)
    {
        int radius = ChakramRadius * Scale;
        return FindArrowTerrain(Wrap(x + nx * radius, Width * Scale), Wrap(y + ny * radius, Height * Scale),
            Wrap(oldY + ny * radius, Height * Scale), blocksOnGlass: true);
    }

    private bool ChakramActorContact(int owner, ref Chakram ring, int startX, int startY)
    {
        bool overlapsOwner = IsTangible(owner) && ArrowZoneContains(owner, ring.X, ring.Y, ChakramRadius);
        if (!overlapsOwner) ring.Cleared = 1;
        if (overlapsOwner && ring.Cleared != 0 && (ring.Mode == ChakramMode.Exhausted || ring.Controller == owner))
        {
            ReportImpact(ImpactKind.Catch, owner, ring.X, ring.Y, ring.Vx, ring.Vy);
            counters.Catches++;
            Sounds |= WorldSound.Catch;
            chakramSupports[owner] = default;
            ring = new Chakram { Energy = ChakramEnergy, Controller = owner };
            return true;
        }
        if (ring.Mode != ChakramMode.Flying) return false;
        for (int id = 0; id < actors.Length; id++)
        {
            if (!IsTangible(id) || id == owner && ring.Cleared == 0) continue;
            bool guarding = GuardIntercepts(id, ring.X, ring.Y, ring.Vx, ring.Vy, blocksOnGlass: true);
            if (!guarding && !ArrowZoneContains(id, ring.X, ring.Y, ChakramRadius))
            {
                if (ring.IgnoreActor == id) ring.IgnoreActor = -1;
                continue;
            }
            if (id == ring.IgnoreActor || id == ring.Controller ||
                id < PlayerCount && ring.Controller >= 0 && !Arena.PvP && id != owner && !guarding) continue;
            var contact = new Arrow { Vx = ring.Vx, Vy = ring.Vy, X = ring.X, Y = ring.Y };
            int previousX = Wrap(ring.X - ring.Vx, Width * Scale), previousY = Wrap(ring.Y - ring.Vy, Height * Scale);
            bool armor = actors[id].Kind == ArenaPieceKind.ArmorArcher && HitsBackShield(id, contact, previousX, previousY, -ChakramRadius);
            bool eye = actors[id].Kind == ArenaPieceKind.BellEye;
            bool weak = eye && (Tuning.LegacySingleColorChakram
                ? BellEyeWeakHit(id, contact, previousX, previousY)
                : BellEyeWeakHit(id, contact, startX, startY, ChakramRadius));
            if (guarding || armor || eye && !weak || actors[id].Shield > 0)
            {
                if (guarding && TryPerfectBlock(id, ring.X, ring.Y))
                {
                    ring.Controller = id;
                    LegacyChakramContact(ref ring, id);
                    ring.IgnoreActor = id;
                    ring.BounceTick = ActionTick;
                    (ring.Vx, ring.Vy) = BlockVelocity(id, chakramSpeed);
                    if (Tuning.Peltast.PerfectBlock.RestoreChakramEnergy) ring.Energy = ChakramEnergy;
                    return true;
                }
                if (guarding) ReportImpact(ImpactKind.PeltastBlock, id, ring.X, ring.Y, ring.Vx, ring.Vy);
                if (!guarding && !armor) Hurt(id, ring.Vx, ring.Vy, ring.Controller, weak);
                LegacyChakramContact(ref ring, id < PlayerCount ? id : -1);
            }
            else if (ActionTick >= actors[id].ProtectedUntil)
            {
                Hurt(id, ring.Vx, ring.Vy, ring.Controller, weak);
                if (weak) Sounds |= WorldSound.BellEyeWeakHit;
            }
            ring.IgnoreActor = id;
            BounceChakram(ref ring, -ring.Vx, -ring.Vy);
            return true;
        }
        return false;
    }
}
