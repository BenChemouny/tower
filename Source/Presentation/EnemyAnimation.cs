using Tower.Simulation;

namespace Tower.Presentation;

internal static class EnemyAnimation
{
    // Each BellEye atlas frame lasts three action ticks.
    internal const int BellEyeFrameTicks = 3;
    private const int BellEyeIdleFrames = 32;
    private const int BellEyeShootStart = BellEyeIdleFrames;
    private const int BellEyeHurtStart = BellEyeShootStart + 41;
    private const int BellEyeDeathStart = BellEyeHurtStart + 16;

    public static int FlyerShotFrame(CoopWorld world, CoopWorld.Actor actor)
    {
        int age = world.FlyerAttackAge(actor);
        return age < 0 ? -1 : age / world.Tuning.Enemies.Flyer.ShootingFrameTicks;
    }

    public static int BellEyeDeathFrame(CoopWorld world, CoopWorld.Actor actor)
    {
        int age = world.BellEyeDefeatAge(actor);
        return age < 0 ? -1 : age / BellEyeFrameTicks;
    }

    public static int BellEyeHurtFrame(CoopWorld world, CoopWorld.Actor actor)
    {
        int age = world.ActionTick - (actor.StaggerUntil - world.Tuning.Enemies.BellEye.StaggerTicks - 1);
        return actor.StaggerUntil != 0 && age >= 0 && age < CoopWorld.BellEyeHurtTicks
            ? age / BellEyeFrameTicks : -1;
    }

    public static int BellEyeShootFrame(CoopWorld world, CoopWorld.Actor actor)
    {
        int age = world.ActionTick - actor.FlyerAttackTick;
        return actor.FlyerTarget != 0 && age >= 0 && age < CoopWorld.BellEyeShootTicks ? age / BellEyeFrameTicks : -1;
    }

    public static (int Frame, bool Flash, bool Defeated) BellEyePose(CoopWorld world, int id, CoopWorld.Actor actor)
    {
        int death = BellEyeDeathFrame(world, actor);
        int hurt = BellEyeHurtFrame(world, actor);
        int shoot = BellEyeShootFrame(world, actor);
        int idle = (int)((world.ActionTick / BellEyeFrameTicks + 11L * id + 7L * actor.Generation) % BellEyeIdleFrames);
        int frame = death >= 0 ? BellEyeDeathStart + death : hurt >= 0 ? BellEyeHurtStart + hurt :
            shoot >= 0 ? BellEyeShootStart + shoot : idle;
        return (frame, hurt == 0 || death == 0, death >= 0);
    }
}
