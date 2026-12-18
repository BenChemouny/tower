using NUnit.Framework;
using Tower.Session.Configuration;
using Tower.Session.Netcode;

namespace Tower.Headless.Tests;

public sealed class MatchLoadoutTests
{
    private static readonly ArcherLoadout Ready = new(1, 0, LoadoutStage.Ready);
    private static void Send(MatchLoadout from, MatchLoadout to) => to.Receive(from.Peer, from.Snapshot());
    private static LevelFile Level(int capacity) => LevelFiles.List().First(l => l.Arena?.PlayerSpawnCapacity == capacity);

    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void ConnectionWaitsForEveryPcBeforeShowingCharacterSelection(int count)
    {
        var host = new MatchLoadout(0, count);
        host.Choose(1, Ready);
        for (int peer = count - 1; peer > 0; peer--)
        {
            Assert.That(host.AllPeersPresent, Is.False);
            Send(new MatchLoadout(peer, count), host);
        }
        Assert.That(host.AllPeersPresent, Is.True);
        Assert.That(host.AllReady, Is.False);
    }

    [Test]
    public void TwoPlusTwoRequiresHostLevelAndBothEntrancesBeforeConnecting()
    {
        var host = new MatchLoadout(0, 2);
        var guest = new MatchLoadout(1, 2);
        foreach (var party in new[] { host, guest })
        {
            party.Choose(0, Ready);
            party.Choose(2, Ready with { Character = (byte)(party.Peer + 2), Weapon = 1 });
        }
        Send(guest, host);
        Send(host, guest);
        Assert.That(host.LocalActorMask, Is.EqualTo(0b0011));
        Assert.That(guest.LocalActorMask, Is.EqualTo(0b1100));
        Assert.That(guest.OpenPicker(), Is.False);
        Assert.That(guest.Select(Level(4)), Is.False);
        Assert.That(host.OpenPicker(), Is.True);
        host.SetRules(new(0, 17));
        Send(host, guest);
        guest.SetRules(new(9, 99));
        host.SetRules(new(10, 0));
        Assert.That(guest.Rules, Is.EqualTo(new Tower.Simulation.MatchRules(0, 17)));
        Assert.That(host.Rules, Is.EqualTo(guest.Rules));
        Assert.That(host.Select(null), Is.False);
        Assert.That(host.Select(Level(4)), Is.True);
        Assert.That(host.Committed, Is.False);
        host.SetRules(new(9, 99));
        Assert.That(host.Rules.Rounds, Is.EqualTo(17));
        Send(host, guest);
        Assert.That(guest.Prepared, Is.True);
        var stale = guest.Snapshot();
        Send(guest, host);
        Assert.That(host.Committed, Is.True);
        Send(host, guest);
        host.FinishIntro();
        Assert.That(host.CanConnect, Is.False);
        guest.FinishIntro();
        Send(guest, host);
        host.Receive(1, stale);
        Send(host, guest);
        Assert.That(host.CanConnect && guest.CanConnect, Is.True);
        Assert.That(guest.Level.Name, Is.EqualTo(host.Level.Name));
        Assert.That(guest.Actor(1, 2), Is.EqualTo(3));
        Assert.That(host.Actor(0, 1), Is.EqualTo(-1));
        Assert.That(host.PeltastMask, Is.EqualTo(10));
        Assert.That(guest.PeltastMask, Is.EqualTo(host.PeltastMask));
        Assert.That(host.Choice(1, 2).Character, Is.EqualTo(3));
    }

    [Test]
    public void GuestBackingOutDuringHostConfirmationInvalidatesTheProposal()
    {
        var host = new MatchLoadout(0, 2);
        var guest = new MatchLoadout(1, 2);
        guest.Choose(0, Ready);
        host.Choose(0, Ready);
        Send(guest, host);
        host.OpenPicker();
        host.Select(Level(4));
        guest.Choose(0, Ready with { Stage = LoadoutStage.Weapon });
        var edit = guest.Snapshot();
        Send(host, guest);
        Assert.That(guest.Prepared, Is.False);
        host.Receive(1, edit);
        Assert.That(host.Picking || host.Prepared || host.Committed, Is.False);
        Send(host, guest);
        Assert.That(guest.Picking, Is.False);
        guest.Choose(0, Ready);
        Send(guest, host);
        Assert.That(host.OpenPicker(), Is.True);
    }

    [Test]
    public void FourLocalPadsCanReturnFromPickerAndKeepTheirBows()
    {
        var local = new MatchLoadout(0, 1);
        for (int i = 0; i < 4; i++) local.Choose(i, Ready with { Character = (byte)i });
        Assert.That(local.OpenPicker(), Is.True);
        local.DisconnectPad(3);
        Assert.That(local.Picking, Is.False);
        local.Choose(3, Ready);
        Assert.That(local.OpenPicker(), Is.True);
        local.BackToParty();
        Assert.That(local.AllReady, Is.True);
        local.Choose(3, Ready with { Stage = LoadoutStage.Weapon });
        Assert.That(local.OpenPicker(), Is.False);
        local.Choose(3, default);
        Assert.That(local.OpenPicker(), Is.True);
        Assert.That(local.Select(Level(4)) && local.Committed, Is.True);
    }
}
