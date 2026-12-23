using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Playback;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class CollectorTests
{
    [TestCase("collector-v66")]
    [TestCase("collector-bow-v73")]
    [TestCase("collector-spear-v73")]
    [TestCase("collector-chakram-v73")]
    public void RecordedClearSurvivesBackwardAndForwardSeeks(string name)
    {
        var replay = new PracticeReplay.Playback(File.ReadAllBytes(Path.Combine(
            TestContext.CurrentContext.TestDirectory, "Baseline", name + ".replay")));
        replay.Seek(replay.FrameCount);
        var victory = replay.World.InitialSnapshot();
        Assert.That(replay.World.Phase, Is.EqualTo(RunPhase.Victory));
        replay.Seek(320);
        replay.Seek(140);
        replay.Seek(replay.FrameCount);
        Assert.That(replay.World.InitialSnapshot(), Is.EqualTo(victory));
    }

    [TestCase(1, 0, 0, 16, 10, 26)]
    [TestCase(1, 1, 0, 10, 15, 24)]
    [TestCase(1, 0, 1, 16, 5, 26)]
    [TestCase(4, 2, 4, 22, 6, 28)]
    public void ShippedRoomCanBeClearedWithControls(int players, int spears, int rings, int tolerance, int cadence, int evade)
    {
        var room = LevelFiles.List().First(l => l.Name == "world1-6" && !l.PvP).Arena;
        var w = new CoopWorld(GameplayConfiguration.Current, playerCount: players, arena: room, playRun: true,
            peltastMask: spears, chakramMask: rings);
        var inputs = new CoopInput[players];
        int stages = 0;
        while (!w.RunEnded && w.Tick < 9000)
        {
            for (int i = 0; i < players; i++)
                inputs[i] = AimOrRecover(w, i, tolerance, cadence, evade);
            w.Step(inputs);
            stages |= 1 << w.Boss(Id).Phase;
        }
        Assert.That(stages & 14, Is.EqualTo(14));
        Assert.That(w.Stats.EnemyShots, Is.Positive);
        Assert.That(w.Phase, Is.EqualTo(RunPhase.Victory), $"tick {w.Tick}, HP {w.Actors[Id].Health}");
        Assert.That(w.Sockets.ToArray().Any(s => s.Occupied), Is.False);
    }

    // Follow the core, retrieve loose ammunition when empty and dash into incoming shots.
    // Only submit controls, with normal inventory, damage and party rules.
    private static CoopInput AimOrRecover(CoopWorld w, int player, int tolerance, int cadence, int evade)
    {
        if (w.WaveIntroRemaining > 0) return 0;
        var a = w.Actors[player];
        int x = a.X / Scale, y = a.Y / Scale;
        int dx = w.Actors[Id].X / Scale - x;
        bool ammo = w.UsesChakram(player) ? w.HeldChakrams(player) > 0 : a.Ammo > 0;
        int aim = dx, near = 999;
        foreach (var arrow in w.Arrows)
        {
            if (arrow.Mode is 0 or StoredArrow || w.UsesChakram(player) || w.IsSpear(arrow) != w.UsesPeltast(player))
                continue;
            int dist = Math.Abs(arrow.X / Scale - x) + Math.Abs(arrow.Y / Scale - y + 8);
            if (!ammo && dist < near) (near, aim) = (dist, arrow.X / Scale - x);
            if (arrow.Mode != 1) continue;
            bool threat = w.PeltastMask == 0 ? arrow.Owner >= PlayerCapacity && arrow.Ricochet == 0 :
                (arrow.Owner >= PlayerCapacity || arrow.Ricochet != 0) && arrow.Vy > 0;
            if (threat && dist < evade) return Up | Dodge;
        }
        foreach (var ring in w.Chakrams)
        {
            if (ring.Mode is ChakramMode.Held or ChakramMode.Stored) continue;
            int dist = Math.Abs(ring.X / Scale - x) + Math.Abs(ring.Y / Scale - y + 8);
            if (!ammo && dist < near) (near, aim) = (dist, ring.X / Scale - x);
            if (ring.Mode == ChakramMode.Flying && dist < 26) return Up | Dodge;
        }
        if (near == 0) return Up | Dodge;
        if (a.Aiming != 0) return Up;
        if (ammo && Math.Abs(dx) < tolerance && (w.Tick + player * 3) % cadence == 0) return Shoot | Up;
        return Math.Abs(aim) <= 3 ? 0 : aim > 0 ? Right : Left;
    }
}
