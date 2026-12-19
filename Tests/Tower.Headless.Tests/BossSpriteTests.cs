using NUnit.Framework;
using Tower.Session.Playback;
using Tower.Session.Practice;
using Tower.Session.Tools;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed partial class CollectorTests
{
    private static StoredSprite[] Stack(CoopWorld world, bool reducedMotion = false)
    {
        var pile = new StoredSprite[SocketCapacity];
        return pile[..OculusStack.Layout(world, Id, pile, reducedMotion)];
    }

    [Test]
    public void OculusRebuildsMixedPileAfterRollbackAndRelease()
    {
        var w = Room(4, spears: 2, rings: 4, phase: 2);
        Fire(w);
        Advance(w, 7);
        var snapshot = w.InitialSnapshot();
        var first = Stack(w);
        Assert.That(first, Has.Length.EqualTo(1));
        void Capture()
        {
            Fire(w, 2, 2, ProjectileKind.Chakram);
            Advance(w, 5);
            Fire(w, 1, 1, ProjectileKind.Spear);
            Advance(w, 5);
            Fire(w, 3, 3);
            Advance(w, 2);
        }

        Capture();
        var all = Stack(w);
        Assert.That(all.Select(s => s.Source), Is.EqualTo(new[] { 0, 1, 3, 2 }));
        Assert.That(all.Select(s => s.Kind), Is.EqualTo(new[]
            { ProjectileKind.Arrow, ProjectileKind.Spear, ProjectileKind.Arrow, ProjectileKind.Chakram }));
        Advance(w, 65);
        var released = Stack(w);
        Assert.That(released.Length, Is.LessThan(all.Length));
        w.Load(snapshot);
        Assert.That(Stack(w), Is.EqualTo(first));
        Capture();
        Assert.That(Stack(w), Is.EqualTo(all));
        Advance(w, 65);
        Assert.That(Stack(w), Is.EqualTo(released));
    }

    [Test]
    public void CrowdedOculusPairsRingsAndKeepsLongSpearsInsideGlass()
    {
        var rings = Room(4, rings: 15, phase: 2);
        for (int i = 0; i < 4; i++)
        {
            Fire(rings, i, i, ProjectileKind.Chakram);
            Advance(rings, 4);
        }
        var paired = Stack(rings);
        Assert.That(paired.Select(p => p.X), Is.EqualTo(new[] { -5, 5, -5, 5 }));
        Assert.That(paired.Select(p => p.Y).Distinct().Count(), Is.EqualTo(2));

        var spears = Room(4, spears: 15, phase: 2, settings: new() { Capacity = 3, Overload = 4 });
        for (int i = 0; i < 6; i++)
        {
            Fire(spears, i, i % 4, ProjectileKind.Spear);
            Advance(spears, 4);
            foreach (var item in Stack(spears, true))
                Assert.That(item.Y, Is.InRange(-6, 6));
        }
        Assert.That(Stack(spears).Select(p => p.Y).Distinct().Count(), Is.EqualTo(6));
    }

    [TestCase(true, 4)]
    [TestCase(false, 6)]
    public void EditorSeekRestoresEveryOculusWeapon(bool mixed, int count)
    {
        var file = LevelEditor.NewBossLevel("world1", "world1-6", BossMode.Collector);
        var draft = new BossDraft(file.Arena.BossSettings) { Storage = mixed ? StoragePreview.Mixed : StoragePreview.Full, Players = 4 };
        draft = draft.WithRack(draft.Rack with { Capacity = 6 });
        var editor = new LevelEditor(file);
        editor.SetBossSettings(draft.Settings);
        var preview = new BossPractice(editor.Draft(), draft, 0);
        var w = preview.World;
        var pile = Stack(w);
        Assert.That(pile, Has.Length.EqualTo(count));
        Assert.That(pile.Select(s => (s.X, s.Y)).Distinct().Count(), Is.EqualTo(count));
        Assert.That(pile.Select(s => s.Source).Distinct().Count(), Is.EqualTo(4));
        Assert.That(Stack(w, true), Is.EqualTo(pile));
        for (int i = 0; i < 100; i++) preview.Update(0, true);
        var later = Stack(w);
        Assert.That(later.Length, Is.LessThan(count));
        preview.Seek(0);
        Assert.That(Stack(w), Is.EqualTo(pile));
        preview.Seek(100);
        Assert.That(Stack(w), Is.EqualTo(later));
    }
}

public sealed partial class ColossusTests
{
    [TestCase(HandAttack.Hammer)]
    [TestCase(HandAttack.Sweep)]
    [TestCase(HandAttack.Clap)]
    public void DawnFistFollowsTheStrokeAcrossEditorSeeks(HandAttack attack)
    {
        var editor = new LevelEditor(LevelEditor.NewBossLevel("world1", "world1-5", BossMode.Colossus));
        var settings = editor.BossSettings;
        editor.SetBossSettings(settings with { Colossus = settings.Colossus with { Second = attack, SecondHand = LeadHand.Left } });
        var preview = new BossPractice(editor.Draft(), new BossDraft(editor.BossSettings) { Beat = 2 }, 0);
        var w = preview.World;
        int Pose()
        {
            var hand = w.Parts[1];
            return DawnFist.Frame(hand, w.ActionTick, DawnFist.Horizontal(hand, w.Tuning.Boss.Colossus.HomeY));
        }
        var poses = new int[210];
        for (int t = 0; t < poses.Length; t++)
        {
            poses[t] = Pose();
            preview.Update(0, true);
        }
        Assert.That(poses, Does.Contain(12));
        Assert.That(poses, Does.Contain(13));
        Assert.That(poses, Does.Contain(attack == HandAttack.Hammer ? 14 : 26));
        if (attack != HandAttack.Hammer) Assert.That(poses, Does.Contain(24));
        for (int t = poses.Length - 1; t >= 0; t -= 5)
        {
            preview.Seek(t);
            Assert.That(Pose(), Is.EqualTo(poses[t]), $"Frame {t}");
        }
    }
}
