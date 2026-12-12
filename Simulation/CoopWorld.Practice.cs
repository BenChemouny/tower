using System;

namespace Tower.Simulation;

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
        if (chakrams[0].Mode == ChakramMode.Held)
            chakrams[0] = new Chakram { Energy = ChakramEnergy };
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
