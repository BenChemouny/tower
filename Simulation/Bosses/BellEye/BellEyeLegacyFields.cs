using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    public partial struct Actor
    {
        // BellEye reuses these player-only slots to track the target's wrap route.
        internal int BellEyeTargetDx { readonly get => CatchVx; set => CatchVx = value; }
        internal int BellEyeTargetDy { readonly get => CatchVy; set => CatchVy = value; }
        internal int BellEyePreviousMuzzleX { readonly get => DodgeDirX; set => DodgeDirX = value; }
        internal int BellEyePreviousMuzzleY { readonly get => DodgeDirY; set => DodgeDirY = value; }
        // Zero means no recovery. Store the start tick plus one in a player-only slot.
        internal int BellEyeRecoveryStart { readonly get => LedgeGraceTicks; set => LedgeGraceTicks = value; }
    }
}
