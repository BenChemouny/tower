using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class CollectorTests
{
    // Each row fixes one controller policy before play. No per-attempt search
    // or state edits. Re-run from a lock with exactly the recorded input masks.
    private static IEnumerable<TestCaseData> Parties()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Baseline", "F4", "parties.csv");
        var rows = File.ReadLines(path).Skip(1).Select(row => row.Split(',')).ToArray();
        var names = rows.Select(row => row[0]).ToHashSet();
        if (names.Count != 120 || names.Any(n => n.Length is < 1 or > 4 || n.Any(c => !"BSC".Contains(c))))
            throw new InvalidDataException("Expected every ordered party of one to four bow, spear and Chakram players.");
        foreach (var row in rows)
            yield return new TestCaseData(row[0], int.Parse(row[1]), int.Parse(row[2]), int.Parse(row[3]),
                int.Parse(row[4]), int.Parse(row[6]), int.Parse(row[7]), int.Parse(row[10]));
    }

    [TestCaseSource(nameof(Parties))]
    public void OrderedPartyClearsAndResimulates(string team, int tolerance, int cadence, int evade,
        int ticks, int captures, int returns, int overloads)
    {
        int Mask(char kind) => Enumerable.Range(0, team.Length).Sum(i => team[i] == kind ? 1 << i : 0);
        var room = LevelFiles.List().Single(l => l.Name == "world1-6" && !l.PvP).Arena;
        var w = new CoopWorld(GameplayConfiguration.Current, playerCount: team.Length, arena: room, playRun: true,
            peltastMask: Mask('S'), chakramMask: Mask('C'));
        var controls = new CoopInput[ticks * team.Length];
        int phases = 0, stored = 0, released = 0, large = 0, small = 0, lockTick = 0, contributors = 0;
        byte[] locked = null;
        while (!w.RunEnded && w.Tick < ticks)
        {
            var inputs = controls.AsSpan(w.Tick * team.Length, team.Length);
            for (int i = 0; i < inputs.Length; i++) inputs[i] = AimOrRecover(w, i, tolerance, cadence, evade);
            w.Step(inputs);
            var b = w.Boss(Id);
            phases |= 1 << b.Phase;
            foreach (var cue in w.BossCues)
                switch (cue.Moment)
                {
                    case BossMoment.Capture: stored++; break;
                    case BossMoment.Hit: contributors |= 1 << cue.Source; break;
                    case BossMoment.Lock when locked == null:
                        lockTick = w.Tick;
                        locked = w.InitialSnapshot();
                        break;
                    case BossMoment.Release: released++; break;
                    case BossMoment.Expose:
                        if (b.Overloaded) large++;
                        else small++;
                        break;
                }
        }
        Assert.That(w.Phase, Is.EqualTo(RunPhase.Victory));
        Assert.That(w.Tick, Is.EqualTo(ticks));
        Assert.That(phases & 14, Is.EqualTo(14));
        Assert.That(contributors, Is.EqualTo((1 << team.Length) - 1), "Each player must damage the core.");
        Assert.That((stored, released, large), Is.EqualTo((captures, returns, overloads)));
        Assert.That(large, Is.Positive);
        Assert.That(small, Is.Positive);
        Assert.That(w.Sockets.ToArray().Any(s => s.Occupied), Is.False);
        Assert.That(locked, Is.Not.Null);
        var victory = w.InitialSnapshot();
        w.Load(locked);
        for (int i = lockTick; i < ticks; i++) w.Step(controls.AsSpan(i * team.Length, team.Length));
        Assert.That(w.InitialSnapshot(), Is.EqualTo(victory));
    }
}
