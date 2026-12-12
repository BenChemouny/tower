using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Practice;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Headless.Tests;

public sealed class PlaygroundWeaponTests
{
    private static CoopWorld Create(PlaygroundTools tools)
    {
        var arena = new ArenaDefinition([
            new(ArenaPieceKind.Player1Spawn, 80, 180, 1, 1),
            new(ArenaPieceKind.Player2Spawn, 260, 180, 1, 1),
            new(ArenaPieceKind.SolidBlock, 0, 180, 420, 60)
        ], wavesEnabled: false);
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena);
        tools.ResetWeapons(world);
        return world;
    }

    [Test]
    public void SwapKeepsAmmunitionAndLiveProjectiles()
    {
        var tools = new PlaygroundTools();
        var world = Create(tools);
        int arrows = world.Actors[0].Ammo;
        world.Step(Shoot | Left, 0);
        world.Step(0, 0);
        tools.SwitchWeapon(world, PracticeWeapon.Peltast);
        Assert.That(world.Actors[0].Ammo, Is.EqualTo(1));
        world.Step(ShootAlt | Right, 0);
        Assert.That(world.PerfectBlockActive(0), Is.True);
        world.Step(0, 0);
        tools.SwitchWeapon(world, PracticeWeapon.Chakram);
        world.Step(Shoot | Up, 0);
        world.Step(0, 0);
        var ring = world.Chakrams[0];
        Assert.That(ring.Mode, Is.EqualTo(CoopWorld.ChakramMode.Flying));
        Assert.That(world.IsSpear(world.Arrows[1]), Is.True);
        int tick = world.Tick;
        tools.SwitchWeapon(world, PracticeWeapon.Bow);
        Assert.That(world.Actors[0].Ammo, Is.EqualTo(arrows - 1));
        tools.SwitchWeapon(world, PracticeWeapon.Peltast);
        Assert.That(world.Actors[0].Ammo, Is.Zero);
        tools.SwitchWeapon(world, PracticeWeapon.Chakram);
        Assert.That(world.Chakrams[0], Is.EqualTo(ring));
        Assert.That(world.Tick, Is.EqualTo(tick));
        world.Step(Shoot | Right, 0);
        world.Step(0, 0);
        Assert.That(world.Stats.Shots, Is.EqualTo(3));
    }

    [Test]
    public void SwapCancelsAimAndQueuedShotsButKeepsDelayedMovementAndForecast()
    {
        var tools = new PlaygroundTools();
        var world = Create(tools);
        tools.AdjustDelay(2);
        tools.AdjustForecast(2);
        world.Step(Shoot, 0);
        tools.ApplyDelay(Left | ShootAlt);
        tools.ApplyDelay(Left);
        tools.SwitchWeapon(world, PracticeWeapon.Peltast);
        Assert.That(world.Actors[0].Aiming, Is.Zero);
        var forecast = tools.Predict(world, 0, false).InitialSnapshot();
        for (int i = 0; i < 2; i++)
        {
            var input = tools.ApplyDelay(0);
            Assert.That(input, Is.EqualTo(Left));
            world.Step(input, 0, false);
        }
        Assert.That(world.Stats.Shots, Is.Zero);
        Assert.That(world.InitialSnapshot(), Is.EqualTo(forecast));
        Assert.That(world.Actors[0].Ammo, Is.EqualTo(1));
    }
}
