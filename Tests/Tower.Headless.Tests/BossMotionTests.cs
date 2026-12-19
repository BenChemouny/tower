using NUnit.Framework;
using Tower.Simulation;
using static Tower.Simulation.FixedEasing;

namespace Tower.Headless.Tests;

public sealed class BossMotionTests
{
    [Test]
    public void ExactTicksAndReverse()
    {
        foreach (var curve in Enum.GetValues<Easing>())
        {
            var tween = new FixedTween(60, curve, Delay: 5, Hold: 3, Repeats: 1, Reverse: true);
            Assert.That(tween.Progress(-1), Is.Zero);
            Assert.That(tween.Progress(67), Is.EqualTo(One));
            Assert.That(tween.Progress(9999), Is.Zero);
            for (int t = 0; t <= 60; t++)
                Assert.That(tween.Progress(5 + t), Is.EqualTo(tween.Progress(128 - t)));
        }
        Assert.That(new FixedTween(60, Easing.CubicIn).Sample(0, 25600, 30), Is.EqualTo(3200));
        Assert.That(new FixedTween(60, Easing.CubicOut).Sample(0, 25600, 30), Is.EqualTo(22400));
        Assert.That(Evaluate(Easing.BackOut, One * 3 / 4), Is.GreaterThan(One));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FixedTween(0).Progress(1));
    }

    [Test]
    public void RoutesPreserveContinuousCoordinatesAndTieBreaking()
    {
        var a = new MotionPoint(410 * 256, 0);
        var b = new MotionPoint(10 * 256, 120 * 256);
        var end = Trajectory.Destination(a, b, PathRoute.Shortest);
        Assert.That(end, Is.EqualTo(new MotionPoint(430 * 256, -120 * 256)));
        Assert.That(Trajectory.Line(a, end, One / 2).Wrapped.X, Is.Zero);
        Assert.That(Trajectory.Destination(a, b, PathRoute.CrossX).X, Is.EqualTo(end.X));
        Assert.That(Trajectory.Destination(a, b, PathRoute.CrossY).Y, Is.EqualTo(end.Y));
        Assert.That(Trajectory.Destination(a, b, PathRoute.Direct), Is.EqualTo(b));
        Assert.That(Trajectory.Quadratic(default, new(100, 200), new(200, 0), One / 2), Is.EqualTo(new MotionPoint(100, 100)));
        Assert.That(Trajectory.Cubic(default, new(0, 200), new(200, 200), new(200, 0), One / 2), Is.EqualTo(new MotionPoint(100, 150)));
        Assert.That(Trajectory.Orbit(default, 10, 20, One), Is.EqualTo(new MotionPoint(10, 0)));
        Assert.That(Trajectory.Pendulum(default, 10, One / 8, One / 2), Is.EqualTo(new MotionPoint(0, 10)));
    }
}
