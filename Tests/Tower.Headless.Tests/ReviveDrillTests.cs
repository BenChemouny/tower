using System.Text.Json;
using NUnit.Framework;
using Tower.Session;
using Tower.Session.Configuration;
using Tower.Session.Practice;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed class ReviveDrillTests
{
    private static void Step(SessionController session, int ticks, CoopInput input = 0)
    {
        for (int i = 0; i < ticks; i++) session.Update(input);
    }

    [TestCase(0)]
    [TestCase(3)]
    [TestCase(6)]
    [TestCase(12)]
    public void DelayAppliesToMovementAndBothEdgesOfGive(int delay)
    {
        using var session = new SessionController(null, null);
        session.OpenPractice(playground: true);
        session.StartRescueOnly();
        session.AdjustPlaygroundDelay(delay);
        var drill = (ReviveDrill)session.Drill;
        var w = session.World;
        Assert.That(drill.RescueOnly && w.Downed(1), Is.True);
        int start = w.Actors[0].X;
        Step(session, delay, CoopInput.Right);
        Assert.That(w.Actors[0].X, Is.EqualTo(start));
        Step(session, 47 - delay, CoopInput.Right);
        Step(session, 20);
        Assert.That(w.Actors[0].X, Is.GreaterThan(start));
        Step(session, delay, Give);
        Assert.That(w.GiveProgress(1), Is.Zero);
        Step(session, 3, Give);
        Assert.That(drill.Pressed && drill.Applied, Is.True);
        Step(session, delay);
        Assert.That(w.GiveProgress(1), Is.EqualTo(3 + delay));
        Step(session, 1);
        Assert.That(w.GiveProgress(1), Is.Zero);
        Assert.That(w.RespawnsLeft(0), Is.EqualTo(1));
        Step(session, w.GiveTicks + delay - 1, Give);
        Assert.That(w.Downed(1), Is.True);
        Step(session, 1, Give);
        Assert.That(w.Revives(0), Is.EqualTo(1));
        Assert.That(w.ProtectionLeft(0), Is.EqualTo(w.Tuning.Player.Respawn.ReviverProtectionTicks));
        Assert.That(w.ProtectionLeft(1), Is.EqualTo(w.Tuning.Player.Respawn.RevivedProtectionTicks));
        Assert.That(w.RespawnsLeft(0) + w.RespawnsLeft(1), Is.Zero);
    }

    [Test]
    public void FullDrillForecastIncludesBothScriptedHitsAndLeavesTheRoomIntact()
    {
        using var s = new SessionController(null, null);
        s.OpenPractice(playground: true);
        s.ChangePlaygroundWeapon(PracticeWeapon.Chakram);
        Step(s, 7, CoopInput.Left);
        s.TogglePracticePause();
        var saved = s.World.InitialSnapshot();
        s.Playground.AdjustForecast(12);
        s.AdjustPlaygroundDelay(6);
        s.StartBlockDrill();
        s.StartReviveDrill();
        Assert.That(s.PracticePaused || s.CanChangeWeapon || s.CanSpawn(CoopInput.SpawnArcher), Is.False);
        s.TogglePracticeRecording();
        Assert.That(s.Recording, Is.False);
        var w = s.World;
        var drill = (ReviveDrill)s.Drill;
        Step(s, 30);
        var predicted = s.Forecast().InitialSnapshot();
        Assert.That(w.Results[1].Deaths, Is.Zero);
        Step(s, 12);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(predicted));
        Assert.That(drill.ReturnIn, Is.EqualTo(84));
        Step(s, drill.ReturnIn);
        Assert.That(w.ProtectionLeft(1), Is.EqualTo(60));
        Step(s, 54);
        predicted = s.Forecast().InitialSnapshot();
        Step(s, 12);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(predicted));
        Assert.That(w.Downed(1), Is.True);
        s.TogglePracticePause();
        Step(s, 10);
        Assert.That(w.Tick, Is.EqualTo(192));
        s.RequestPracticeStep();
        Step(s, 1);
        Assert.That(w.Tick, Is.EqualTo(193));
        s.TogglePracticePause();
        Step(s, 8, CoopInput.Right);
        s.ExitDrill();
        Assert.That(s.PracticePaused && s.CanChangeWeapon, Is.True);
        Assert.That(s.World.InitialSnapshot(), Is.EqualTo(saved));
        s.TogglePracticePause();
        int x = s.World.Actors[0].X;
        Step(s, 6);
        Assert.That(s.World.Actors[0].X, Is.LessThanOrEqualTo(x));
    }

    [Test]
    public void ReloadIsLocalSurvivesResetAndKeepsLastGoodValuesOnError()
    {
        using var s = new SessionController(null, null);
        s.OpenPractice(playground: true);
        s.StartReviveDrill();
        string file = Path.GetTempFileName();
        try
        {
            var player = GameplayConfiguration.Current.Player with
            {
                Respawn = new RespawnTuning
                {
                    DelayTicks = 4, ProtectionTicks = 3, ReviveStartDistancePixels = 95,
                    ReviveHoldDistancePixels = 100, ReviveHoldTicks = 5,
                    RevivedProtectionTicks = 16, ReviverProtectionTicks = 7
                }
            };
            File.WriteAllText(file, JsonSerializer.Serialize(player, ConfigJson.Default.PlayerTuning));
            s.ReloadReviveSettings(file);
            Step(s, 36);
            Assert.That(((ReviveDrill)s.Drill).ReturnIn, Is.EqualTo(4));
            Step(s, 4);
            Assert.That(s.World.ProtectionLeft(1), Is.EqualTo(3));
            s.StartRescueOnly();
            s.AdjustPlaygroundDelay(3);
            Step(s, 7, Give);
            Assert.That(s.World.GiveProgress(1), Is.EqualTo(4));
            var world = s.World;
            foreach (string bad in new[] { "{", """{"Respawn":{"ReviveHoldTicks":0}}""" })
            {
                File.WriteAllText(file, bad);
                s.ReloadReviveSettings(file);
                Assert.That(s.World, Is.SameAs(world));
                Assert.That(s.ReviveReloadStatus, Does.Contain("Kept"));
            }
            Step(s, 1, Give);
            Assert.That(world.ProtectionLeft(1), Is.EqualTo(16));
            Assert.That(world.ProtectionLeft(0), Is.EqualTo(7));
            s.ResetPractice();
            Assert.That(s.World.GiveTicks, Is.EqualTo(5));
            Assert.That(s.World.Downed(1), Is.True);
            s.ExitDrill();
            Assert.That(s.World.Tuning.Player.Respawn, Is.EqualTo(GameplayConfiguration.Current.Player.Respawn));
        }
        finally { File.Delete(file); }
    }
}
