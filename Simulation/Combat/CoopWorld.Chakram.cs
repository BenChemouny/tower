using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    // Old recordings used the aim word as a bitmask in flight. Reproduce those
    // snapshot bytes only for playback.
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
    public bool UsesChakram(int id) => (uint)id < PlayerCount && actors[id].PatrolX == 2;
    // Each inventory row contains one recovery slot per player. Row zero keeps the original slot IDs.
    private int ConfiguredRingSlots => PlayerCapacity * Tuning.Chakram.InventoryCapacity;
    internal static int ChakramOwner(int slot) => slot % PlayerCapacity;
    internal int ChakramThrower(int slot) => chakramThrowers[slot] == 0 ? ChakramOwner(slot) : chakramThrowers[slot] - 1;

    public int HeldChakrams(int id)
    {
        if (!UsesChakram(id)) return 0;
        int count = 0;
        for (int slot = id; slot < ConfiguredRingSlots; slot += PlayerCapacity)
            if (chakrams[slot].Mode == ChakramMode.Held) count++;
        return count;
    }

    internal int AimedChakram(int id)
    {
        // A returning ring can fill a lower slot during wind-up. Keep the original aim clock.
        int aimed = -1;
        for (int slot = id; slot < ConfiguredRingSlots; slot += PlayerCapacity)
            if (chakrams[slot].Mode == ChakramMode.Held &&
                (aimed < 0 || chakrams[slot].AimStart > chakrams[aimed].AimStart))
                aimed = slot;
        return aimed;
    }

    private int RecoverySlot(int id, int incoming)
    {
        if (ChakramOwner(incoming) == id) return incoming;
        // A foreign catch exchanges recovery rights with the first deployed ring in slot order.
        for (int slot = id; slot < ConfiguredRingSlots; slot += PlayerCapacity)
            if (chakrams[slot].Mode != ChakramMode.Held) return slot;
        return -1;
    }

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

    private bool TryThrowChakram(int id, int dx, int dy)
    {
        int slot = AimedChakram(id);
        if (slot < 0) return false;
        ref readonly var actor = ref actors[id];
        ref var ring = ref chakrams[slot];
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
            AimX = dx,
            AimY = dy
        };
        if (Tuning.LegacyChakramQuarters) ring.AimStart = 1 << id;
        SetChakramVelocity(ref ring, dx * Scale, dy * Scale, chakramSpeed);
        counters.Shots++;
        Sounds |= WorldSound.ChakramRelease;
        ReportImpact(ImpactKind.ChakramRelease, id, ring.X, ring.Y, ring.Vx, ring.Vy);
        return true;
    }

    private static void SetChakramVelocity(ref Chakram ring, int dx, int dy, int speed)
    {
        long length = Math.Max(1, IntegerSquareRoot((long)dx * dx + (long)dy * dy));
        ring.Vx = (int)(dx * (long)speed / length);
        ring.Vy = (int)(dy * (long)speed / length);
    }

    private void BounceChakram(ref Chakram ring, int dx, int dy, bool applySpin = true, bool keepSpeed = false,
        int surfaceX = 0, int surfaceY = 0, RingContact contact = RingContact.Ricochet)
    {
        int speed = keepSpeed ? (int)IntegerSquareRoot((long)ring.Vx * ring.Vx + (long)ring.Vy * ring.Vy) : chakramSpeed;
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
        SetChakramVelocity(ref ring, dx, dy, speed);
        // A point-blank bounce counts as a return even before leaving the thrower.
        if (!Tuning.LegacyChakramImmunity) ring.Cleared = 1;
        ring.BounceTick = ActionTick;
        Sounds |= WorldSound.ChakramRicochet;
        impacts.Add(new WorldImpact(ImpactKind.ChakramRicochet, ring.X, ring.Y, ring.Vx, ring.Vy,
            source: ring.Controller, spinBefore: ring.Energy, spinCapacity: ChakramEnergy,
            surfaceX: surfaceX, surfaceY: surfaceY, ringContact: contact));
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

    private void RestChakram(int slot, int index, ref Chakram ring)
    {
        var tile = tiles[index];
        // Keep the bottom probe just outside the solid, including across a seam.
        int offsetY = -ChakramRadius * Scale - 1;
        ring.Y = Wrap(tile.Y + offsetY, Height * Scale);
        ring.Vx = ring.Vy = 0;
        chakramSupports[slot] = new ChakramSupport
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
        for (int slot = 0; slot < ConfiguredRingSlots; slot++)
        {
            ref var ring = ref chakrams[slot];
            if (ring.Mode != ChakramMode.Exhausted || ring.Vy < 0 || chakramSupports[slot].Slot != 0) continue;
            int bottom = ring.Y + ChakramRadius * Scale;
            int gap = Difference(bottom, previousY, Height);
            if (gap >= 0 && gap <= previousY - tile.Y && ArrowInTile(index, ring.X, tile.Y))
                RestChakram(slot, index, ref ring);
        }
    }

    private void StepChakrams()
    {
        // A catch can move a ring to another slot mid-tick. Visit each physical ring
        // once, in its original order, including for ring-versus-ring checks.
        Span<int> order = stackalloc int[PlayerCount * Tuning.Chakram.InventoryCapacity];
        for (int i = 0; i < order.Length; i++)
            order[i] = i / PlayerCount * PlayerCapacity + i % PlayerCount;
        for (int index = 0; index < order.Length; index++)
        {
            int slot = order[index];
            ref var ring = ref chakrams[slot];
            if (ring.Mode is ChakramMode.Held or ChakramMode.Stored) continue;
            // Players move first. A fast thrower can overlap the departing ring again
            // before its next substep. Require separation after player movement.
            if (!Tuning.LegacyNoChakramDashShots && ring.Cleared == 0)
                CheckChakramClearance(ref ring, ChakramThrower(slot));
            if (ring.Mode == ChakramMode.Exhausted)
            {
                ref var support = ref chakramSupports[slot];
                if (support.Slot != 0)
                {
                    var tile = tiles[support.Slot - 1];
                    ring.X = Wrap(tile.X + support.OffsetX, Width * Scale);
                    ring.Y = Wrap(tile.Y + support.OffsetY, Height * Scale);
                    if (tile.Mode != 3)
                    {
                        ChakramActorContact(order, slot, ref ring, ring.X, ring.Y);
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
                        BounceChakram(ref ring, blockX ? -ring.Vx : ring.Vx, blockY ? -ring.Vy : ring.Vy,
                            surfaceX: blockX ? Math.Sign(ring.Vx) : 0, surfaceY: blockX ? 0 : Math.Sign(ring.Vy));
                    else if (!Tuning.LegacyFreeChakrams && surface > 0 && ring.Vy > 0 &&
                        Difference(ring.Y + ChakramRadius * Scale, tiles[surface - 1].Y, Height) >= 0 &&
                        ArrowInTile(surface - 1, ring.X, tiles[surface - 1].Y))
                        RestChakram(slot, surface - 1, ref ring);
                    else
                    {
                        if (blockX || blockY && ring.Vy > 0) ring.Vx = 0;
                        if (blockY) ring.Vy = 0;
                    }
                }
                if (ChakramActorContact(order, slot, ref ring, startX, startY) || blockX || blockY) break;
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
                for (int other = index + 1; other < order.Length; other++)
                {
                    ref var second = ref chakrams[order[other]];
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

    private void ClearSeparatedChakramContacts(ref Chakram ring)
    {
        // Clear each overlap independently before a new impact can end the substep.
        int mask = ring.ContactMask;
        for (int id = 0; mask != 0 && id < actors.Length; id++)
        {
            if ((mask & (1 << id)) == 0) continue;
            if (IsTangible(id) && (ArrowZoneContains(id, ring.X, ring.Y, ChakramRadius) ||
                GuardIntercepts(id, ring.X, ring.Y, ring.Vx, ring.Vy, blocksOnGlass: true)))
                continue;
            mask &= ~(1 << id);
        }
        ring.ContactMask = mask;
    }

    private void CatchChakram(Span<int> order, int incoming, int destination)
    {
        int catcher = ChakramOwner(destination);
        var caught = chakrams[incoming];
        ReportImpact(ImpactKind.Catch, catcher, caught.X, caught.Y, caught.Vx, caught.Vy);
        counters.Catches++;
        Sounds |= WorldSound.Catch;
        if (incoming != destination)
        {
            TransferRingLink(incoming, destination);
            int thrower = ChakramThrower(destination);
            chakramThrowers[incoming] = thrower == ChakramOwner(incoming) ? 0 : thrower + 1;
            chakrams[incoming] = chakrams[destination];
            chakramSupports[incoming] = chakramSupports[destination];
            int first = order.IndexOf(incoming), second = order.IndexOf(destination);
            (order[first], order[second]) = (destination, incoming);
        }
        links[ArrowCapacity + destination] = default;
        chakramThrowers[destination] = 0;
        chakramSupports[destination] = default;
        chakrams[destination] = new Chakram { Energy = ChakramEnergy, Controller = catcher };
    }

    private void CheckChakramClearance(ref Chakram ring, int thrower)
    {
        if (!IsTangible(thrower) || !ArrowZoneContains(thrower, ring.X, ring.Y, ChakramRadius))
            ring.Cleared = 1;
    }

    private bool ChakramActorContact(Span<int> order, int slot, ref Chakram ring, int startX, int startY)
    {
        int owner = ChakramOwner(slot);
        bool legacy = Tuning.LegacyChakramImmunity;
        bool dangerous = ring.Mode == ChakramMode.Flying;
        if (legacy && !Tuning.LegacyProjectileSafety)
            dangerous |= AtLethalSpeed(ring.Vx, ring.Vy, Tuning.Arrows.ArrowLethalSpeed);
        int thrower = ChakramThrower(slot);
        if (Tuning.LegacyNoChakramDashShots && ring.Cleared == 0)
            CheckChakramClearance(ref ring, thrower);
        bool collectible = legacy ? ring.Cleared != 0 && (!dangerous || ring.Controller == owner) : !dangerous;
        if (collectible && IsTangible(owner) && ArrowZoneContains(owner, ring.X, ring.Y, ChakramRadius))
        {
            CatchChakram(order, slot, slot);
            return true;
        }
        if (!dangerous) return false;
        if (!Tuning.LegacyDashContacts && ring.ContactMask != 0)
            ClearSeparatedChakramContacts(ref ring);
        for (int id = 0; id < actors.Length; id++)
        {
            if (!Tuning.LegacyDashContacts && (ring.ContactMask & (1 << id)) != 0) continue;
            if (!IsTangible(id))
            {
                if (Tuning.LegacyDashContacts && !legacy && ring.IgnoreActor == id) ring.IgnoreActor = -1;
                continue;
            }
            if (actors[id].Kind == ArenaPieceKind.Collector && ring.Controller >= PlayerCapacity) continue;
            if (id == thrower && ring.Cleared == 0 && (!legacy || Tuning.LegacyProjectileSafety)) continue;
            bool guarding = GuardIntercepts(id, ring.X, ring.Y, ring.Vx, ring.Vy, blocksOnGlass: true);
            if (!guarding && !ArrowZoneContains(id, ring.X, ring.Y, ChakramRadius))
            {
                if (Tuning.LegacyDashContacts && ring.IgnoreActor == id) ring.IgnoreActor = -1;
                continue;
            }
            if (Tuning.LegacyDashContacts && id == ring.IgnoreActor) continue;
            if (legacy && (id == ring.Controller ||
                id < PlayerCount && ring.Controller >= 0 && !Arena.PvP && id != owner && !guarding)) continue;
            if (Tuning.LegacyDashContacts)
                ring.IgnoreActor = id;
            else
            {
                // A Perfect Block transfers safety along with hit credit. Ordinary
                // redirects and recovery-slot swaps leave the controller unchanged.
                bool safe = !Tuning.LegacyChakramSelfHits && id == ring.Controller;
                bool dashing = actors[id].Dash > 0;
                int destination = (safe || dashing) && !Tuning.LegacyChakramDeflectOnly && UsesChakram(id)
                    ? RecoverySlot(id, slot) : -1;
                if (destination >= 0)
                {
                    CatchChakram(order, slot, destination);
                    return true;
                }
                if (safe && !dashing && !guarding) continue;
                ring.ContactMask |= 1 << id;
                if (dashing)
                {
                    BounceChakram(ref ring, -ring.Vx, -ring.Vy, keepSpeed: true, contact: RingContact.DashDeflection);
                    return true;
                }
            }
            var contact = new Arrow { Vx = ring.Vx, Vy = ring.Vy, X = ring.X, Y = ring.Y };
            int previousX = Wrap(ring.X - ring.Vx, Width * Scale), previousY = Wrap(ring.Y - ring.Vy, Height * Scale);
            bool armor = actors[id].Kind == ArenaPieceKind.ArmorArcher && HitsBackShield(id, contact, previousX, previousY, -ChakramRadius);
            bool eye = actors[id].Kind == ArenaPieceKind.BellEye;
            bool weak = eye && (Tuning.LegacySingleColorChakram
                ? BellEyeWeakHit(id, contact, previousX, previousY)
                : BellEyeWeakHit(id, contact, startX, startY, ChakramRadius));
            bool shieldContact = guarding || actors[id].Shield > 0;
            var response = ResolveComponent(id, new Strike(ArrowCapacity + slot, ProjectileKind.Chakram,
                ring.X, ring.Y, ring.Vx, ring.Vy, ring.Controller));
            if (response == ComponentResponse.Capture) return true;
            if (response == ComponentResponse.Damage && actors[id].Kind == ArenaPieceKind.Collector && SnapshotVersion >= 74)
            {
                // Exhausted rings belong to the recovery slot even after a teammate's Perfect Block.
                (ring.Vx, ring.Vy) = LanternReturn(ArrowCapacity + slot, owner, ring.X, ring.Y, 110);
                ring.Mode = ChakramMode.Exhausted;
                ring.Energy = 0;
                ring.BounceTick = ActionTick;
                return true;
            }
            if (response != ComponentResponse.Ignore)
            {
                if (response != ComponentResponse.Damage)
                {
                    Sounds |= WorldSound.Shield;
                    ReportImpact(ImpactKind.Shield, id, ring.X, ring.Y, ring.Vx, ring.Vy);
                }
            }
            else if (shieldContact || armor || eye && !weak)
            {
                if (guarding && TryPerfectBlock(id, ring.X, ring.Y))
                {
                    ring.Controller = id;
                    int launch = links[ArrowCapacity + slot].Launcher - 1;
                    if (launch >= PlayerCapacity && ArrowZoneContains(launch, ring.X, ring.Y, ChakramRadius))
                        ring.ContactMask |= 1 << launch;
                    if (!legacy) ring.Cleared = 1;
                    LegacyChakramContact(ref ring, id);
                    ring.BounceTick = ActionTick;
                    (ring.Vx, ring.Vy) = BlockVelocity(id, chakramSpeed);
                    if (Tuning.Peltast.PerfectBlock.RestoreChakramEnergy)
                    {
                        ring.Mode = ChakramMode.Flying;
                        ring.Energy = ChakramEnergy;
                    }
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
            if (ring.Mode == ChakramMode.Flying)
                BounceChakram(ref ring, -ring.Vx, -ring.Vy,
                    contact: shieldContact ? RingContact.Shield : RingContact.Ricochet);
            else
                ring.Vx = ring.Vy = 0; // No bounces left. Gravity resumes next tick.
            return true;
        }
        return false;
    }
}
