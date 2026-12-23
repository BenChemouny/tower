using System.Runtime.InteropServices;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    // Each instance field contributes a 32-bit word to the wire format.
    // Preserve field order within records and the numeric values of enums.
    public enum ProjectileKind { Unspecified, Arrow, Spear, Chakram, Bullet }

    [StructLayout(LayoutKind.Sequential)]
    public struct Arrow
    {
        // 0 = free, 1 = flying, 2 = resting, 3 = pending hit, 4 = stored.
        public int Mode, Owner, X, Y, Vx, Vy, Age, Cleared, Wrapped, Harmless, Rest, PendingTarget, PendingUntil, Ricochet, PickupDelay;
        public int DeflectUntil, HitMask, SeekTarget, OwnerGeneration;
        public int ImpactHoldUntil;
        // One-based tile slot. Zero means the arrow has no moving support.
        public int SupportTile, SupportOffsetX, SupportOffsetY;
        public ProjectileKind Kind;
        public int OriginalOwner;
        public readonly bool Ejected => Ricochet is SafeReturn or CoreReturn;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Tile
    {
        public int X, Y, Mode, Timer, Vy, HitMask;
        public CrusherPhase Crusher;

        // Breakable blocks use the same snapshot slot that falling blocks use for their countdown.
        public int BreakHits
        {
            get => Timer;
            set => Timer = value;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Counters
    {
        public int Tick, Hits, Shots, EnemyShots, BrokenTiles, FallenTiles, Wraps, Respawns;
        public int Stomps, Catches, Tinks, Pickups, Crushed, Spawned, Wave, WaveIntroUntil, SlowTicks;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Bullet
    {
        public int X, Y, Vx, Vy, Born, Expires;
        public int OriginalOwner, Owner, LaunchSpeed;
        // Actor bits track boss hits across the volley. The next bit protects only the launch overlap.
        public int ContactMask;
        internal const int AtMuzzle = 1 << ActorCount;
        public readonly ProjectileKind Kind => ProjectileKind.Bullet;
        public readonly bool Reflected => LaunchSpeed > 0 && (uint)Owner < PlayerCapacity;
    }

    public enum CrusherPhase { Idle, Warning, Slamming, Holding, Returning, Resetting }

    public enum CorpsePhase { None, Attached, Falling, Resting }

    [StructLayout(LayoutKind.Sequential)]
    public struct Corpse
    {
        public CorpsePhase Phase;
        public ArenaPieceKind Kind;
        public int Target, Facing, X, Y, Vx, Vy, OffsetX, OffsetY, Born;
    }

    public enum ChakramMode { Held, Flying, Exhausted, Stored }

    [StructLayout(LayoutKind.Sequential)]
    public struct Chakram
    {
        public ChakramMode Mode;
        public int X, Y, Vx, Vy, Controller, Energy, Cleared, IgnoreActor;
        public int LaunchTick, AimX, AimY, BounceTick;
        private int aimStart;

        // v51 uses the old single-actor word for all continuous contacts.
        // Keep -1 as the empty value for old recordings and fixtures.
        internal int ContactMask
        {
            readonly get => IgnoreActor < 0 ? 0 : IgnoreActor;
            set => IgnoreActor = value == 0 ? -1 : value;
        }

        public int AimStart { readonly get => aimStart; internal set => aimStart = value; }
        public readonly ProjectileKind Kind => ProjectileKind.Chakram;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuardTiming
    {
        public int Until, ReadyAt;
    }

    // As with resting arrows, zero means free and positive slots are one-based.
    [StructLayout(LayoutKind.Sequential)]
    private struct ChakramSupport
    {
        public int Slot, OffsetX, OffsetY;
    }
}
