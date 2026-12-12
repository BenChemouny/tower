using System.Runtime.InteropServices;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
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
}
