using System;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Session.Playback;

// Absolute pose lookups. A seek, a rollback and a repeated draw of the same
// snapshot must agree even when no intermediate frames have been rendered.
internal static class DawnFist
{
    public static int IdleFrame(int index, bool right) => (index + (right ? 4 : 0)) % 8;

    // Match the simulation's second windup, even partway through a descent.
    public static bool Horizontal(in BossPart hand, int homeY) =>
        hand.Attack is HandAttack.Clap or HandAttack.Sweep && hand.FromY > homeY * Scale;

    public static int Frame(in BossPart hand, int tick, bool across)
    {
        int age = hand.Age(tick);
        int duration = Math.Max(1, hand.Duration);
        int idle = IdleFrame(tick / 7, hand.Role == PartRole.RightHand);
        if (hand.Attack == HandAttack.Offering) return idle;

        // Sweeps and claps start with a downward stroke. Turn at the second warning.
        if (across)
            return hand.Step switch
            {
                PartStep.Warning => 18 + age * 3 / duration,
                PartStep.Pull => age * 2 < duration ? 21 : 22,
                PartStep.Hold => 23,
                PartStep.Sweep or PartStep.Clap => age < 3 || age % 8 >= 4 ? 24 : 25,
                PartStep.Impact => 26,
                PartStep.Recoil => age * 2 < duration ? 27 : 28,
                PartStep.Settle => 28,
                PartStep.Rest when age < 7 => 28,
                PartStep.Rest when age < 13 => 29,
                _ => idle
            };
        return hand.Step switch
        {
            PartStep.Warning => age * 2 < duration ? 8 : 9,
            PartStep.Pull => age * 2 < duration ? 9 : 10,
            PartStep.Hold => 11,
            PartStep.Slam => age * 2 < duration ? 12 : 13,
            PartStep.Impact => 14,
            PartStep.Recoil => age * 2 < duration ? 15 : 16,
            PartStep.Settle => 17,
            _ => idle
        };
    }
}

internal enum OculusFrame { Empty, Occupied, Locked, Exposed, Broken }

internal readonly record struct StoredSprite(int Slot, ProjectileKind Kind, int Source, int X, int Y, bool Flip)
{
    // A spear's tips reach the sides of the circular glass sooner than an arrow's.
    public int Limit => Kind switch { ProjectileKind.Spear => 6, ProjectileKind.Chakram => X == 0 ? 8 : 7, _ => 9 };
    public int Radius => Kind switch { ProjectileKind.Spear => 3, ProjectileKind.Chakram => 5, _ => 2 };
}

internal static class OculusStack
{
    public static int Layout(CoopWorld world, int id, Span<StoredSprite> pile, bool reducedMotion)
    {
        var sockets = world.Sockets;
        int count = 0, generation = world.Boss(id).Generation;
        // A recovered socket can be reused while older weapons are still stored.
        // Let rings sit above the shafts. Within each group use capture time,
        // breaking ties by socket index (including simultaneous preview captures).
        for (int slot = 0; slot < sockets.Length; slot++)
        {
            ref readonly var s = ref sockets[slot];
            if (!s.Occupied || s.Owner != id || s.Generation != generation) continue;
            var weapon = world.Weapon(s.Weapon - 1);
            bool ring = weapon.Kind == ProjectileKind.Chakram;
            int at = count++;
            while (at > 0)
            {
                var previous = pile[at - 1];
                bool previousRing = previous.Kind == ProjectileKind.Chakram;
                if (ring == previousRing ? sockets[previous.Slot].Stored <= s.Stored : ring) break;
                pile[at] = previous;
                at--;
            }
            pile[at] = new(slot, weapon.Kind, weapon.Source, 0, 0, (weapon.Source & 1) != 0);
        }
        if (count == 0) return 0;

        pile = pile[..count];
        bool crowded = !PlaceRows(pile, pairRings: false);
        if (crowded && !PlaceRows(pile, pairRings: true))
            CompressRows(pile);

        if (!reducedMotion && !crowded)
        {
            int releaseAge = RecentRelease(world, id);
            bool simultaneous = count > 1;
            foreach (var item in pile)
                simultaneous &= sockets[item.Slot].Stored == sockets[pile[0].Slot].Stored;
            for (int i = 0; i < count; i++)
            {
                var sprite = pile[i];
                int age = world.ActionTick - sockets[sprite.Slot].Stored;
                // New weapons drop in. The rest fall a few pixels when the
                // bottom shot launches. Never integrate gravity in Draw.
                int lift = age switch { 0 => 9, 1 => 8, 2 => 6, 3 => 4, 4 => 1, 6 or 7 => 1, _ => 0 };
                if (simultaneous) lift = 0;
                if (releaseAge < age) lift = Math.Max(lift, releaseAge switch { 0 => 4, 1 => 3, 2 => 1, 4 => 1, _ => 0 });
                pile[i] = sprite with { Y = Math.Max(-sprite.Limit, sprite.Y - lift) };
            }
        }
        return count;
    }

    // Pack from the floor of the glass. Pair rings only if single rows overflow.
    private static bool PlaceRows(Span<StoredSprite> pile, bool pairRings)
    {
        int bottom = 11;
        bool fits = true;
        for (int i = 0; i < pile.Length; i++)
        {
            var sprite = pile[i];
            bool pair = pairRings && sprite.Kind == ProjectileKind.Chakram && i + 1 < pile.Length;
            int x = sprite.Kind == ProjectileKind.Arrow ? (sprite.Flip ? 1 : -1) : pair ? -5 : 0;
            int y = Math.Min(sprite.Limit, bottom - sprite.Radius);
            bottom = y - sprite.Radius;
            pile[i] = sprite with { X = x, Y = y };
            fits &= y >= -pile[i].Limit;
            if (pair)
            {
                i++;
                pile[i] = pile[i] with { X = 5, Y = y };
            }
        }
        return fits;
    }

    // Only the densest loads need overlapping outlines. Keep each row distinct
    // and preserve the two columns for paired rings.
    private static void CompressRows(Span<StoredSprite> pile)
    {
        int gaps = pile.Length - 1;
        foreach (var sprite in pile)
            if (sprite.Kind == ProjectileKind.Chakram && sprite.X > 0) gaps--;
        int bottom = pile[0].Limit;
        int travel = bottom + pile[^1].Limit;
        int row = 0;
        for (int i = 0; i < pile.Length; i++)
        {
            var sprite = pile[i];
            int y = bottom - (travel * row + gaps / 2) / gaps;
            pile[i] = sprite with { Y = Math.Clamp(y, -sprite.Limit, sprite.Limit) };
            if (sprite.Kind != ProjectileKind.Chakram || sprite.X >= 0) row++;
        }
    }

    private static int RecentRelease(CoopWorld world, int id)
    {
        int age = 99;
        foreach (ref readonly var a in world.Arrows)
            if (a.Mode == 1 && a.Owner == id && a.OwnerGeneration == world.Actors[id].Generation && !a.Ejected)
                age = Math.Min(age, Math.Max(0, a.Age - 1));
        foreach (ref readonly var ring in world.Chakrams)
            if (ring.Mode == ChakramMode.Flying && ring.Controller == id)
                age = Math.Min(age, world.ActionTick - ring.LaunchTick);
        return age;
    }
}
