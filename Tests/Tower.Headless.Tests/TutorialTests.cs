using NUnit.Framework;
using Tower.Session;
using Tower.Session.Configuration;
using Tower.Session.Practice;
using Tower.Simulation;
using static Tower.Session.Practice.TutorialLesson.Goal;
using static Tower.Simulation.CoopInput;

namespace Tower.Headless.Tests;

public sealed class TutorialTests
{
    private SessionController session;
    private TutorialLesson Lesson => session.Tutorial;
    private CoopWorld World => session.World;

    [SetUp]
    public void SetUp() => session = new SessionController(null, null);

    [TearDown]
    public void TearDown() => session.Dispose();

    private void Open(TutorialKind kind)
    {
        var file = LevelFiles.List(includeStudies: true).Single(f => f.Tutorial == kind);
        Assert.That(file.Problem, Is.Null);
        session.OpenPractice(playground: true, level: file);
        Assert.That(session.CanChangeWeapon || session.CanSpawn(SpawnArcher), Is.False);
    }

    private void Hold(CoopInput input, int ticks)
    {
        for (int i = 0; i < ticks; i++) session.Update(input);
    }

    private void Until(TutorialLesson.Goal goal, CoopInput input = 0, int timeout = 240)
    {
        for (int i = 0; i < timeout && Lesson.Current != goal; i++) session.Update(input);
        var player = World.Actors[0];
        Assert.That(Lesson.Current, Is.EqualTo(goal),
            $"tick {World.Tick}, pos {player.X / 256},{player.Y / 256}, ammo {player.Ammo}, aim {player.Aiming}, shots {World.Stats.Shots}, pickups {World.Stats.Pickups}, marker {Lesson.Marker}");
    }

    [Test]
    public void StudiesOnlyAndEditable()
    {
        Assert.That(LevelFiles.List().Any(f => f.Tutorial != TutorialKind.None), Is.False);
        var files = LevelFiles.List(includeStudies: true).Where(f => f.World == LevelFiles.Tutorials);
        Assert.That(files.Select(f => f.Tutorial), Is.EqualTo(new[] { TutorialKind.Basics, TutorialKind.Bow, TutorialKind.Peltast, TutorialKind.Chakram }));
        var root = Directory.CreateTempSubdirectory();
        try
        {
            foreach (var file in files)
            {
                Assert.That(file.Problem, Is.Null);
                Assert.That(LevelFiles.Save(file, root.FullName), Is.EqualTo(Path.Combine(root.FullName, "studies", "tutorials", file.Name + ".json")));
            }
            Assert.That(LevelFiles.List(root.FullName, true).Select(f => f.Tutorial), Is.EqualTo(files.Select(f => f.Tutorial)));
        }
        finally { root.Delete(true); }
    }

    [Test]
    public void BasicsRequireMovementFirePickupAndAnUninterruptedRescue()
    {
        Open(TutorialKind.Basics);
        Hold(Shoot | CoopInput.Jump | CoopInput.Dodge | CoopWorld.Give, 60);
        Assert.That(Lesson.Current, Is.EqualTo(Walk));
        Assert.That(World.Downed(1), Is.True);
        Until(TutorialLesson.Goal.Jump, Right);
        Until(TutorialLesson.Goal.Dodge, CoopInput.Jump);
        Hold(0, 50);
        Until(AimLeft, Right | DodgeAlt);
        Hold(0, 45);
        Hold(ShootAlt | Left, 16);
        Assert.That(Lesson.Aiming, Is.True);
        Assert.That(Lesson.Current, Is.EqualTo(AimLeft));
        Until(RecoverArrow);
        Until(Rescue, Left);
        for (int i = 0; i < 300 && !Lesson.InRange; i++) session.Update(Right);
        Assert.That(Lesson.InRange, Is.True);
        Hold(CoopWorld.Give, World.GiveTicks / 2);
        Assert.That(World.GiveProgress(1), Is.Positive);
        Hold(0, 3);
        Assert.That(World.GiveProgress(1), Is.Zero);
        Until(Complete, CoopWorld.Give);
        Assert.That(World.Revives(0), Is.EqualTo(1));
        Assert.That(World.RespawnsLeft(0), Is.Zero);
        session.ResetPractice();
        Assert.That(Lesson.Current, Is.EqualTo(Walk));
        Assert.That(World.Downed(1), Is.True);
        session.Leave();
        Assert.That(session.Tutorial, Is.Null);
    }

    [Test]
    public void BowBreaksTargetCollectsAndCatches()
    {
        Open(TutorialKind.Bow);
        for (int i = 0; i < 3; i++)
        {
            Hold(Right | (i % 2 == 0 ? Shoot : ShootAlt), 9);
            Hold(0, 40);
        }
        Until(CollectVolley);
        Assert.That(World.Stats.BrokenTiles, Is.EqualTo(1));
        Until(CatchArrow, Right);
        Hold(Right, 120);
        Until(Complete, Right | CoopInput.Dodge);
        Assert.That(World.Stats.Catches, Is.EqualTo(1));
    }

    [Test]
    public void PeltastMustKeepGuardThroughRelease()
    {
        Open(TutorialKind.Peltast);
        Assert.That(World.UsesPeltast(0), Is.True);
        Until(DoubleGuard, Right | Shoot);
        Until(ThrowSpear, Shoot | ShootAlt);
        session.Update(0);
        Assert.That(Lesson.Retrying, Is.True);
        Until(Guard);
        Until(DoubleGuard, Right | ShootAlt);
        Until(ThrowSpear, Shoot | ShootAlt);
        Until(RecoverSpear, ShootAlt);
        Hold(ShootAlt, 12);
        Assert.That(World.Actors[0].Aiming, Is.Not.Zero);
        Hold(0, 65);
        Assert.That(World.Stats.BrokenTiles, Is.EqualTo(1));
        Until(Complete, Right);
        Assert.That(World.Stats.Pickups, Is.EqualTo(1));
    }

    [Test]
    public void RingBouncesReturnsAndCanBeRecoveredAfterASecondThrow()
    {
        Open(TutorialKind.Chakram);
        Assert.That(World.UsesChakram(0), Is.True);
        Hold(Right | Shoot, 15);
        Until(Bank);
        Until(Return);
        Until(Diagonal);
        Hold(Up | Right | ShootAlt, 15);
        Until(RecoverRing);
        Hold(0, 560);
        Assert.That(Lesson.Current, Is.EqualTo(RecoverRing));
        Assert.That(World.Chakrams[0].Mode, Is.EqualTo(CoopWorld.ChakramMode.Exhausted));
        Until(Complete, World.Chakrams[0].X > World.Actors[0].X ? Right : Left);
        Assert.That(World.Stats.Catches, Is.EqualTo(2));
    }
}
