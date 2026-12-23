using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;
using static Tower.Simulation.ArenaPieceKind;

namespace Tower.Headless.Tests;

public sealed partial class CollectorTests
{
    private const int Id = CoopWorld.BellEye;

    private static CoopWorld Room(int players = 1, int spears = 0, int rings = 0, int phase = 1,
        CollectorSettings settings = null, bool safe = true, int reserves = 3, TargetPolicy policy = TargetPolicy.Source, bool legacy = false)
    {
        var t = CollectorSettings.Defaults();
        var arena = new ArenaDefinition([
            new(Player1Spawn, 210, 200, 1, 1), new(Player2Spawn, 260, 200, 1, 1),
            new(Player3Spawn, 140, 200, 1, 1), new(Player4Spawn, 300, 200, 1, 1),
            new(SolidBlock, 0, 200, 420, 40),
            new(Collector, 210, 110, 1, 1) { Boss = BossMode.Collector }
        ], bossSettings: t with
        {
            Collector = settings ?? new(), Hover = t.Hover with { Amplitude = 0, Lift = 0 },
            Targeting = t.Targeting with { Policy = policy }
        });
        var w = new CoopWorld(GameplayConfiguration.Current with { LegacyCollectorExchange = legacy, PracticeSafe = safe, StartBossPhase = phase, Rules = new MatchRules(reserves, 3) },
            arena: LevelFiles.Decode(LevelFiles.Encode(arena)), playerCount: players, peltastMask: spears, chakramMask: rings, playRun: true);
        Advance(w, WaveIntroTicks);
        return w;
    }

    private static void Advance(CoopWorld w, int frames = 1)
    {
        for (int f = 0; f < frames; f++) w.Step([0, 0, 0, 0]);
    }

    private static void Fire(CoopWorld w, int slot = 0, int player = 0, ProjectileKind kind = ProjectileKind.Arrow)
    {
        var a = w.Actors[Id];
        if (kind == ProjectileKind.Chakram)
            w.FixtureChakrams[slot] = new Chakram { Mode = ChakramMode.Flying, Controller = player, Cleared = 1,
                Energy = 5, X = a.X, Y = a.Y + 5 * Scale, Vy = -5 * Scale, IgnoreActor = -1 };
        else
            w.FixtureArrows[slot] = new Arrow { Mode = 1, Kind = kind, OriginalOwner = player, Owner = player,
                OwnerGeneration = w.Actors[player].Generation, Cleared = 1, X = a.X, Y = a.Y + 3 * Scale, Vy = -6 * Scale };
    }

    [TestCase(ProjectileKind.Spear)]
    [TestCase(ProjectileKind.Arrow)]
    [TestCase(ProjectileKind.Chakram)]
    public void PassiveArmorStoresActualSlotAndRestores(ProjectileKind kind)
    {
        bool ring = kind == ProjectileKind.Chakram;
        var w = Room(spears: kind == ProjectileKind.Spear ? 1 : 0, rings: ring ? 1 : 0);
        Fire(w, kind: kind);
        var before = w.InitialSnapshot();
        Advance(w, 5);
        var stored = w.InitialSnapshot();
        var info = w.Weapon(ring ? ArrowCapacity : 0);
        Assert.That((info.Kind, info.Phase, info.Source, info.Controller, info.Possessor),
            Is.EqualTo((kind, WeaponPhase.Stored, 0, -1, Id)));
        Assert.That(w.Boss(Id).Counter, Is.EqualTo(1));
        w.Load(before);
        Advance(w, 5);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(stored));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void NoTargetStillReturnsTheOnlyWeapon(bool ring)
    {
        var w = Room(spears: ring ? 0 : 1, rings: ring ? 1 : 0,
            settings: new() { Deadline = 45, RecoveryTicks = 60 });
        w.FixtureActors[0].Ammo = 0;
        Fire(w, kind: ring ? ProjectileKind.Chakram : ProjectileKind.Spear);
        Advance(w);
        w.FixtureActors[0].ProtectedUntil = 1000;
        var state = w.InitialSnapshot();
        void Recover()
        {
            Advance(w, 46);
            Assert.That(w.Sockets[0].Occupied, Is.False);
            Assert.That(w.Stats.EnemyShots, Is.Zero);
            Assert.That(w.Weapon(ring ? ArrowCapacity : 0).Phase, Is.EqualTo(ring ? WeaponPhase.Exhausted : WeaponPhase.Ejected));
            Advance(w, 75);
            Assert.That(ring ? w.HeldChakrams(0) : w.Actors[0].Ammo, Is.EqualTo(1));
        }
        Recover();
        var after = w.InitialSnapshot();
        w.Load(state);
        Recover();
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }

    [Test]
    public void MixedWeaponsShareOneLanternAndFireInSequenceAfterRestore()
    {
        var w = Room(3, spears: 2, rings: 4, phase: 2);
        w.FixtureCollectorPreview(Id, StoragePreview.Mixed);
        Assert.That(w.Parts.Length, Is.EqualTo(1));
        Assert.That(w.Parts[0].Role, Is.EqualTo(PartRole.Container));
        Assert.That(w.BodyWidth(Id), Is.EqualTo(w.Parts[0].Width));
        var a = w.Actors[Id];
        for (int i = 0; i < 3; i++)
        {
            var s = w.Sockets[i];
            Assert.That(s.Occupied && s.Part == 0, Is.True);
            var pos = w.WeaponPosition(s.Weapon - 1);
            Assert.That((pos.X, pos.Y), Is.EqualTo((a.X, a.Y - LanternMuzzle * Scale)));
            if (i > 0) Assert.That(s.Release - w.Sockets[i - 1].Release, Is.GreaterThanOrEqualTo(w.Tuning.Boss.Collector.ReleaseGap));
        }
        var before = w.InitialSnapshot();
        int frames = w.Sockets[2].Release - w.ActionTick;
        Advance(w, frames);
        Assert.That(w.Stats.EnemyShots, Is.EqualTo(3));
        var after = w.InitialSnapshot();
        w.Load(before);
        Advance(w, frames);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }

    [Test]
    public void DelayedTargetDoesNotCollapseTwoReturnsIntoOneShot()
    {
        var w = Room(phase: 2, settings: new() { Overload = 4 });
        w.FixtureCollectorPreview(Id, StoragePreview.Full);
        w.FixtureActors[0].ProtectedUntil = w.ActionTick + 50;
        Advance(w, 52);
        Assert.That(w.Sockets[0].Target, Is.EqualTo(1));
        int first = w.Sockets[0].Release;
        Advance(w, first - w.ActionTick);
        Assert.That(w.Stats.EnemyShots, Is.EqualTo(1));
        Assert.That(w.Sockets[1].Release - first, Is.GreaterThanOrEqualTo(w.Tuning.Boss.Collector.ReleaseGap));
        Advance(w, w.Sockets[1].Release - first);
        Assert.That(w.Stats.EnemyShots, Is.EqualTo(2));
    }

    [TestCase(-1)]
    [TestCase(1)]
    public void LanternLockFailureDuringStorageEjectsWithoutRearming(int side)
    {
        var w = Room(phase: 2, safe: false);
        Fire(w, kind: ProjectileKind.Spear);
        Advance(w);
        w.FixtureArrows[1] = new Arrow { Owner = 0, Cleared = 1, Mode = 1,
            X = (210 + side * 20) * Scale, Y = 99 * Scale, Vx = -side * 7 * Scale };
        Advance(w);
        Assert.That(w.Parts[0].Health, Is.Zero);
        Assert.That(w.Sockets[0].Occupied, Is.False);
        w.FixtureArrows[0].Vy = 7 * Scale;
        w.FixtureArrows[0].X = w.Actors[0].X;
        Advance(w, 36);
        Assert.That(w.Stats.Hits, Is.Zero);
        Advance(w, w.Tuning.Boss.Collector.RepairTicks - 36);
        Assert.That(w.Parts[0].Health, Is.EqualTo(w.Tuning.Boss.Collector.LockHealth));
        Fire(w, 2);
        Advance(w);
        // Restoring the latch preserves charge. The second capture must actually fire.
        Assert.That(w.Boss(Id).Counter, Is.EqualTo(2));
        Assert.That(w.Weapon(2).Phase, Is.EqualTo(WeaponPhase.Stored));
        w.FixtureActors[0].X = 300 * Scale;
        Advance(w, w.Sockets[0].Release - w.ActionTick);
        Assert.That(w.Boss(Id).Emitter.Step, Is.EqualTo(BossStep.Recover));
        Assert.That(w.Boss(Id).Overloaded, Is.True);
        Assert.That(w.Weapon(2).Phase, Is.EqualTo(WeaponPhase.InFlight));
    }

    [Test]
    public void LastSocketIsReservedInTraversalOrder()
    {
        var w = Room(2);
        Fire(w);
        Fire(w, 1, 1, ProjectileKind.Spear);
        Advance(w);
        Assert.That(w.Sockets[0].Weapon, Is.EqualTo(1));
        Assert.That(w.Weapon(1).Socket, Is.EqualTo(-1));
        Assert.That(w.Arrows[1].Ricochet, Is.Positive);
    }

    [Test]
    public void StoredRingFollowsExchangeOfRecoverySlots()
    {
        var w = Room(2, rings: 3);
        Fire(w, kind: ProjectileKind.Chakram);
        Advance(w);
        w.FixtureChakrams[1] = new Chakram { Mode = ChakramMode.Flying, Energy = 4, Controller = 0, Cleared = 1,
            X = w.Actors[0].X, Y = w.Actors[0].Y - 5 * Scale, IgnoreActor = -1 };
        Advance(w);
        Assert.That(w.HeldChakrams(0), Is.EqualTo(1));
        var info = w.Weapon(ArrowCapacity + 1);
        Assert.That((info.Source, info.RecoveryPlayer, info.Possessor), Is.EqualTo((0, 1, Id)));
        Assert.That(w.Sockets[0].Weapon, Is.EqualTo(ArrowCapacity + 2));
        Assert.That(w.Chakrams[1].Energy, Is.EqualTo(5));
    }
}
