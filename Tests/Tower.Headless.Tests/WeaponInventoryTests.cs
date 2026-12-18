using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Practice;
using Tower.Simulation;
using static Tower.Simulation.ArenaPieceKind;
using static Tower.Simulation.CoopInput;
using static Tower.Simulation.CoopWorld;

namespace Tower.Headless.Tests;

public sealed class WeaponInventoryTests
{
    private static readonly ArenaDefinition room = new([
        new(Player1Spawn, 40, 160, 1, 1), new(Player2Spawn, 280, 160, 1, 1),
        new(Player3Spawn, 140, 160, 1, 1), new(Player4Spawn, 370, 160, 1, 1),
        new(OneWayPlatform, 0, 160, 420, 10)
    ], wavesEnabled: false);

    private static GameplayTuning Inventory(int spears, int rings)
    {
        var current = GameplayConfiguration.Current;
        return current with
        {
            Peltast = current.Peltast with { InventoryCapacity = spears },
            Chakram = current.Chakram with { InventoryCapacity = rings }
        };
    }

    [Test]
    public void CapacityIsBoundedAndNegotiatedPerWeapon()
    {
        Assert.Throws<InvalidDataException>(() => GameplayConfiguration.ValidateCapacity(0, "peltast.json"));
        Assert.Throws<InvalidDataException>(() => GameplayConfiguration.ValidateCapacity(4, "chakram.json"));
        var tuning = Inventory(1, 1);
        var fields = new GameplayFingerprint(StateVersion, Width, Height, tuning)
            { Peltast = tuning.Peltast, Chakram = tuning.Chakram };
        string original = GameplayFingerprint.Hash(fields);
        Assert.That(GameplayFingerprint.Hash(fields with { Peltast = Inventory(2, 1).Peltast }), Is.Not.EqualTo(original));
        Assert.That(GameplayFingerprint.Hash(fields with { Chakram = Inventory(1, 3).Chakram }), Is.Not.EqualTo(original));
        var legacy = GameplayConfiguration.ReplayTuning("E3EF5D3B2490653A48F2D6BB7DFFD0D55D1FA710692D4A8BADA49DBA11DA1CC4");
        var old = new CoopWorld(legacy, arena: room, peltastMask: 1, chakramMask: 2);
        Assert.That((old.SnapshotSize, old.Actors[0].Ammo, old.HeldChakrams(1)), Is.EqualTo((19_108, 1, 1)));
    }

    [TestCase(3, 2)]
    [TestCase(2, 3)]
    public void IndependentLimitsSurviveRespawnAndSpearPickup(int spears, int rings)
    {
        var world = new CoopWorld(Inventory(spears, rings), arena: room, peltastMask: 1, chakramMask: 2);
        Assert.That((world.Actors[0].Ammo, world.HeldChakrams(1)), Is.EqualTo((spears, rings)));
        world.Step(Shoot | Right, ShootAlt | Left);
        world.Step(0, 0, false);
        world.FixtureActors[0].Respawn = world.FixtureActors[1].Respawn = 1;
        world.Step(0, 0);
        Assert.That(world.Stats.Respawns, Is.EqualTo(2));
        Assert.That((world.Actors[0].Ammo, world.HeldChakrams(1)), Is.EqualTo((spears - 1, rings - 1)));
        var p = world.Actors[0];
        var pickup = new Arrow { Mode = 2, Rest = 12, Kind = ProjectileKind.Spear, X = p.X, Y = p.Y - 4 * Scale };
        world.FixtureArrows[0] = world.FixtureArrows[1] = pickup;
        world.Step(0, 0);
        Assert.That(world.Actors[0].Ammo, Is.EqualTo(spears));
        Assert.That(world.Stats.Pickups, Is.EqualTo(1));
    }

    [Test]
    public void TwelveLiveRingsRestoreAndResimulateInSlotOrder()
    {
        var world = new CoopWorld(Inventory(1, 3), arena: room, playerCount: 4, chakramMask: 15);
        var inputs = new CoopInput[4];
        for (int shot = 0; shot < 4; shot++)
        {
            Array.Fill(inputs, Up | (shot % 2 == 0 ? Shoot : ShootAlt));
            world.Step(inputs);
            Array.Clear(inputs);
            world.Step(inputs);
            for (int id = 0; id < 4; id++)
                Assert.That(world.HeldChakrams(id), Is.EqualTo(Math.Max(0, 2 - shot)));
        }
        Assert.That(world.Stats.Shots, Is.EqualTo(12));
        for (int slot = 0; slot < 12; slot++)
        {
            var ring = world.Chakrams[slot];
            Assert.That((ring.Mode, ring.Controller), Is.EqualTo((ChakramMode.Flying, slot % 4)));
        }
        var restored = new CoopWorld(world.Tuning, arena: room, playerCount: 4);
        restored.Load(world.InitialSnapshot());
        for (int i = 0; i < 85; i++)
        {
            world.Step(inputs);
            restored.Step(inputs);
            Assert.That(restored.InitialSnapshot(), Is.EqualTo(world.InitialSnapshot()));
        }
        Assert.That(world.Stats.Catches, Is.EqualTo(12));
    }

    [Test]
    public void RecoveryDuringAimKeepsTheWindupAndFillsOnlyOneSlot()
    {
        var world = new CoopWorld(Inventory(1, 3), solo: true, arena: room, chakramMask: 1);
        world.Step(Shoot | Right, 0);
        world.Step(0, 0);
        world.Step(ShootAlt | Left, 0);
        int aim = world.ActionTick;
        world.FixtureChakrams[0] = world.Chakrams[0] with { X = world.Actors[0].X, Cleared = 1 };
        world.Step(ShootAlt | Left, 0);
        Assert.That(world.HeldChakrams(0), Is.EqualTo(3));
        Assert.That(world.Chakrams[world.AimedChakram(0)].AimStart, Is.EqualTo(aim));
        world.Step(0, 0);
        Assert.That(world.Chakrams[4].Vx, Is.Negative);
        Assert.That(world.HeldChakrams(0), Is.EqualTo(2));
    }

    [Test]
    public void PlaygroundSwitchKeepsPartialInventories()
    {
        var tools = new PlaygroundTools();
        var world = new CoopWorld(Inventory(3, 2), arena: room, solo: true);
        tools.ResetWeapons(world);
        tools.SwitchWeapon(world, PracticeWeapon.Peltast);
        world.Step(Left | Shoot, 0);
        world.Step(0, 0);
        tools.SwitchWeapon(world, PracticeWeapon.Chakram);
        world.Step(Right | ShootAlt, 0);
        world.Step(0, 0);
        tools.SwitchWeapon(world, PracticeWeapon.Peltast);
        Assert.That(world.Actors[0].Ammo, Is.EqualTo(2));
        tools.SwitchWeapon(world, PracticeWeapon.Chakram);
        Assert.That(world.HeldChakrams(0), Is.EqualTo(1));
    }
}
