using System;

namespace Tower.Simulation;

internal enum BossPreviewMode { Level, Bell, Hand, Classic }

internal enum PracticeWeapon { Bow, Peltast, Chakram }

public sealed partial class CoopWorld
{
    // Practice setup is explicit and separate from the online input timeline.
    internal static CoopWorld CreateGuardPractice(GameplayTuning tuning, ArenaDefinition arena)
    {
        var world = new CoopWorld(tuning, arena: arena, playerCount: 2, peltastMask: 1);
        world.actors[0].Ammo = 0;
        return world;
    }

    internal static CoopWorld CreateRevivePractice(GameplayTuning tuning, ArenaDefinition arena, bool rescueOnly)
    {
        var world = new CoopWorld(tuning with { Rules = new MatchRules(1, 3) }, arena: arena, playRun: true);
        // Skip the slow intro and keep one wave slot pending so there is no
        // enemy pressure, wave clear or free return while practising a rescue.
        world.counters.WaveIntroUntil = 0;
        world.actors[FirstFlyer].SpawnStart = world.actors[FirstFlyer].SpawnUntil = int.MaxValue;
        if (rescueOnly)
        {
            world.results[1].Deaths = 1;
            world.Step(0, 0);
            world.Hurt(1);
            // Let the ordinary defeat pose land before control passes to P1.
            for (int i = 0; i < 75; i++) world.Step(0, 0);
        }
        return world;
    }

    internal void HitPracticePartner() => Hurt(1);

    // Solo Playground edits happen between ticks. Live projectiles keep their
    // type, controller and support until they are collected or expire.
    internal PracticeWeapon EquippedWeapon => (PracticeWeapon)actors[0].PatrolX;

    internal void EquipPracticeWeapon(PracticeWeapon weapon, int ammo)
    {
        if (!Solo) throw new InvalidOperationException("Weapon changes require solo practice.");
        ref var player = ref actors[0];
        player.PatrolX = (int)weapon;
        player.Ammo = ammo;
        player.Aiming = 0;
        player.Pressed &= ~(int)ShootButtons;
        introInputs[0] &= ~(int)ShootButtons;
        ClearDashShot(ref player);
        guards[0].Until = 0;
        for (int slot = 0; slot < ConfiguredRingSlots; slot += PlayerCapacity)
            if (chakrams[slot].Mode == ChakramMode.Held)
                chakrams[slot] = new Chakram { Energy = ChakramEnergy };
    }

    internal void LaunchPracticeArrow(int x, int y, int direction)
    {
        int slot = Array.FindIndex(arrows, arrow => arrow.Mode == 0);
        if (slot < 0)
            return;
        arrows[slot] = new Arrow
        {
            Mode = 1, Kind = ProjectileKind.Arrow, Owner = GroundEnemy, OriginalOwner = GroundEnemy, Cleared = 1,
            X = x * Scale, Y = y * Scale,
            Vx = direction * Tuning.Arrows.ArrowLaunchSpeed * Scale / 60
        };
    }
}
