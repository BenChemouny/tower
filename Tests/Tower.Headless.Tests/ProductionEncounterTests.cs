using NUnit.Framework;
using Tower.Diagnostics;
using Tower.Session.Playback;
using Tower.Session.Configuration;
using Tower.Session.Practice;
using Tower.Session.Tools;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public class ProductionEncounterTests
{
    private static LevelFile Room(int room) => LevelFiles.List().Single(l => !l.PvP && l.Name == $"world1-{room}");

    // Run-length encoded 16-bit controller masks. No changes to actors, ammunition, damage or time.
    [Test, Combinatorial]
    public void ClearWithControllers([Values(4, 5, 6)] int room,
        [Values("bow", "spear", "chakram", "duo", "trio", "squad")] string loadout)
    {
        var clip = new EncounterRun(Path.Combine(TestContext.CurrentContext.TestDirectory, "Baseline", "Encounters"), room, loadout);
        var w = clip.World;
        int mask = 0, cycles = 0, phases = 0;
        while (clip.Advance())
        {
            phases |= 1 << w.Boss(BellEye).Phase;
            foreach (ref readonly var part in w.Parts)
                if (part.Attack == HandAttack.Offering) Assert.Fail($"Offering selected at tick {w.Tick}.");
            foreach (var cue in w.BossCues)
            {
                if (cue.Moment != BossMoment.Plate) continue;
                Assert.That(mask & (1 << cue.Detail), Is.Zero);
                mask |= 1 << cue.Detail;
                if (mask == 255) { cycles++; mask = 0; }
            }
        }
        Assert.That(w.Phase, Is.EqualTo(RunPhase.Victory));
        Assert.That(phases & 14, Is.EqualTo(14));
        if (room == 5) Assert.That(w.Stats.Stomps, Is.Positive);
        Assert.That(cycles, Is.EqualTo(room == 5 ? w.Tuning.Boss.Party(w.PlayerCount).Health / 8 : 0));
    }

    [Test, Combinatorial]
    public void LastGapWithControllers([Values("Bow", "Peltast", "Chakram")] string weapon,
        [Values("E", "SE", "S", "SW", "W", "NW", "N", "NE")] string direction)
    {
        string[] compass = ["E", "SE", "S", "SW", "W", "NW", "N", "NE"];
        int sector = Array.IndexOf(compass, direction);
        var tuning = GameplayConfiguration.Current with
        {
            StartBossPhase = 3, PreviewHP = 1, PreviewArmor = 255 ^ (1 << sector)
        };
        var w = new CoopWorld(tuning, arena: Room(5).Arena, playerCount: 1, playRun: true,
            peltastMask: weapon == "Peltast" ? 1 : 0, chakramMask: weapon == "Chakram" ? 1 : 0);
        string path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Baseline", "Encounters", "last-sectors.inputs");
        var film = File.ReadLines(path).Select(line => line.Split(' ')).Single(f => f[0] == weapon && f[1] == direction);
        int hit = -1;
        for (int i = 2; i < film.Length; i += 2)
        {
            int duration = int.Parse(film[i]);
            int mask = int.Parse(film[i + 1]);
            Assert.That(mask, Is.InRange(0, 511));
            for (int j = 0; j < duration; j++)
            {
                w.Step((CoopInput)mask, 0);
                foreach (var cue in w.BossCues)
                    if (cue.Moment == BossMoment.Plate) hit = cue.Detail;
            }
        }
        Assert.That(w.Stats.Stomps, Is.Zero, "The final hit must come from the selected weapon.");
        Assert.That(hit, Is.EqualTo(sector));
        Assert.That(w.Phase, Is.EqualTo(RunPhase.Victory));
    }

    [Test]
    public void BoardARealHammerOnRecoveryAndRideTheLiftAcrossRestore()
    {
        var w = new CoopWorld(GameplayConfiguration.Current, arena: Room(5).Arena, playerCount: 1, playRun: true);
        while (w.Tick < 300 && (w.Parts.Length < 2 || w.Parts[1].Step != PartStep.Warning)) w.Step(0, 0);
        Assert.That(w.Parts[1].Attack, Is.EqualTo(HandAttack.Hammer));
        // Step outside the lock, jump back and dash up-left onto the resting fist.
        for (int i = 0; i < 91; i++)
            w.Step(i switch
            {
                < 17 => CoopInput.Right,
                < 34 => 0,
                < 36 => CoopInput.Left | CoopInput.Jump,
                36 => CoopInput.Left | CoopInput.Up | CoopInput.Dodge,
                < 64 => CoopInput.Left,
                _ => 0
            }, 0);
        Assert.That(w.Parts[1].Step, Is.EqualTo(PartStep.Rest));
        int y = w.Actors[0].Y;
        var rest = w.InitialSnapshot();
        void Ride()
        {
            for (int i = 0; i < 39; i++)
            {
                w.Step(0, 0);
                Assert.That(Math.Abs(w.Actors[0].Y - w.PartSurfaces[1].Y), Is.LessThan(Scale));
            }
        }
        Ride();
        Assert.That(y - w.Actors[0].Y, Is.GreaterThan(50 * Scale));
        Assert.That(w.Stats.Crushed, Is.Zero);
        var lifted = w.InitialSnapshot();
        w.Load(rest);
        Ride();
        Assert.That(w.InitialSnapshot(), Is.EqualTo(lifted));
    }

    [Test]
    public void NextCoreFanChangesAfterEveryPulse()
    {
        var volley = new VolleySettings();
        var ch = new BossChannel();
        ch.Begin(BossStep.Warning, 10, 12);
        Assert.That(EncounterAnimation.NextFan(ch, volley, 12), Is.Zero);
        ch.Begin(BossStep.Fire, 22, 31);
        foreach (var (tick, fan) in new[] { (22, -1), (26, 1), (36, 1), (41, 2), (51, 2), (52, -1) })
            Assert.That(EncounterAnimation.NextFan(ch, volley, tick), Is.EqualTo(fan));
    }

    [Test]
    public void RetryBossResetsTheReachedWaveOnlyFromHostResults()
    {
        var w = new CoopWorld(GameplayConfiguration.Current with { PreviewWave = 2 }, arena: Room(4).Arena, playRun: true, peltastMask: 1, chakramMask: 2);
        for (int i = 0; i < 2; i++) w.FixtureActors[i].Respawn = int.MaxValue;
        for (int i = 0; i <= WaveIntroTicks && !w.RunEnded; i++) w.Step(0, 0);
        Assert.That(w.BossCheckpoint, Is.EqualTo(2));
        w.Step(0, RetryBoss);
        Assert.That(w.Phase, Is.EqualTo(RunPhase.Defeat));
        var before = w.InitialSnapshot();
        int tick = w.Tick;
        w.Step(RetryBoss, 0);
        Assert.That((w.RunStartTick, w.Stats.Wave, w.WaveIntroRemaining), Is.EqualTo((tick + 1, 3, WaveIntroTicks)));
        Assert.That(w.UsesPeltast(0) && w.UsesChakram(1), Is.True);
        var after = w.InitialSnapshot();
        w.Load(before);
        w.Step(RetryBoss, 0);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
        w.Load(before);
        w.Step(RetryRun, 0);
        Assert.That(w.Stats.Wave, Is.EqualTo(1));
    }

    [TestCase(2, 3, HandAttack.Crossing, HandAttack.Sweep)]
    [TestCase(3, 1, HandAttack.Ascension, HandAttack.Hammer)]
    public void CombinationsRequireRealImpactsBeforeTheFollowUp(int phase, int beat, HandAttack first, HandAttack follow)
    {
        var file = Room(5);
        var p = new BossPractice(file, new BossDraft(file.Arena.BossSettings) { Phase = phase, Beat = beat }, 0);
        var windows = p.FirstStroke();
        Assert.That(p.Position, Is.Zero);
        Assert.That(windows.Any(s => s.Hand == 1 && s.Step == PartStep.Delay), Is.True);
        int lift = windows.First(s => s.Hand == 0 && s.Step == PartStep.Lift).Start;
        p.SeekRehearsal(lift, null);
        Assert.That(p.World.Parts[1].Step, Is.EqualTo(PartStep.Lift));
        p.Seek(0);
        bool landed = false, lifted = false, second = false;
        for (int i = 0; i < 260; i++)
        {
            p.Update(0, true);
            var parts = p.World.Parts;
            Assert.That(parts[1].Attack, Is.EqualTo(first));
            landed |= parts[1].Step == PartStep.Impact;
            lifted |= parts[1].Step == PartStep.Lift;
            if (parts[2].Step != PartStep.Idle)
            {
                Assert.That(landed, Is.True);
                Assert.That(parts[2].Attack, Is.EqualTo(follow));
                second = true;
            }
        }
        Assert.That(landed && lifted && second, Is.True);
        var end = p.World.InitialSnapshot();
        p.Seek(91);
        p.Seek(260);
        Assert.That(p.World.InitialSnapshot(), Is.EqualTo(end));
    }

    [Test]
    public void PhaseEditsAndGapPracticeStaySeparate()
    {
        var editor = new LevelEditor(Room(5));
        var draft = new BossDraft(editor.BossSettings) { Phase = 3, PreviewHP = 1, ArmorMask = 191 };
        var order = BossParameter.ColossusPages.Single(page => page.Name == "Attack order").Rows;
        var change = order[0].Adjust(draft, 1);
        Assert.That(order[0].Labels, Does.Not.Contain("Offering"));
        editor.SetBossSettings(change.Settings);
        var file = editor.Draft();
        Assert.That(LevelFiles.Decode(LevelFiles.Encode(file.Arena)).BossSettings, Is.EqualTo(change.Settings));
        Assert.That(change.Settings.Colossus.Sequence(1), Is.EqualTo(draft.Settings.Colossus.Sequence(1)));
        var preview = new BossPractice(file, change, 0);
        Assert.That(preview.World.Parts[0].Armor, Is.EqualTo(191));
        Assert.That(preview.World.Actors[BellEye].Health, Is.EqualTo(1));
        Assert.That(new BossPractice(file, change, 0, fullTest: true).World.Actors[BellEye].Health, Is.EqualTo(8));
        editor.Undo();
        Assert.That(editor.BossSettings, Is.EqualTo(draft.Settings));
        var mixed = new BossDraft(editor.BossSettings)
        {
            Players = 4, Phase = 1, ArmorMask = 1, Partner2 = PracticeWeapon.Peltast, Partner3 = PracticeWeapon.Chakram
        };
        var team = new BossPractice(editor.Draft(), mixed, 0).World;
        Assert.That(team.Actors[BellEye].Health, Is.EqualTo(23));
        Assert.That(team.UsesPeltast(1) && team.UsesChakram(2), Is.True);
        var bell = Room(4);
        var strike = new BossPractice(bell, new BossDraft(bell.Arena.BossSettings) { Phase = 2, SwingStart = 3 }, 2);
        Assert.That(strike.World.Boss(BellEye).Motion.Step, Is.EqualTo(BossStep.Warning));
    }
}
