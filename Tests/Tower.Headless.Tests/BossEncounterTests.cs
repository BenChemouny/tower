using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class BossEncounterTests
{
    private static CoopWorld Room(int players = 1, GameplayTuning tuning = null, int delay = 0, BossMode mode = default)
    {
        var arena = new ArenaDefinition([
            new(ArenaPieceKind.Player1Spawn, 200, 200, 1, 1),
            new(ArenaPieceKind.Player2Spawn, 150, 200, 1, 1),
            new(ArenaPieceKind.Player3Spawn, 250, 200, 1, 1),
            new(ArenaPieceKind.Player4Spawn, 310, 200, 1, 1),
            new(ArenaPieceKind.SolidBlock, 0, 200, 420, 10),
            new(ArenaPieceKind.BellEye, 200, 105, 1, 1, spawnDelayTicks: delay) { Boss = mode }
        ]);
        return new CoopWorld(tuning ?? GameplayConfiguration.Current, playerCount: players, arena: arena, playRun: true);
    }

    private static void Advance(CoopWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step([0, 0, 0, 0], false);
    }

    private static void ShootEye(CoopWorld world, int slot = 0, int offset = 0)
    {
        var eye = world.Actors[BellEye];
        world.FixtureArrows[slot] = new Arrow { Mode = 1, Owner = slot % world.PlayerCount,
            Cleared = 1, X = eye.X + offset * Scale, Y = eye.Y + 3 * Scale, Vy = -5 * Scale };
    }

    [Test]
    public void DelayDefeatRestoreAndRetry()
    {
        var world = Room(delay: 3);
        Advance(world, WaveIntroTicks + 2);
        Assert.That(world.Boss(BellEye).Stage, Is.EqualTo(EncounterStage.Introduction));
        Advance(world, 1);
        var state = world.Boss(BellEye);
        Assert.That(state.Stage, Is.EqualTo(EncounterStage.Active));
        Assert.That(state.Generation, Is.EqualTo(world.Actors[BellEye].Generation));
        world.FixtureActors[BellEye].Health = 1;
        ShootEye(world);
        var before = world.InitialSnapshot();
        Advance(world, 1);
        Assert.That(world.Phase, Is.EqualTo(RunPhase.Victory));
        Assert.That(world.Boss(BellEye).Stage, Is.EqualTo(EncounterStage.Completed));
        var after = world.InitialSnapshot();
        world.Load(before);
        Advance(world, 1);
        Assert.That(world.InitialSnapshot(), Is.EqualTo(after));
        world.Step(RetryRun, 0);
        Assert.That(world.Boss(BellEye).Stage, Is.EqualTo(EncounterStage.Introduction));
        Assert.That(world.Actors[BellEye].Health, Is.EqualTo(state.MaxHealth));
    }

    [Test]
    public void AbsentBodyAndInteractiveFinaleHoldWave()
    {
        var world = Room();
        Advance(world, WaveIntroTicks);
        world.FixtureActors[BellEye].Respawn = int.MaxValue;
        Advance(world, 2);
        Assert.That(world.WaveEnemiesRemaining, Is.EqualTo(1));
        ref var boss = ref world.FixtureBosses[BellEye - PlayerCapacity];
        boss.Stage = EncounterStage.Finishing;
        boss.FinishUntil = world.ActionTick + 4;
        Advance(world, 3);
        Assert.That(world.RunEnded, Is.False);
        Advance(world, 1);
        Assert.That(world.Phase, Is.EqualTo(RunPhase.Victory));
    }
}
