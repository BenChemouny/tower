using System.Runtime.InteropServices;
using NUnit.Framework;
using Tower.Session;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Simulation;
using static Tower.Simulation.ArenaPieceKind;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed class RevivalTests
{
    private static ArenaDefinition Room() => new([
        new(Player1Spawn, 60, 160, 1, 1), new(Player2Spawn, 108, 160, 1, 1),
        new(Player3Spawn, 290, 160, 1, 1), new(Player4Spawn, 30, 160, 1, 1),
        new(SolidBlock, 0, 160, Width, 10), new(SolidBlock, 160, 80, 10, 80),
        new(FlyingEye, 310, 60, 1, 1, spawnDelayTicks: 2400),
        new(FlyingEye, 320, 60, 1, 1, wave: 1, spawnDelayTicks: 2400)
    ]);

    private static void Hit(CoopWorld world, int id)
    {
        var actor = world.Actors[id];
        world.FixtureBullets[id] = new Bullet
        {
            Owner = FirstFlyer, OriginalOwner = FirstFlyer, Expires = world.ActionTick + 10,
            X = actor.X, Y = actor.Y - 5 * Scale, Vx = Scale, LaunchSpeed = Scale
        };
    }

    private static void Advance(CoopWorld w, int ticks, CoopInput first = 0, CoopInput last = 0)
    {
        for (int i = 0; i < ticks; i++) w.Step([first, 0, 0, last]);
    }

    private static Corpse Body(CoopWorld w) => w.Corpses.ToArray().Single(c =>
        c.Phase != CorpsePhase.None && c.Target == 1);

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(5)]
    [TestCase(12)]
    public void PracticeBowKeepsItsQuiverThroughDeathAndRollback(int arrows)
    {
        var w = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: Room());
        Assert.That(w.Actors[0].Ammo, Is.EqualTo(w.Tuning.Player.StartingArrows));
        Advance(w, WaveIntroTicks);
        w.FixtureActors[0].Ammo = arrows;
        Hit(w, 0);
        Advance(w, 1);
        Assert.That(w.IsTangible(0), Is.False);
        var dead = w.InitialSnapshot();
        Advance(w, w.Tuning.Player.Respawn.DelayTicks);
        Assert.That(w.IsTangible(0), Is.True);
        Assert.That(w.Actors[0].Ammo, Is.EqualTo(arrows));
        var returned = w.InitialSnapshot();
        w.Load(dead);
        Advance(w, w.Tuning.Player.Respawn.DelayTicks);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(returned));
    }

    [TestCase(0, 1)]
    [TestCase(1, 1)]
    [TestCase(6, 6)]
    public void PveTimedReturnOnlyTopsUpAnEmptyBow(int stock, int expected)
    {
        var w = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: Room(), playRun: true);
        Advance(w, 130);
        w.FixtureActors[0].Ammo = stock;
        Hit(w, 0);
        Advance(w, w.Tuning.Player.Respawn.DelayTicks);
        Assert.That(w.Actors[0].Ammo, Is.EqualTo(stock));
        var before = w.InitialSnapshot();
        Advance(w, 1);
        Assert.That(w.IsTangible(0), Is.True);
        Assert.That(w.Actors[0].Ammo, Is.EqualTo(expected));
        Assert.That(w.Stats.Pickups, Is.Zero);
        var after = w.InitialSnapshot();
        w.Load(before);
        Advance(w, 1);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }

    [TestCase(CoopInput.Shoot, 1)]
    [TestCase(CoopInput.ShootAlt, 4)]
    [TestCase(CoopInput.Shoot | CoopInput.ShootAlt, 2)]
    public void PveDeathDropsOneDrawnArrowAcrossRollback(CoopInput buttons, int stock)
    {
        var w = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: Room(), playRun: true);
        Advance(w, 130);
        w.FixtureActors[0].Ammo = stock;
        Hit(w, 0);
        var before = w.InitialSnapshot();
        void DieAndReturn()
        {
            Advance(w, 1, buttons | CoopInput.Right);
            Assert.That(w.IsTangible(0), Is.False);
            Assert.That(w.Actors[0].Ammo, Is.EqualTo(stock - 1));
            Assert.That(w.Stats.Shots, Is.Zero);
            Assert.That(w.Arrows[0].Vx, Is.Negative);
            Assert.That(w.Arrows[0].Kind, Is.EqualTo(ProjectileKind.Arrow));
            Advance(w, w.Tuning.Player.Respawn.DelayTicks);
            Assert.That(w.Actors[0].Ammo, Is.EqualTo(Math.Max(1, stock - 1)));
            Assert.That(w.Arrows.ToArray().Count(a => a.Mode != 0), Is.EqualTo(1));
            Assert.That(w.Arrows[0].Mode, Is.EqualTo(2));
        }
        DieAndReturn();
        var after = w.InitialSnapshot();
        w.Load(before);
        DieAndReturn();
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }

    [Test]
    public void FullProjectilePoolLeavesDrawnArrowInQuiver()
    {
        var w = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: Room(), playRun: true);
        Advance(w, 130);
        Array.Fill(w.FixtureArrows, new Arrow { Mode = 2, X = 200 * Scale, Y = 159 * Scale });
        int stock = w.Actors[0].Ammo;
        Hit(w, 0);
        Advance(w, 1, CoopInput.Shoot);
        Assert.That(w.IsTangible(0), Is.False);
        Assert.That(w.Actors[0].Ammo, Is.EqualTo(stock));
        Assert.That(w.Arrows.ToArray().All(a => a.Mode == 2), Is.True);
    }

    private static CoopWorld PinnedBow(int stock, ProjectileKind kind = ProjectileKind.Arrow)
    {
        var w = new CoopWorld(GameplayConfiguration.Current, arena: Room(), playRun: true);
        Advance(w, 130);
        w.FixtureActors[1].Ammo = stock;
        w.FixtureArrows[0] = new Arrow
        {
            Mode = 1, Kind = kind, Cleared = 1, Owner = GroundEnemy, OriginalOwner = GroundEnemy,
            X = 103 * Scale, Y = 151 * Scale, Vx = 3 * Scale
        };
        Advance(w, 25);
        Assert.That(w.Corpses[0].Phase, Is.EqualTo(CorpsePhase.Attached));
        Assert.That(w.Arrows[0].Mode, Is.EqualTo(2));
        return w;
    }

    [TestCase(0, 1)]
    [TestCase(4, 5)]
    [TestCase(12, 12)]
    public void EmbeddedArrowIsRecoveredOnceBeforeTheMinimum(int stock, int expected)
    {
        var w = PinnedBow(stock);
        var pinned = w.InitialSnapshot();
        Advance(w, 30);
        var resting = w.InitialSnapshot();
        Advance(w, 60);
        Assert.That(w.IsTangible(1), Is.True);
        Assert.That(w.Actors[1].Ammo, Is.EqualTo(expected));
        Assert.That(w.Stats.Pickups, Is.EqualTo(expected - stock));
        Assert.That(w.Arrows[0].Mode, Is.EqualTo(expected == stock ? 2 : 0));
        var after = w.InitialSnapshot();
        w.Load(pinned);
        Advance(w, 30);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(resting));
        w.Load(resting);
        Advance(w, 60);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }

    [Test]
    public void EarlierPickupAndSlotReuseCannotDuplicateAnEmbeddedArrow()
    {
        var w = PinnedBow(2);
        Advance(w, 30);
        Assert.That(w.Corpses[0].Phase, Is.EqualTo(CorpsePhase.Resting));
        w.FixtureActors[0].X = w.Corpses[0].X;
        Advance(w, 1);
        Assert.That(w.Arrows[0].Mode, Is.Zero);
        Assert.That(Body(w).Phase, Is.EqualTo(CorpsePhase.Resting));
        w.FixtureArrows[0] = new Arrow { Mode = 2, X = 250 * Scale, Y = 159 * Scale };
        Advance(w, 60);
        Assert.That(w.Stats.Pickups, Is.EqualTo(1));
        Assert.That(w.Actors[1].Ammo, Is.EqualTo(2));
        Assert.That(w.Arrows[0].Mode, Is.EqualTo(2));
    }

    [Test]
    public void PveBowNeverRecoversAPinningSpear()
    {
        var w = PinnedBow(0, ProjectileKind.Spear);
        Advance(w, 90);
        Assert.That(w.IsTangible(1), Is.True);
        Assert.That(w.Actors[1].Ammo, Is.EqualTo(1));
        Assert.That(w.Stats.Pickups, Is.Zero);
        Assert.That(w.Arrows[0].Mode, Is.EqualTo(2));
    }

    [Test]
    public void FlyingCarrierLeavesTheBodyWithoutGivingItAnArrow()
    {
        var w = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: Room(), playRun: true);
        Advance(w, 130);
        w.FixtureArrows[0] = new Arrow
        {
            Mode = 1, Kind = ProjectileKind.Arrow, Cleared = 1, Owner = GroundEnemy,
            // Carry upward so the shot lands beyond ordinary pickup range of the resting body.
            X = 55 * Scale, Y = 151 * Scale, Vx = 3 * Scale, Vy = -2 * Scale
        };
        Advance(w, 15);
        Assert.That(w.Corpses[0].Phase, Is.EqualTo(CorpsePhase.Attached));
        Advance(w, 21);
        Assert.That(w.Corpses[0].Phase, Is.EqualTo(CorpsePhase.None));
        Assert.That(w.Arrows[0].Mode, Is.EqualTo(1));
        Advance(w, 75);
        Assert.That(w.IsTangible(0), Is.True);
        Assert.That(w.Actors[0].Ammo, Is.EqualTo(w.Tuning.Player.StartingArrows));
        Assert.That(w.Arrows[0].Mode, Is.EqualTo(2));
    }

    [Test]
    public void V72PveStillReturnsEmpty()
    {
        var old = GameplayConfiguration.ReplayTuning("08217F2376694141E9DA09C0C9BE2BF78685CFF9DB4CD13A9F499DCB9114DC9D");
        var w = new CoopWorld(old, solo: true, arena: Room(), playRun: true);
        Advance(w, 130);
        w.FixtureActors[0].Ammo = 0;
        Hit(w, 0);
        Advance(w, old.Player.Respawn.DelayTicks + 1);
        Assert.That(w.IsTangible(0), Is.True);
        Assert.That(w.Actors[0].Ammo, Is.Zero);
    }

    [Test]
    public void V71RecordingStillRefillsTheBowOnReturn()
    {
        var old = GameplayConfiguration.ReplayTuning("DB393BF2637E2DE67099EA4DF9CE53E7E594430D915F403423627ED69E1B31F3");
        var w = new CoopWorld(old, solo: true, arena: Room());
        Advance(w, WaveIntroTicks);
        w.FixtureActors[0].Ammo = 0;
        Hit(w, 0);
        Advance(w, old.Player.Respawn.DelayTicks + 1);
        Assert.That(w.Stats.Respawns, Is.EqualTo(1));
        Assert.That(w.Actors[0].Ammo, Is.EqualTo(old.Player.StartingArrows));
    }

    [Test]
    public void CustomReturnAndReviveSettingsSurviveRollback()
    {
        var player = GameplayConfiguration.Current.Player with
        {
            Respawn = new RespawnTuning
            {
                DelayTicks = 12, ProtectionTicks = 5, ReviveStartDistancePixels = 8,
                ReviveHoldDistancePixels = 12, ReviveHoldTicks = 7,
                RevivedProtectionTicks = 14, ReviverProtectionTicks = 0
            }
        };
        var w = new CoopWorld(GameplayConfiguration.Current with { Player = player, Rules = new MatchRules(1, 3) },
            arena: Room(), playRun: true);
        Advance(w, 130);
        w.FixtureActors[1].Ammo = 6;
        Hit(w, 1);
        Advance(w, 12);
        Assert.That(w.IsTangible(1), Is.False);
        Advance(w, 1);
        Assert.That(w.ProtectionLeft(1), Is.EqualTo(5));
        Assert.That(w.Actors[1].Ammo, Is.EqualTo(6));
        Advance(w, 5);
        w.FixtureActors[1].Ammo = 0;
        Hit(w, 1);
        Advance(w, 105);
        int x = Body(w).X;
        w.FixtureActors[0].X = x - 9 * Scale;
        Advance(w, 1, Give);
        Assert.That(w.GiveProgress(1), Is.Zero);
        w.FixtureActors[0].X = x - 7 * Scale;
        Advance(w, 1, Give);
        Assert.That(w.GiveProgress(1), Is.EqualTo(1));
        w.FixtureActors[0].X = x - 13 * Scale;
        Advance(w, 1, Give);
        Assert.That(w.GiveProgress(1), Is.Zero);
        w.FixtureActors[0].X = x - 7 * Scale;
        Advance(w, 1, Give);
        w.FixtureActors[0].X = x - 11 * Scale;
        Advance(w, 5, Give);
        Assert.That(w.GiveProgress(1), Is.EqualTo(6));
        var before = w.InitialSnapshot();
        Advance(w, 1, Give);
        Assert.That(w.Revives(0), Is.EqualTo(1));
        Assert.That(w.ProtectionLeft(0), Is.Zero);
        Assert.That(w.ProtectionLeft(1), Is.EqualTo(14));
        Assert.That(w.Actors[1].Ammo, Is.EqualTo(1));
        var after = w.InitialSnapshot();
        w.Load(before);
        Advance(w, 1, Give);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }

    private static CoopWorld Down(bool peltast = true)
    {
        var w = new CoopWorld(GameplayConfiguration.Current with { Rules = new MatchRules(1, 3) },
            arena: Room(), playerCount: 4, peltastMask: peltast ? 2 : 0, playRun: true);
        Advance(w, 130);
        w.FixtureActors[1].Ammo = 0;
        Hit(w, 1);
        Advance(w, 91);
        Assert.That(w.ProtectionLeft(1), Is.EqualTo(60));
        Hit(w, 1);
        Advance(w, 60);
        Assert.That(w.Results[1].Deaths, Is.EqualTo(1));
        w.FixtureActors[1].X = 77 * Scale;
        w.FixtureActors[1].Ammo = 0;
        Hit(w, 1);
        Advance(w, 260);
        Assert.That(w.Downed(1), Is.True);
        Assert.That(Body(w).Phase, Is.EqualTo(CorpsePhase.Resting));
        w.FixtureActors[0].X = Body(w).X - 12 * Scale;
        w.FixtureActors[3].X = Body(w).X + 12 * Scale;
        return w;
    }

    [Test]
    public void InterruptedAndContestedGiftsResimulateWithoutDoubleSpending()
    {
        var w = Down();
        Advance(w, 20, Give, Give);
        Assert.That(w.Donor(1), Is.Zero);
        Advance(w, 1);
        Assert.That(w.GiveProgress(1), Is.Zero);
        Advance(w, 1, 0, Give);
        w.FixtureActors[3].X = Body(w).X + 21 * Scale;
        Advance(w, 16, Give, Give);
        Assert.That(w.Donor(1), Is.EqualTo(3));
        Assert.That(w.GiveProgress(1), Is.EqualTo(17));
        w.FixtureActors[3].X = Body(w).X + 25 * Scale;
        Advance(w, 1, 0, Give);
        Assert.That(w.GiveProgress(1), Is.Zero);
        Assert.That(w.RespawnsLeft(3), Is.EqualTo(1));
        Advance(w, 29, Give);
        Assert.That(w.RespawnsLeft(0), Is.EqualTo(1));
        var before = w.InitialSnapshot();
        Hit(w, 0);
        Advance(w, 1, Give);
        Assert.That(w.Revives(0), Is.Zero);
        Assert.That(w.Downed(1), Is.True);
        w.Load(before);
        Advance(w, 1, Give);
        Assert.That(w.Revives(0), Is.EqualTo(1));
        Assert.That(w.Results[0].Deaths, Is.Zero);
        Assert.That(w.RespawnsLeft(0), Is.Zero);
        Assert.That(w.RespawnsLeft(1), Is.Zero);
        Assert.That(w.IsTangible(1) && w.Actors[1].Peltast, Is.True);
        Assert.That(w.Actors[1].Ammo, Is.Zero);
        Assert.That(w.ProtectionLeft(0), Is.EqualTo(30));
        Assert.That(w.ProtectionLeft(1), Is.EqualTo(90));
        var after = w.InitialSnapshot();
        w.Load(before);
        Advance(w, 1, Give);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
        Hit(w, 0);
        Hit(w, 1);
        Advance(w, 30);
        Assert.That(w.IsTangible(0) && w.IsTangible(1), Is.True);
        Hit(w, 0);
        Advance(w, 1);
        Assert.That(w.Downed(0), Is.True);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ClearingTheWaveOnTheLastTickReturnsTeammateForFree(bool peltast)
    {
        var w = Down(peltast);
        Advance(w, w.GiveTicks - 1, Give);
        w.FixtureActors[FirstFlyer].Respawn = int.MaxValue;
        Advance(w, 4, Give);
        Assert.That(w.Stats.Wave, Is.EqualTo(2));
        Assert.That(w.IsTangible(1), Is.True);
        Assert.That(w.Actors[1].Ammo, Is.EqualTo(peltast ? 0 : 1));
        Assert.That(w.RespawnsLeft(1), Is.Zero);
        Assert.That(w.RespawnsLeft(0), Is.EqualTo(1));
        Assert.That(w.Revives(0), Is.Zero);
    }

    [Test]
    public void BodyInWrappingShaftFindsSupportedStart()
    {
        var arena = new ArenaDefinition([
            new(Player1Spawn, 42, 210, 1, 1), new(Player2Spawn, 310, 135, 1, 1),
            new(SolidBlock, 0, 210, 100, 10), new(FlyingEye, 190, 60, 1, 1, spawnDelayTicks: 2400)
        ]);
        var w = new CoopWorld(GameplayConfiguration.Current with { Rules = new MatchRules(1, 3) },
            arena: arena, playRun: true);
        Advance(w, 130);
        Hit(w, 1);
        Advance(w, 160);
        Hit(w, 1);
        Advance(w, 158);
        Assert.That(Body(w).X, Is.EqualTo(42 * Scale));
        Advance(w, w.GiveTicks, Give);
        Assert.That(w.Revives(0), Is.EqualTo(1));
    }

    [TestCase(HorizontalPlatform)]
    [TestCase(VerticalPlatform)]
    public void RescueTravelsOnMovingPlatform(ArenaPieceKind kind)
    {
        var arena = new ArenaDefinition([
            new(Player1Spawn, 40, 210, 1, 1), new(Player2Spawn, 320, 210, 1, 1),
            new(SolidBlock, 0, 210, Width, 10), new(kind, 120, 100, 100, 10, travel: 24),
            new(FlyingEye, 310, 60, 1, 1, spawnDelayTicks: 2400)
        ]);
        var w = new CoopWorld(GameplayConfiguration.Current with { Rules = new MatchRules(1, 3) },
            arena: arena, playRun: true);
        Advance(w, 130);
        Hit(w, 1);
        Advance(w, 160);
        w.FixtureActors[1].X = w.Tiles[0].X + 34 * Scale;
        w.FixtureActors[1].Y = w.Tiles[0].Y;
        Hit(w, 1);
        Advance(w, 110);
        Assert.That(Body(w).Phase, Is.EqualTo(CorpsePhase.Resting));
        int offset = Body(w).X - w.Tiles[0].X;
        for (int i = 0; i < 120; i++)
        {
            Advance(w, 1);
            Assert.That(Body(w).X - w.Tiles[0].X, Is.EqualTo(offset));
            Assert.That(Body(w).Y + 8 * Scale, Is.EqualTo(w.Tiles[0].Y).Within(Scale));
        }
        w.FixtureActors[0].X = Body(w).X - 11 * Scale;
        w.FixtureActors[0].Y = w.Tiles[0].Y;
        var checkpoint = w.InitialSnapshot();
        Advance(w, w.GiveTicks, Give);
        Assert.That(w.Revives(0), Is.EqualTo(1));
        var after = w.InitialSnapshot();
        w.Load(checkpoint);
        Advance(w, w.GiveTicks, Give);
        Assert.That(w.InitialSnapshot(), Is.EqualTo(after));
    }

    [Test]
    public void CanGiveAcrossTheWrapAndRetryClearsGifts()
    {
        var w = new CoopWorld(GameplayConfiguration.Current with { Rules = new MatchRules(1, 3) },
            arena: Room(), playRun: true);
        Advance(w, 130);
        Hit(w, 1);
        Advance(w, 160);
        w.FixtureActors[1].X = 394 * Scale;
        w.FixtureActors[1].Ammo = 1;
        Hit(w, 1);
        Advance(w, 100);
        Assert.That(Body(w).X / Scale, Is.GreaterThan(410));
        w.FixtureActors[0].X = 6 * Scale;
        Advance(w, w.GiveTicks, Give);
        Assert.That(w.Revives(0), Is.EqualTo(1));
        Assert.That(w.Actors[1].Ammo, Is.EqualTo(1));
        Advance(w, 90);
        Hit(w, 0);
        Hit(w, 1);
        Advance(w, 1);
        Assert.That(w.Phase, Is.EqualTo(RunPhase.Defeat));
        Advance(w, 1, RetryRun);
        Assert.That(w.Actors[1].Ammo, Is.EqualTo(w.Tuning.Player.StartingArrows));
        Assert.That(w.Revives(0), Is.Zero);
        Assert.That(w.RespawnsLeft(0), Is.EqualTo(1));
        Assert.That(w.ProtectionLeft(1), Is.Zero);
    }

    [Test]
    public void PreviousRulesKeepOldSnapshotAndReturnAtStartWithoutProtection()
    {
        var w = new CoopWorld(GameplayConfiguration.Current with { LegacyNoGifts = true }, arena: Room(), playRun: true);
        Assert.That(w.SnapshotSize, Is.EqualTo(18_996));
        Assert.That(w.CanGive, Is.False);
        Advance(w, 130);
        Hit(w, 1);
        Advance(w, 91);
        Assert.That(w.Actors[1].X, Is.EqualTo(108 * Scale));
        Assert.That(w.ProtectionLeft(1), Is.Zero);
    }

    // Both peers use only ordinary controller inputs. P1's two arrows carry P2
    // into the wall, then the second controller on the guest runs over to give.
    private static CoopInput Host(int tick) => tick is >= 140 and < 148 or >= 330 and < 338
        ? CoopInput.Right | CoopInput.Shoot : 0;
    private static ulong Guest(CoopWorld w) => w.Tick < 395 ? 0 :
        (ulong)(w.Actors[3].X < 138 * Scale ? CoopInput.Right : Give) << 48;

    private static void Check(CoopWorld w)
    {
        Assert.That(w.Results[1].Deaths, Is.EqualTo(2));
        Assert.That(w.Revives(3), Is.EqualTo(1),
            $"P4 at {w.Actors[3].X / Scale}, P2 at {w.Actors[1].X / Scale}, body {string.Join(',', w.Corpses.ToArray().Where(c => c.Phase != CorpsePhase.None).Select(c => c.X / Scale))}");
        Assert.That(w.IsTangible(1), Is.True);
        Assert.That(w.RespawnsLeft(1) + w.RespawnsLeft(3), Is.Zero);
        // P2 recovers the first pin. Either P2 or the approaching donor can take the second.
        Assert.That(w.Actors[1].Ammo, Is.GreaterThan(w.Tuning.Player.StartingArrows));
        Assert.That(w.Actors[1].Ammo + w.Actors[3].Ammo, Is.EqualTo(2 * w.Tuning.Player.StartingArrows + 2));
    }

    [Test]
    public void LocalFourPlayerGift()
    {
        using var s = new SessionController(null, null);
        s.OpenPractice(level: new LevelFile("test", "gift", Room()), players: 4, playRun: true, rules: new MatchRules(1, 3));
        for (int i = 0; i < 600; i++) s.Update(Host(s.World.Tick), Guest(s.World));
        Check(s.World);
    }

    [Test]
    public void CrossPeerGiftSurvivesTwoPlusTwoRollbackAndReplay()
    {
        if (!NativeLibrary.TryLoad("tower_gekko", typeof(GekkoSession).Assembly, null, out var lib))
            Assert.Ignore("Build the native rollback bridge and put it on the library path.");
        NativeLibrary.Free(lib);
        var a = new RelayTests.Wire();
        var b = new RelayTests.Wire { Other = a };
        a.Other = b;
        ulong[] owners = [1, 1, 2, 2];
        var rules = new MatchRules(1, 3);
        using var host = GekkoSession.ConnectRoster(0, owners, new Dictionary<ulong, IRollbackTransport> { [2] = a },
            true, 1, 12, Room(), rules: rules);
        using var guest = GekkoSession.ConnectRoster(2, owners, new Dictionary<ulong, IRollbackTransport> { [1] = b },
            false, 1, 12, Room(), rules: rules);
        var left = new Dictionary<int, byte[]>();
        var right = new Dictionary<int, byte[]>();
        for (int clock = 0; clock < 2600 && Math.Min(host.ConfirmedTick, guest.ConfirmedTick) < 600; clock++)
        {
            a.Clock = b.Clock = clock;
            host.Update(Host(host.World.Tick), (f, bytes) => left[f] = bytes.ToArray());
            guest.Update(0, (f, bytes) => right[f] = bytes.ToArray(), additionalInputs: Guest(guest.World));
            Assert.That(host.Failure ?? guest.Failure, Is.Null);
            if (!host.Connected || !guest.Connected) Thread.Sleep(1);
        }
        Check(host.World);
        Check(guest.World);
        Assert.That(host.Stats.Rollbacks, Is.Positive);
        for (int f = 0; f < 600; f++)
            Assert.That(left[f].AsSpan().SequenceEqual(right[f]), Is.True, $"frame {f}");
        using var replay = GekkoSession.Replay(host.FinishRecording());
        for (int i = 0; i < 900 && !replay.Finished; i++)
            replay.Update(0, (f, bytes) => Assert.That(left[f].AsSpan().SequenceEqual(bytes), Is.True, $"replay {f}"));
        Assert.That(replay.Finished, Is.True);
        Check(replay.World);
    }
}
