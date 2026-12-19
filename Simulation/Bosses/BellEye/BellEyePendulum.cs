using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    public const int BellCoreSize = 20;
    private const int StrikeTicks = 12, RestTicks = 18, LiftTicks = 24;
    public const int TollWaveWidth = 10, TollWaveHeight = 9;

    // The marker hangs above a fixed platform. No moving terrain slots, links
    // or changes to the level are needed for the landing.
    public MotionPoint BellLanding(int id)
    {
        ref readonly var bell = ref actors[id];
        int x = bell.PatrolX, y = bell.PatrolY;
        int floor = Height * Scale;
        void Consider(ArenaRect r)
        {
            if (r.Top * Scale >= y && r.Top * Scale < floor &&
                OverlapsTileWidth(x, r.Left * Scale, 18 * Scale, r.Width * Scale))
                floor = r.Top * Scale;
        }
        foreach (var r in Arena.Solids) Consider(r);
        foreach (var r in Arena.OneWays) Consider(r);
        foreach (var r in Arena.Glass) Consider(r);
        if (floor == Height * Scale) floor = Math.Max(y, (Height - 12) * Scale);
        return new MotionPoint(x, floor);
    }

    // Q16 from the left extreme to the right. The bottom of the rim is the
    // actor's origin, so the chain length includes the height of the bell.
    public MotionPoint BellSwingPoint(int id, int progress)
    {
        var landing = BellLanding(id);
        int start = actors[id].PatrolY;
        int length = Math.Clamp(landing.Y - 46 * Scale, start, start + 32 * Scale);
        int angle = Tuning.Boss.Toll.ArcDegrees * FixedEasing.One / 360;
        return Trajectory.Pendulum(new MotionPoint(landing.X, 0), length, angle, progress);
    }

    public int BellWeakOffset(int id)
    {
        ref readonly var state = ref bosses[id - PlayerCapacity];
        if (state.Mode != BossMode.Bell || state.Phase != 2) return 0;
        ref readonly var actor = ref actors[id];
        int limit = (18 - Tuning.Boss.Defense.Width / 2) * Scale;
        return Math.Clamp(Difference(actor.PatrolX, actor.X, Width) / 10, -limit, limit);
    }

    public MotionPoint BellMuzzle(int id)
    {
        ref readonly var actor = ref actors[id];
        int lift = IsBellCore(id) ? BellCoreSize / 2 : BellEyeMuzzleLiftPixels;
        return new MotionPoint(actor.X + BellWeakOffset(id), actor.Y - lift * Scale).Wrapped;
    }

    private void PlaceBellAtPhaseStart(int id, int phase)
    {
        var point = (phase == 2 ? BellSwingPoint(id, 0) : BellLanding(id)).Wrapped;
        actors[id].X = point.X;
        actors[id].Y = point.Y;
    }

    private bool StepChainBreak(int id, ref BossState boss)
    {
        int age = boss.Motion.Age(ActionTick), duration = boss.Motion.Duration;
        var start = new MotionPoint(boss.OriginX, boss.OriginY);
        if (boss.Phase == 1)
        {
            var end = Trajectory.Destination(start, BellSwingPoint(id, 0), PathRoute.Shortest);
            MoveBell(id, Trajectory.Line(start, end, new FixedTween(duration, Easing.SineInOut).Progress(age)));
        }
        else
        {
            // Swing back over the platform before falling, even if the last
            // hit arrived near an extreme or while resting after a strike.
            int centerTicks = duration / 2;
            var end = BellLanding(id);
            var center = BellSwingPoint(id, FixedEasing.One / 2);
            center = center with { Y = Math.Min(center.Y, start.Y) };
            var from = Trajectory.Destination(center, start, PathRoute.Shortest);
            MoveBell(id, age <= centerTicks
                ? Trajectory.Line(from, center, new FixedTween(centerTicks, Easing.SineInOut).Progress(age))
                : Trajectory.Line(center, end, new FixedTween(duration - centerTicks, Easing.QuadIn).Progress(age - centerTicks)));
            if (age == duration)
            {
                BellImpact(id);
                BellContact(actors[id].X, actors[id].Y, 18 * Scale, 30 * Scale, 0);
            }
        }
        if (age < duration) return false;
        boss.Motion = default;
        return true;
    }

    public static int SwingCycle(TollSettings settings) =>
        settings.SwingTicks * 2 + settings.StrikeWarning + StrikeTicks + RestTicks + LiftTicks;

    private static int StrikeStart(TollSettings settings) =>
        settings.SwingTicks + settings.SwingTicks / 2 + settings.StrikeWarning;

    // One uninterrupted pass, then a heavy downstroke on the way back.
    // The wave and body read the same phase clock, even after rollback.
    private bool StepPendulum(int id, ref BossState boss)
    {
        var settings = Tuning.Boss.Toll;
        int swing = settings.SwingTicks, half = swing / 2;
        int age = (ActionTick - boss.PhaseStart) % SwingCycle(settings);
        int strike = StrikeStart(settings);
        int hit = strike + StrikeTicks;
        BossStep step;
        int offset, duration;
        if (age < swing)
            (step, offset, duration) = (BossStep.Outbound, 0, swing);
        else if (age < swing + half)
            (step, offset, duration) = (BossStep.Inbound, swing, half);
        else if (age < strike)
            (step, offset, duration) = (BossStep.Warning, swing + half, settings.StrikeWarning);
        else if (age < hit)
            (step, offset, duration) = (BossStep.Slam, strike, StrikeTicks);
        else if (age < hit + RestTicks)
            (step, offset, duration) = (BossStep.Rest, hit, RestTicks);
        else if (age < hit + RestTicks + LiftTicks)
            (step, offset, duration) = (BossStep.Raise, hit + RestTicks, LiftTicks);
        else
            (step, offset, duration) = (BossStep.Return, hit + RestTicks + LiftTicks, swing - half);
        int elapsed = age - offset;
        boss.Motion.Begin(step, ActionTick - elapsed, duration);
        int mid = FixedEasing.One / 2;
        int t = new FixedTween(duration, Easing.SineInOut).Progress(elapsed);
        var center = BellSwingPoint(id, mid);
        var floor = BellLanding(id);
        var destination = step switch
        {
            BossStep.Outbound => BellSwingPoint(id, t),
            BossStep.Inbound => BellSwingPoint(id, FixedEasing.One - t / 2),
            BossStep.Slam => Trajectory.Line(center, floor, new FixedTween(duration, Easing.CubicIn).Progress(elapsed)),
            BossStep.Rest => floor,
            BossStep.Raise => Trajectory.Line(floor, center, t),
            BossStep.Return => BellSwingPoint(id, mid - t / 2),
            _ => center
        };
        if (step == BossStep.Warning && elapsed == 0)
        {
            boss.Emitter = default;
            Sounds |= WorldSound.CrusherWarning;
        }
        bool swinging = step is BossStep.Outbound or BossStep.Inbound or BossStep.Return;
        MoveBell(id, destination, swinging || step == BossStep.Slam || age == hit);
        if (age == hit) BellImpact(id);
        int distance = BellWaveDistance(boss);
        if (distance >= 0)
        {
            int dx = distance * Scale;
            BellContact(floor.X - dx, floor.Y, TollWaveWidth * Scale / 2, TollWaveHeight * Scale, -3 * Scale);
            BellContact(floor.X + dx, floor.Y, TollWaveWidth * Scale / 2, TollWaveHeight * Scale, 3 * Scale);
        }
        return swinging || step == BossStep.Raise;
    }

    public int BellWaveDistance(in BossState boss)
    {
        if (boss.Mode != BossMode.Bell || boss.Stage != EncounterStage.Active || boss.Phase != 2) return -1;
        var settings = Tuning.Boss.Toll;
        int age = (ActionTick - boss.PhaseStart) % SwingCycle(settings) - StrikeStart(settings) - StrikeTicks;
        int distance = age * 3;
        return age < 0 || distance >= Width / 2 ? -1 : distance;
    }

    private void MoveBell(int id, MotionPoint to, bool dangerous = false)
    {
        ref var actor = ref actors[id];
        int oldX = actor.X, oldY = actor.Y;
        int dx = Difference(oldX, to.X, Width), dy = to.Y - oldY;
        int height = BodyHeight(id, actor), width = BodyWidth(id);
        // Clear the lip of a platform before moving across it on the upswing.
        if (dy < 0) TryPushActor(id, dy, false, -1, height, width);
        TryPushActor(id, dx, true, -1, height, width);
        if (dy > 0) TryPushActor(id, dy, false, -1, height, width);
        if (!dangerous) return;
        int travel = Difference(oldX, actor.X, Width);
        BellContact(oldX + travel / 2, Math.Max(actor.Y, oldY), (width * Scale + Math.Abs(travel)) / 2,
            height * Scale + Math.Abs(actor.Y - oldY), travel);
    }

    private void BellContact(int x, int bottom, int halfWidth, int height, int vx)
    {
        for (int i = 0; i < PlayerCount; i++)
        {
            ref var player = ref actors[i];
            if (!IsTangible(i) || player.Dash > 0 || player.CatchStop > 0 || ProtectionLeft(i) > 0) continue;
            int dy = Difference(bottom, player.Y, Height);
            if (Math.Abs(Difference(x, player.X, Width)) >= halfWidth + HalfActor ||
                dy <= -height || dy >= BodyHeight(i, player) * Scale) continue;
            bool shield = player.Shield > 0;
            Hurt(i, vx, Scale);
            if (shield && player.Shield == 0) player.ProtectedUntil = ActionTick + Tuning.Player.ShieldProtectionTicks;
        }
    }

    private void BellImpact(int id)
    {
        var actor = actors[id];
        Sounds |= WorldSound.CrusherImpact;
        impacts.Add(new WorldImpact(ImpactKind.CrusherImpact, actor.X, actor.Y, 0, 6 * Scale, widthPixels: 36));
    }
}
