using System;
using System.Runtime.InteropServices;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    public const int ArrowCapacity = 80;
    [StructLayout(LayoutKind.Sequential)]
    public struct Actor
    {
        public int X, Y, Vx, Vy, Previous, Facing, AimX, AimY, Aiming;
        public int Ammo, Shield, Dash, Cooldown, JumpHold, Coyote, JumpBuffer, Respawn, CatchStop;
        public int DashStarted, Slide, Boost, JumpSpeed, LastPad, Wings, WingUsed;
        public int Health, StaggerUntil, Generation, SpawnWave, SpawnStart, SpawnUntil;
        // For BellEye this tick holds the windup start, cooldown deadline, or defeat tick.
        public int FlyerAttackTick, FlyerTarget;
        public ArenaPieceKind Kind;
        public int CatchVx, CatchVy, MiracleTick, Ledge, Duck;
        // The low 16 bits are the v42 input mask. The upper bits hold player action state.
        private int pressedAndShot;
        public int WallForce, PatrolX, PatrolY, ProtectedUntil;
        public int LiftVx, LiftVy, LiftTicks;
        public int DodgeDirX, DodgeDirY, WallRetainedVx, WallRetentionTicks;
        public int DodgeBuffer;
        public int WallSlideTicks, WallSlideDir;
        public int LedgeGraceTicks, LedgeGraceDir, LedgeJumpDir;
        public int LedgeJumpSupport; // One-based dynamic tile slot while hopping onto a moving ledge.

        // PatrolX belongs to AI actors. Player slots use the same v42 snapshot word for the loadout.
        internal bool Peltast { readonly get => PatrolX == 1; set => PatrolX = value ? 1 : 0; }

        public int Pressed
        {
            readonly get => pressedAndShot & ushort.MaxValue;
            set => pressedAndShot = (pressedAndShot & ~ushort.MaxValue) | (value & ushort.MaxValue);
        }
        internal int BufferedShotDirection
        {
            readonly get => (pressedAndShot >> 16) & 15;
            set => pressedAndShot = (pressedAndShot & ~(15 << 16)) | (value << 16);
        }
        internal int BufferedShotTicks
        {
            readonly get => (pressedAndShot >> 20) & 7;
            set => pressedAndShot = (pressedAndShot & ~(7 << 20)) | (value << 20);
        }
        internal int FollowupShotTicks
        {
            readonly get => (pressedAndShot >> 23) & 7;
            set => pressedAndShot = (pressedAndShot & ~(7 << 23)) | (value << 23);
        }
        internal CoopInput DashAimButtons
        {
            readonly get => (CoopInput)(pressedAndShot >> 21) & ShootButtons;
            set => pressedAndShot = (pressedAndShot & ~((int)ShootButtons << 21)) | ((int)value << 21);
        }
        // A recent downward-diagonal tap cancel can jump with Down still held.
        internal bool SlideTapJump
        {
            readonly get => (pressedAndShot & (1 << 27)) != 0;
            set => pressedAndShot = value ? pressedAndShot | (1 << 27) : pressedAndShot & ~(1 << 27);
        }
        public int WallJumpCancelTicks
        {
            readonly get => (int)((uint)pressedAndShot >> 29);
            internal set => pressedAndShot = (pressedAndShot & ~(7 << 29)) | (value << 29);
        }

        // BellEye reuses these player-only slots to track the target's wrap route.
        internal int BellEyeTargetDx { readonly get => CatchVx; set => CatchVx = value; }
        internal int BellEyeTargetDy { readonly get => CatchVy; set => CatchVy = value; }
        internal int BellEyePreviousMuzzleX { readonly get => DodgeDirX; set => DodgeDirX = value; }
        internal int BellEyePreviousMuzzleY { readonly get => DodgeDirY; set => DodgeDirY = value; }
        // Zero means no recovery. Store the start tick plus one in a player-only slot.
        internal int BellEyeRecoveryStart { readonly get => LedgeGraceTicks; set => LedgeGraceTicks = value; }
    }
    public enum ProjectileKind { Unspecified, Arrow, Spear, Chakram, Bullet }

    [StructLayout(LayoutKind.Sequential)]
    public struct Arrow
    {
        // 0 = free, 1 = flying, 2 = resting, 3 = pending hit.
        public int Mode, Owner, X, Y, Vx, Vy, Age, Cleared, Wrapped, Harmless, Rest, PendingTarget, PendingUntil, Ricochet, PickupDelay;
        public int DeflectUntil, HitMask, SeekTarget, OwnerGeneration;
        public int ImpactHoldUntil;
        // One-based tile slot. Zero means the arrow has no moving support.
        public int SupportTile, SupportOffsetX, SupportOffsetY;
        public ProjectileKind Kind;
        public int OriginalOwner;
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
        public int OriginalOwner, Owner, LaunchSpeed, VolleyBossHits;
        public readonly ProjectileKind Kind => ProjectileKind.Bullet;
        public readonly bool Reflected => LaunchSpeed > 0 && (uint)Owner < PlayerCapacity;
    }

    public enum CrusherPhase { Idle, Warning, Slamming, Holding, Returning, Resetting }

    private readonly Actor[] actors = new Actor[ActorCount];
    private readonly Arrow[] arrows = new Arrow[ArrowCapacity];
    private readonly Tile[] tiles = new Tile[DynamicTileCount];
    private readonly Bullet[] bullets = new Bullet[BulletCapacity];
    private Counters counters;
    public ReadOnlySpan<Actor> Actors => actors;
    public ReadOnlySpan<Arrow> Arrows => arrows;
    public ReadOnlySpan<Tile> Tiles => tiles;
    public ReadOnlySpan<Bullet> Bullets => bullets;
    public Counters Stats => counters;

    // Headless fixtures seed states that would otherwise need long input sequences.
    internal Actor[] FixtureActors => actors;
    internal Chakram[] FixtureChakrams => chakrams;
    internal Arrow[] FixtureArrows => arrows;
    internal Tile[] FixtureTiles => tiles;
    internal Bullet[] FixtureBullets => bullets;
    internal ref Counters FixtureStats => ref counters;

    private readonly int[] previousSpawnInputs = new int[PlayerCapacity];
    private readonly int[] introInputs = new int[PlayerCapacity];
    private const int PickupWords = (ArenaDefinition.PieceCapacity + 31) / 32;
    private readonly int[] collectedPickups = new int[PickupWords];
}
