using System;
using System.Runtime.InteropServices;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    public const int StoredArrow = 4, SocketCapacity = 6;
    // A weapon ID is an index in the combined arrow/ring space. Links and socket
    // references are one-based on the wire so a cleared record owns nothing.
    [StructLayout(LayoutKind.Sequential)]
    private struct WeaponLink
    {
        public int Socket, Launcher, RecoverAt;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WeaponSocket
    {
        public int Weapon, Part, Owner, Generation, Stored, Release, Deadline, Target, LockX, LockY;
        public readonly bool Occupied => Weapon != 0;
    }

    public enum WeaponPhase { Empty, Held, InFlight, Resting, Pending, Stored, Exhausted, Ejected }
    public readonly record struct WeaponInfo(ProjectileKind Kind, WeaponPhase Phase, int Source,
        int Controller, int Possessor, int RecoveryPlayer, int Launcher, int Support, int Socket);

    private readonly WeaponLink[] links = new WeaponLink[ArrowCapacity + RingSlots];
    private readonly WeaponSocket[] sockets = new WeaponSocket[SocketCapacity];
    public ReadOnlySpan<WeaponSocket> Sockets => sockets;

    public WeaponInfo Weapon(int index)
    {
        var link = links[index];
        int holder = link.Socket == 0 ? -1 : sockets[link.Socket - 1].Owner;
        if (index >= ArrowCapacity)
        {
            int slot = index - ArrowCapacity, owner = ChakramOwner(slot);
            var r = chakrams[slot];
            var phase = r.Mode switch
            {
                ChakramMode.Stored => WeaponPhase.Stored,
                ChakramMode.Exhausted => WeaponPhase.Exhausted,
                ChakramMode.Flying => WeaponPhase.InFlight,
                _ => UsesChakram(owner) && slot < ConfiguredRingSlots ? WeaponPhase.Held : WeaponPhase.Empty
            };
            return new(ProjectileKind.Chakram, phase, ChakramThrower(slot),
                r.Mode == ChakramMode.Flying ? r.Controller : -1, phase == WeaponPhase.Held ? owner : holder,
                owner, link.Launcher == 0 ? ChakramThrower(slot) : link.Launcher - 1,
                chakramSupports[slot].Slot - 1, link.Socket - 1);
        }
        var a = arrows[index];
        var state = a.Mode switch
        {
            StoredArrow => WeaponPhase.Stored, 3 => WeaponPhase.Pending, 2 => WeaponPhase.Resting,
            1 => a.Ejected ? WeaponPhase.Ejected : WeaponPhase.InFlight, _ => WeaponPhase.Empty
        };
        // Arrow/spear pickup depends on compatible inventory, never a recovery slot.
        return new(IsSpear(a) ? ProjectileKind.Spear : ProjectileKind.Arrow, state, a.OriginalOwner,
            link.Socket == 0 && a.Mode != 0 ? a.Owner : -1, holder, -1,
            link.Launcher == 0 ? a.OriginalOwner : link.Launcher - 1, a.SupportTile - 1, link.Socket - 1);
    }

    private const int SafeReturn = 5, CoreReturn = 7;

    private void TransferRingLink(int incoming, int destination)
    {
        ref var link = ref links[ArrowCapacity + incoming];
        link = links[ArrowCapacity + destination];
        if (link.Socket != 0) sockets[link.Socket - 1].Weapon = ArrowCapacity + incoming + 1;
    }
}
