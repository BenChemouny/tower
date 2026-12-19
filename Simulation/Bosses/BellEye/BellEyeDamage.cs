using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    public const int BellEyeWeakWidth = 16;
    public const int BellEyeWeakBevelPixels = 2;
    private const int BellEyeArmorReboundPercent = 40, BellEyeArmorHopPixelsPerSecond = 55;
    private const int BellEyeArmorMinReboundPixelsPerSecond = 72, BellEyeArmorDragPercent = 3;
    private const int BellEyeArmorHoldTicks = 1, BellEyeWeakHitHoldTicks = 2;

    public enum BellEyeRecoveryPhase { Exposed, Closing, Armored, Opening }

    private (BellEyeRecoveryPhase Phase, int Age) LegacyBellEyeRecovery(Actor actor)
    {
        if (!Tuning.BellEyeArmorCycle || actor.Kind != ArenaPieceKind.BellEye ||
            actor.Respawn != 0 || actor.BellEyeRecoveryStart == 0)
            return (BellEyeRecoveryPhase.Exposed, 0);

        var tuning = Tuning.Enemies.BellEye;
        int age = ActionTick - (actor.BellEyeRecoveryStart - 1);
        return ShellPhase(age, tuning.EyeClosingTicks, tuning.EyeClosedTicks, tuning.EyeOpeningTicks);
    }

    private static (BellEyeRecoveryPhase Phase, int Age) ShellPhase(int age, int closing, int armored, int opening)
    {
        if (age < closing)
            return (BellEyeRecoveryPhase.Closing, age);
        age -= closing;
        if (age < armored)
            return (BellEyeRecoveryPhase.Armored, age);
        age -= armored;
        return age < opening
            ? (BellEyeRecoveryPhase.Opening, age)
            : (BellEyeRecoveryPhase.Exposed, 0);
    }

    public int BellEyeDefeatAge(Actor actor)
    {
        int age = ActionTick - actor.FlyerAttackTick;
        return actor.Kind == ArenaPieceKind.BellEye && actor.Respawn != 0 && actor.FlyerAttackTick > 0 &&
            age >= 0 && age < BellEyeDefeatTicks ? age : -1;
    }

    private bool BellEyeWeakHit(int target, Arrow arrow, int previousX, int previousY, int? radius = null)
    {
        var actor = actors[target];
        if (!BossVulnerable(target))
            return false;
        if (bosses[target - PlayerCapacity].OpenCore) return true;
        int eyeX = actor.X + BellWeakOffset(target);
        int leadingEdge = (radius ?? (Tuning.ExpandedArrowContact ? 1 : 0)) * Scale;
        int fromBottom = Difference(actor.Y, previousY, Height) - leadingEdge;
        int below = Difference(actor.Y, arrow.Y, Height) - leadingEdge;
        if (arrow.Vy >= 0 || fromBottom < -BellEyeWeakBevelPixels * Scale || below >= 0)
            return false;

        int halfWidth = (WeakWidth(target) / 2 + (arrow.Vx == 0 ? 0 : BellEyeWeakBevelPixels)) * Scale;
        if (fromBottom < 0)
            return below >= -BellEyeWeakBevelPixels * Scale &&
                Math.Abs(Difference(eyeX, arrow.X, Width)) <= halfWidth;

        int dx = Difference(eyeX, previousX, Width);
        int stepX = Difference(previousX, arrow.X, Width);
        // Compare the swept crossing before rounding. Diagonal shots get a
        // small bevel on either edge of the underside, never on the side wall.
        int distance = fromBottom - below;
        long atEntry = (long)dx * distance + (long)stepX * fromBottom;
        return Math.Abs(atEntry) <= (long)halfWidth * distance;
    }

    private void RecoverBellEye(int id, ref Actor a, ref BossState boss)
    {
        var tuning = Tuning.Enemies.BellEye;
        a.StaggerUntil = ActionTick + tuning.StaggerTicks + 1;
        if (Tuning.BellEyeArmorCycle)
        {
            bool legacy = boss.Stage == EncounterStage.Inactive;
            ref int start = ref (legacy ? ref a.LedgeGraceTicks : ref boss.RecoveryStart);
            ref int target = ref (legacy ? ref a.FlyerTarget : ref boss.Classic.Target);
            ref int attackTick = ref (legacy ? ref a.FlyerAttackTick : ref boss.Classic.AttackTick);
            if (BossRecovery(id).Phase == BellEyeRecoveryPhase.Exposed)
                start = ActionTick + 1;
            int reopened = start - 1 + tuning.EyeClosingTicks +
                tuning.EyeClosedTicks + tuning.EyeOpeningTicks;
            attackTick = Math.Max(target == 0 ? attackTick : 0,
                Math.Max(reopened, ActionTick + tuning.CooldownTicks));
            target = 0;
        }
        else if (a.FlyerTarget == 0)
            a.FlyerAttackTick = Math.Max(a.FlyerAttackTick, ActionTick + Math.Max(BellEyeHurtTicks, tuning.CooldownTicks));
    }
}
