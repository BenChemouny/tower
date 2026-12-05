using Tower.Simulation;

namespace Tower.Presentation;

internal static class EnemyAnimation
{
    // Idle, shoot, and legacy clips have fixed timing.
    internal const int BellEyeFrameTicks = 3;
    private const int BellEyeIdleFrames = 32;
    private const int BellEyeShootStart = BellEyeIdleFrames;
    private const int BellEyeHurtStart = BellEyeShootStart + 41;
    private const int BellEyeDeathStart = BellEyeHurtStart + 16;
    private const int BellEyeClosingStart = BellEyeDeathStart + 24;
    private const int BellEyeClosingFrames = 5;
    private const int BellEyeClosedFrame = BellEyeClosingStart + BellEyeClosingFrames;
    private const int BellEyeOpeningStart = BellEyeClosedFrame + 1;
    private const int BellEyeOpeningFrames = 5;

    public static int FlyerShotFrame(CoopWorld world, CoopWorld.Actor actor)
    {
        int age = world.FlyerAttackAge(actor);
        return age < 0 ? -1 : age / world.Tuning.Enemies.FlyingEye.ShootingFrameTicks;
    }

    public static int BellEyeDeathFrame(CoopWorld world, CoopWorld.Actor actor)
    {
        int age = world.BellEyeDefeatAge(actor);
        return age < 0 ? -1 : age / BellEyeFrameTicks;
    }

    public static int BellEyeShootFrame(CoopWorld world, CoopWorld.Actor actor)
    {
        int age = world.ActionTick - actor.FlyerAttackTick;
        return actor.FlyerTarget != 0 && age >= 0 && age < CoopWorld.BellEyeShootTicks ? age / BellEyeFrameTicks : -1;
    }

    public static (int Frame, bool Flash, bool Defeated) BellEyePose(CoopWorld world, int id, CoopWorld.Actor actor)
    {
        int death = BellEyeDeathFrame(world, actor);
        if (death >= 0)
            return (BellEyeDeathStart + death, death == 0, true);

        var tuning = world.Tuning.Enemies.BellEye;
        int hurtAge = world.ActionTick - (actor.StaggerUntil - tuning.StaggerTicks - 1);
        bool hitFlash = actor.StaggerUntil != 0 && hurtAge >= 0 && hurtAge < BellEyeFrameTicks;
        var (phase, age) = world.BellEyeRecovery(actor);
        switch (phase)
        {
            case CoopWorld.BellEyeRecoveryPhase.Closing:
                return (BellEyeClosingStart + age * BellEyeClosingFrames / tuning.EyeClosingTicks, hitFlash, false);
            case CoopWorld.BellEyeRecoveryPhase.Armored:
                return (BellEyeClosedFrame, false, false);
            case CoopWorld.BellEyeRecoveryPhase.Opening:
                return (BellEyeOpeningStart + age * BellEyeOpeningFrames / tuning.EyeOpeningTicks, false, false);
        }

        if (!world.Tuning.BellEyeArmorCycle && actor.StaggerUntil != 0 &&
            hurtAge >= 0 && hurtAge < CoopWorld.BellEyeHurtTicks)
            return (BellEyeHurtStart + hurtAge / BellEyeFrameTicks, hitFlash, false);

        int shoot = BellEyeShootFrame(world, actor);
        int idle = (int)((world.ActionTick / BellEyeFrameTicks + 11L * id + 7L * actor.Generation) % BellEyeIdleFrames);
        return (shoot >= 0 ? BellEyeShootStart + shoot : idle, false, false);
    }
}
