using System;
using Tower.Simulation;

namespace Tower.Session.Netcode;

internal enum LoadoutStage : byte { Empty, Character, Weapon, Ready }

internal readonly record struct ArcherLoadout(byte Character, byte Weapon, LoadoutStage Stage);

// Cosmetic lobby choices live outside the rollback world. Each slot has exactly one writer.
internal sealed class MatchLoadout(int slot, int count)
{
    private readonly ArcherLoadout[] choices = new ArcherLoadout[CoopWorld.PlayerCapacity];
    public int Slot { get; } = slot;
    public int Count { get; } = count;
    public ushort Revision { get; private set; }
    public ArcherLoadout this[int index] => choices[index];

    public void Choose(ArcherLoadout choice)
    {
        if (choices[Slot].Stage == LoadoutStage.Ready || choice == choices[Slot])
            return;
        choices[Slot] = choice;
        Revision++;
    }

    public void Receive(int remoteSlot, ArcherLoadout choice) => choices[remoteSlot] = choice;
}

// Exchanged on the nonce-bound ready-check wire. Repeat snapshots and acknowledge the immutable
// final choice so a dropped packet cannot start the match with a stale remote appearance.
internal sealed class LoadoutPeer(MatchLoadout roster, int remoteSlot)
{
    private ushort lastRevision;
    private bool received, acknowledged;
    private long lastHeard, nextSend;
    public bool Complete => roster[remoteSlot].Stage == LoadoutStage.Ready && acknowledged;

    public bool ShouldSend(long now)
    {
        if (now < nextSend)
            return false;
        nextSend = now + 100;
        return true;
    }

    public bool TimedOut(long now) => now - lastHeard > 45000;
    public ushort Revision => roster.Revision;
    public int Packed
    {
        get
        {
            var local = roster[roster.Slot];
            return (int)local.Stage | local.Character << 2 | local.Weapon << 4 | roster.Slot << 8 |
                (roster[remoteSlot].Stage == LoadoutStage.Ready ? 1 << 10 : 0);
        }
    }

    public bool Read(int revision, int packed, long now)
    {
        var stage = (LoadoutStage)(packed & 3);
        var choice = new ArcherLoadout((byte)((packed >> 2) & 3), (byte)((packed >> 4) & 15), stage);
        if ((packed >> 11) != 0 || ((packed >> 8) & 3) != remoteSlot || stage == LoadoutStage.Empty || choice.Weapon != 0)
            return false;
        lastHeard = now;
        if (roster[roster.Slot].Stage == LoadoutStage.Ready && (packed & (1 << 10)) != 0)
            acknowledged = true;
        if (!received || (short)(revision - lastRevision) > 0)
        {
            if (roster[remoteSlot].Stage != LoadoutStage.Ready)
                roster.Receive(remoteSlot, choice);
            lastRevision = (ushort)revision;
            received = true;
        }
        return true;
    }
}
