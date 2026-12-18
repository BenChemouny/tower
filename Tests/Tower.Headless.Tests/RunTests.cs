using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Simulation;
using static Tower.Simulation.ArenaPieceKind;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed class RunTests
{
    private static ArenaDefinition Room(bool secondWave = false, bool pvp = false)
    {
        List<ArenaPiece> pieces =
        [
            new(Player1Spawn, 40, 160, 1, 1), new(Player2Spawn, 100, 160, 1, 1),
            new(Player3Spawn, 160, 160, 1, 1), new(Player4Spawn, 220, 160, 1, 1),
            new(SolidBlock, 0, 160, Width, 10), new(FlyingEye, 330, 70, 1, 1)
        ];
        if (secondWave)
            pieces.Add(new(FlyingEye, 360, 70, 1, 1, wave: 1));
        return new ArenaDefinition(pieces, pvp: pvp, wavesEnabled: true);
    }

    private static CoopWorld Start(int players = 1, bool secondWave = false)
    {
        var world = new CoopWorld(GameplayConfiguration.Current, arena: Room(secondWave), playerCount: players,
            playRun: true, peltastMask: players > 1 ? 2 : 0, chakramMask: players > 2 ? 4 : 0);
        world.FixtureActors[FirstFlyer].StaggerUntil = 10000;
        world.FixtureActors[FirstFlyer].FlyerAttackTick = 10000;
        while (world.WaveIntroRemaining > 0) Step(world);
        return world;
    }

    private static void Step(CoopWorld world, CoopInput host = 0, CoopInput guest = 0) =>
        world.Step([host, guest, 0, 0]);

    private static void Hit(CoopWorld world, int target, int source = FirstFlyer)
    {
        var actor = world.Actors[target];
        world.FixtureBullets[target] = new Bullet
        {
            Owner = source, OriginalOwner = FirstFlyer, Expires = world.ActionTick + 10,
            X = actor.X, Y = actor.Y - 5 * Scale, Vx = Scale, LaunchSpeed = Scale
        };
    }

    private static void SpendReserves(CoopWorld world)
    {
        for (int i = 0; i < MatchRules.Default.Respawns; i++)
        {
            Hit(world, 0);
            Step(world);
            Assert.That(world.RespawnsLeft(0), Is.EqualTo(MatchRules.Default.Respawns - 1 - i));
            Assert.That(world.Phase, Is.EqualTo(RunPhase.Playing));
            for (int t = 0; t < 90; t++) Step(world);
            Assert.That(world.Actors[0].Respawn, Is.Zero);
            Assert.That(world.ProtectionLeft(0), Is.EqualTo(60));
            for (int t = 0; t < 60; t++) Step(world);
        }
    }

    [Test]
    public void PendingRespawnPreventsDefeatAndFourthDeathEndsSoloRun()
    {
        var world = Start();
        SpendReserves(world);
        Hit(world, 0);
        var before = world.InitialSnapshot();
        Step(world);
        Assert.That(world.Phase, Is.EqualTo(RunPhase.Defeat));
        Assert.That(world.Results[0].Deaths, Is.EqualTo(4));
        var end = world.InitialSnapshot();
        int time = world.RunTicks;
        for (int i = 0; i < 150; i++) Step(world, CoopInput.Shoot | CoopInput.Jump);
        Assert.That(world.RunTicks, Is.EqualTo(time));
        Assert.That(world.Stats.Respawns, Is.EqualTo(3));
        Assert.That(world.Stats.Shots, Is.Zero);
        world.Load(before);
        Step(world);
        Assert.That(world.InitialSnapshot(), Is.EqualTo(end));
    }

    [Test]
    public void OnlyTheFallenPlayerSpendsTheirLastReturn()
    {
        var tuning = GameplayConfiguration.Current with { Rules = new MatchRules(1, 3) };
        var world = new CoopWorld(tuning, playerCount: 2, arena: Room(), playRun: true);
        while (world.WaveIntroRemaining > 0) Step(world);
        Hit(world, 0);
        Step(world);
        Assert.That(world.RespawnsLeft(0), Is.Zero);
        Assert.That(world.RespawnsLeft(1), Is.EqualTo(1));
        for (int i = 0; i < 150; i++) Step(world);
        Hit(world, 0);
        Hit(world, 1);
        var checkpoint = world.InitialSnapshot();
        Step(world);
        Assert.That(world.Actors[0].Respawn, Is.EqualTo(int.MaxValue));
        Assert.That(world.Actors[1].Respawn, Is.InRange(1, int.MaxValue - 1));
        Assert.That(world.Phase, Is.EqualTo(RunPhase.Playing));
        var expected = world.InitialSnapshot();
        world.Load(checkpoint);
        Step(world);
        Assert.That(world.InitialSnapshot(), Is.EqualTo(expected));
    }

    [Test]
    public void OldRunsStillShareThreeLives()
    {
        var tuning = GameplayConfiguration.Current with { LegacySharedLives = true };
        var world = new CoopWorld(tuning, playerCount: 4, arena: Room(), playRun: true);
        while (world.WaveIntroRemaining > 0) Step(world);
        for (int i = 0; i < 4; i++) Hit(world, i);
        Step(world);
        Assert.That(world.Actors[3].Respawn, Is.EqualTo(int.MaxValue));
        Assert.That(world.RespawnsLeft(0), Is.Zero);
    }

    [TestCase(90)]
    [TestCase(91)]
    [TestCase(170)]
    public void ReservedReturnWaitsForMovingPlatformToClear(int due)
    {
        var arena = new ArenaDefinition([
            new(Player1Spawn, 320, 160, 1, 1), new(Player2Spawn, 100, 160, 1, 1),
            new(HorizontalPlatform, 265, 140, 30, 20, 65), new(FlyingEye, 110, 50, 1, 1)
        ]);
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: arena, playRun: true);
        world.FixtureActors[0].Respawn = due;
        while (world.ActionTick < due) Step(world);
        Assert.That(world.Actors[0].Respawn, Is.EqualTo(due));
        Assert.That(world.Phase, Is.EqualTo(RunPhase.Playing));
        while (world.ActionTick < 235 && world.Stats.Respawns == 0) Step(world);
        Assert.That(world.Stats.Respawns, Is.EqualTo(1));
    }

    [Test]
    public void SimultaneousDeathsUseIndependentLivesAcrossWaves()
    {
        var world = Start(4, secondWave: true);
        for (int i = 0; i < 4; i++) Hit(world, i);
        Step(world);
        Assert.That(world.Phase, Is.EqualTo(RunPhase.Playing));
        for (int slot = 0; slot < 4; slot++) Assert.That(world.RespawnsLeft(slot), Is.EqualTo(2));
        Assert.That(world.Results.ToArray().Select(p => p.Deaths), Is.EqualTo(new[] { 1, 1, 1, 1 }));
        for (int i = 0; i < 90; i++) Step(world);
        Assert.That(world.Stats.Respawns, Is.EqualTo(4));
        Assert.That(world.Actors[3].Respawn, Is.Zero);
        Hit(world, FirstFlyer, 1);
        var before = world.InitialSnapshot();
        Step(world);
        Step(world);
        Assert.That(world.Stats.Wave, Is.EqualTo(2));
        Assert.That(world.Results[1].Eliminations, Is.EqualTo(1));
        Assert.That(world.Actors[3].Respawn, Is.Zero);
        for (int slot = 0; slot < 4; slot++) Assert.That(world.RespawnsLeft(slot), Is.EqualTo(2));
        var nextWave = world.InitialSnapshot();
        world.Load(before);
        Step(world);
        Step(world);
        Assert.That(world.InitialSnapshot(), Is.EqualTo(nextWave));
    }

    [Test]
    public void LastKillWinsSimultaneousWipeAndOnlyHostCanRetry()
    {
        var world = Start(4);
        SpendReserves(world);
        for (int i = 0; i < 4; i++) Hit(world, i);
        Hit(world, FirstFlyer, 2);
        var before = world.InitialSnapshot();
        Step(world);
        Assert.That(world.Phase, Is.EqualTo(RunPhase.Victory));
        Assert.That(world.WavesCleared, Is.True);
        Assert.That(world.Results[2].Eliminations, Is.EqualTo(1));
        Step(world, 0, RetryRun);
        Assert.That(world.RunEnded, Is.True);
        var ended = world.InitialSnapshot();
        world.Load(before);
        Step(world);
        Step(world, 0, RetryRun);
        Assert.That(world.InitialSnapshot(), Is.EqualTo(ended));
        int tick = world.Tick;
        Step(world, RetryRun);
        Assert.That(world.Tick, Is.EqualTo(tick + 1));
        Assert.That(world.Phase, Is.EqualTo(RunPhase.Playing));
        Assert.That(world.RunTicks, Is.Zero);
        Assert.That(world.ActionTick, Is.Zero);
        Assert.That(world.WaveIntroRemaining, Is.EqualTo(WaveIntroTicks));
        Assert.That(world.WeaponMask, Is.EqualTo(2 | (4 << 4)));
        Assert.That(world.Results.ToArray(), Is.All.EqualTo(default(PlayerResult)));
        Assert.That(world.Stats.Respawns, Is.Zero);
        Assert.That(world.RespawnsLeft(0), Is.EqualTo(3));
        Assert.That(world.WaveEnemiesRemaining, Is.EqualTo(1));
        var retry = world.InitialSnapshot();
        world.Load(ended);
        Step(world, RetryRun);
        Assert.That(world.InitialSnapshot(), Is.EqualTo(retry));
        for (int i = 0; i < WaveIntroTicks; i++) Step(world, RetryRun);
        Assert.That(world.Stats.Spawned, Is.EqualTo(1));
        Assert.That(world.IsTangible(FirstFlyer), Is.True);
    }

    [Test]
    public void PracticeEmptyRoomsAndOldReplaysStayUnlimited()
    {
        var tuning = GameplayConfiguration.Current;
        Assert.That(new CoopWorld(tuning, arena: Room()).InRun, Is.False);
        Assert.That(new CoopWorld(tuning, arena: Room(pvp: true), playRun: true).InRelay, Is.True);
        Assert.That(new CoopWorld(tuning, playRun: true).InRun, Is.False);
        const string v53 = "F4A237125F46DFC4C4F27716BB13E8698D60047B08CA5E7D27F1F81601697F4F";
        var legacy = new CoopWorld(GameplayConfiguration.ReplayTuning(v53), arena: Room(), playRun: true);
        Assert.That(legacy.InRun, Is.False);
        Assert.That(legacy.SnapshotSize, Is.EqualTo(18_920));
    }

    [Test]
    public void ReturningToPickerPreservesLocalPadSlotsAndEquipment()
    {
        var party = new MatchLoadout(0, 1);
        party.Choose(0, new(2, 1, LoadoutStage.Ready));
        party.Choose(3, new(3, 2, LoadoutStage.Ready));
        party.OpenPicker();
        party.SetRules(new(7, 11));
        party.Select(new LevelFile("world1", "world1-1", Room()));
        party.FinishIntro();
        var next = party.ContinueLocal();
        Assert.That(next.Picking && next.AllReady, Is.True);
        Assert.That(next.Rules, Is.EqualTo(new MatchRules(7, 11)));
        Assert.That(next.Prepared || next.Committed || next.IntroFinished, Is.False);
        Assert.That(next.Local(3), Is.EqualTo(party.Local(3)));
        Assert.That(next.WeaponMask, Is.EqualTo(party.WeaponMask));
        Assert.That(next.Actor(0, 3), Is.EqualTo(1));
    }
}
