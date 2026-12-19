using NUnit.Framework;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class CollectorTests
{
    [TestCase(false, 2)]
    [TestCase(true, 1)]
    public void SourceTargetFallsBackWhenProtected(bool protectedSource, int expected)
    {
        var w = Room(2);
        Fire(w, player: 1);
        if (protectedSource) w.FixtureActors[1].ProtectedUntil = 999;
        Advance(w, 44);
        Assert.That(w.Sockets[0].Target, Is.EqualTo(expected));
    }

    [TestCase(TargetPolicy.Region)]
    [TestCase(TargetPolicy.Group)]
    public void TargetingUsesWrappedCoordinates(TargetPolicy policy)
    {
        var w = Room(2, policy: policy);
        w.FixtureActors[0].X = 12 * Scale;
        w.FixtureActors[1].X = (Width - 12) * Scale;
        Fire(w);
        Advance(w, 44);
        var socket = w.Sockets[0];
        Assert.That(socket.Target, Is.Positive);
        Assert.That(socket.LockX, Is.Zero);
        if (policy == TargetPolicy.Region) Assert.That(socket.LockY, Is.Zero);
    }

    [Test]
    public void PatternGeometryHasStableGapsAndWrappedOrigins()
    {
        FormationRay Ray(Formation shape, int ray, int pulse = 0) =>
            ProjectileFormation.Ray(default, new(1024, 0), ray, pulse, BossAttack.Volley,
                new() { Rays = 4, Spread = 64 }, new() { Shape = shape, TurnDegrees = 90 });
        Assert.That(Ray(Formation.Fan, 0).Direction.Y, Is.Zero);
        Assert.That(Ray(Formation.Alternating, 0, 1).Direction.Y, Is.Negative);
        Assert.That(Ray(Formation.Parallel, 0).Origin.Y, Is.EqualTo((Height - 12) * Scale));
        Assert.That(Ray(Formation.Radial, 2).Direction, Is.EqualTo(new MotionPoint(-1024, 0)));
        Assert.That(Ray(Formation.Rotating, 0, 1).Direction, Is.EqualTo(new MotionPoint(0, 1024)));
    }
}
