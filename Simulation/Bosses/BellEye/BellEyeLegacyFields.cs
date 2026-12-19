using System.Runtime.InteropServices;

namespace Tower.Simulation;

[StructLayout(LayoutKind.Sequential)]
public struct BellEyeLock
{
    public int AttackTick, Target, TargetDx, TargetDy, PreviousMuzzleX, PreviousMuzzleY;
}

public sealed partial class CoopWorld
{
    // Older snapshots and low-level collision fixtures have no encounter.
    // Translate at the boundary so both versions run the same decision code.
    private bool StepBellEyeAttack(int id)
    {
        ref var state = ref bosses[id - PlayerCapacity];
        if (state.Stage != EncounterStage.Inactive)
            return StepClassicVolley(id, ref state.Classic);
        ref var actor = ref actors[id];
        var legacy = new BellEyeLock
        {
            AttackTick = actor.FlyerAttackTick, Target = actor.FlyerTarget,
            TargetDx = actor.BellEyeTargetDx, TargetDy = actor.BellEyeTargetDy,
            PreviousMuzzleX = actor.BellEyePreviousMuzzleX, PreviousMuzzleY = actor.BellEyePreviousMuzzleY
        };
        bool result = StepClassicVolley(id, ref legacy);
        actor.FlyerAttackTick = legacy.AttackTick;
        actor.FlyerTarget = legacy.Target;
        actor.BellEyeTargetDx = legacy.TargetDx;
        actor.BellEyeTargetDy = legacy.TargetDy;
        actor.BellEyePreviousMuzzleX = legacy.PreviousMuzzleX;
        actor.BellEyePreviousMuzzleY = legacy.PreviousMuzzleY;
        return result;
    }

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
