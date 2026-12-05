using NUnit.Framework;
using Tower.Session.Netcode;

namespace Tower.Headless.Tests;

public sealed class MatchLoadoutTests
{
    [Test]
    public void ReorderedOrRepeatedSnapshotsCannotOverwriteAnotherSlotOrRollBackAChoice()
    {
        var roster = new MatchLoadout(0, 4);
        var peerRoster = new MatchLoadout(3, 4);
        var peer = new LoadoutPeer(peerRoster, 0);
        var inbound = new LoadoutPeer(roster, 3);
        roster.Choose(new ArcherLoadout(1, 0, LoadoutStage.Character));
        peerRoster.Choose(new ArcherLoadout(2, 0, LoadoutStage.Character));
        var old = (peer.Revision, peer.Packed);
        var current = new ArcherLoadout(3, 0, LoadoutStage.Weapon);
        peerRoster.Choose(current);
        Assert.That(inbound.Read(peer.Revision, peer.Packed, 100), Is.True);
        Assert.That(inbound.Read(old.Revision, old.Packed, 150), Is.True);
        Assert.That(inbound.Read(peer.Revision, peer.Packed, 200), Is.True);
        Assert.That(new LoadoutPeer(roster, 2).Read(peer.Revision, peer.Packed, 205), Is.False);
        Assert.That(roster[0].Character, Is.EqualTo(1));
        Assert.That(roster[2].Stage, Is.EqualTo(LoadoutStage.Empty));
        Assert.That(roster[3], Is.EqualTo(current));
    }

    [Test]
    public void BothFinalChoicesSurviveALostAcknowledgment()
    {
        var a = new MatchLoadout(0, 2);
        var b = new MatchLoadout(1, 2);
        var ab = new LoadoutPeer(a, 1);
        var ba = new LoadoutPeer(b, 0);
        a.Choose(new ArcherLoadout(1, 0, LoadoutStage.Ready));
        b.Choose(new ArcherLoadout(3, 0, LoadoutStage.Weapon));
        ba.Read(ab.Revision, ab.Packed, 0);
        ab.Read(ba.Revision, ba.Packed, 0);
        Assert.That(ab.Complete || ba.Complete, Is.False);
        b.Choose(new ArcherLoadout(3, 0, LoadoutStage.Ready));
        ab.Read(ba.Revision, ba.Packed, 100);
        Assert.That(ab.Complete, Is.True);
        Assert.That(ba.Complete, Is.False);
        ba.Read(ab.Revision, ab.Packed, 300);
        Assert.That(ba.Complete, Is.True);
        a.Choose(new ArcherLoadout(2, 0, LoadoutStage.Character));
        Assert.That(a[0], Is.EqualTo(b[0]));
        Assert.That(a[1], Is.EqualTo(b[1]));
    }
}
