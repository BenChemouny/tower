using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Tower.App;
using Tower.Input;
using Tower.Presentation;
using Tower.Session.Netcode;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private MatchLoadout party;
    private CoopLobby loadoutFlow;
    private LoadoutStage loadoutStep;
    private LocalControls Devices => loadoutFlow.Controls;
    private bool ShowingLoadout => loadoutStep != LoadoutStage.Empty;

    private int LocalPad(int slot)
    {
        for (int pad = 0; party != null && pad < 4; pad++)
            if (party.Actor(party.Peer, pad) == slot) return pad;
        return -1;
    }

    internal bool PartyPickerVisible => party != null && levelPicker.Visible;
    internal bool PartyHallVisible => party != null && loadoutPage.Visible;
    private MatchLoadout.Cursor? displayedFocus;
    private Tower.Simulation.MatchRules displayedRules;

    internal void OpenLocalParty()
    {
        loadoutFlow.ReturnToMenu();
        Devices.BeginParty();
        loadoutFlow.LocalParty = new MatchLoadout(0, 1);
        loadoutFlow.LocalParty.Choose(0, new((byte)loadoutFlow.SelectedAppearance.Character, (byte)loadoutFlow.SelectedAppearance.Weapon, LoadoutStage.Character));
        BindParty(loadoutFlow.LocalParty);
    }

    private void BindParty(MatchLoadout roster)
    {
        CancelLevelPicker();
        party = roster;
        displayedFocus = null;

        RefreshParty();
    }

    private void RefreshOnlineLoadout(CoopLobby flow)
    {
        var roster = flow.Session.Match.SelectingLoadout ? flow.Session.Match.Loadout :
            flow.LocalParty is { IntroFinished: false } local ? local : null;
        if (party != roster)
        {
            if (roster != null && roster != flow.LocalParty) Devices.BeginParty();
            BindParty(roster);
        }
        else RefreshParty();
    }

    private void RefreshParty()
    {
        if (party == null) return;
        if (party.Picking)
        {
            if (levelChosen == null) OpenLevelPicker(level => party.Select(level));
            if (!party.Host && (displayedFocus != party.Focus || displayedRules != party.Rules))
            {
                var focus = party.Focus;
                SetPickerGroup(focus.PvP ? PickerGroup.PvP : PickerGroup.PvE);
                int world = Array.IndexOf(levelWorlds, focus.World);
                if (focus.InWorld) OpenWorld(world);
                else ChooseWorld(world);
                ChooseLevel(Array.FindIndex(worldLevels, l => l.Name == focus.Level));
                displayedFocus = focus;
                displayedRules = party.Rules;
            }
            return;
        }
        displayedFocus = null;
        if (levelChosen != null)
        {
            CancelLevelPicker();
        }
        int count = 0;
        for (int peer = 0; peer < party.Peers; peer++)
        {
            for (int pad = 0; pad < 4; pad++)
            {
                var choice = party.Choice(peer, pad);
                if (choice.Stage == LoadoutStage.Empty || count == 4) continue;
                ShowSlot(count++, choice, peer == party.Peer ? pad : -1, peer == 0 && pad == 0);
            }
        }
        while (count < 4) ShowSlot(count++, default);
        loadoutStep = party.Local(0).Stage;
        loadoutNext.IsVisible = loadoutStep == LoadoutStage.Ready || party.Count > 4;
        loadoutNext.IsEnabled = party.Host && party.AllReady;
        loadoutNext.Text = party.Count > 4 ? "Party full" : !party.AllReady ? "Waiting for players" :
            party.Host ? "Continue" : "Waiting for host";
    }

    private void CycleLoadout(int pad, int direction)
    {
        if (party == null || party.Picking) return;
        var choice = party.Local(pad);
        if (choice.Stage == LoadoutStage.Character)
            party.Choose(pad, choice with { Character = (byte)((choice.Character + archerPortraits.Length + direction) % archerPortraits.Length) });
        else if (choice.Stage == LoadoutStage.Weapon)
            party.Choose(pad, choice with { Weapon = (byte)((choice.Weapon + selectionWeapons.Length + direction) % selectionWeapons.Length) });
        else return;
        audio.Play("ui-focus", .16f);
        RefreshParty();
    }

    private void ConfirmLoadout() => ConfirmLoadout(0);
    private void ConfirmLoadout(int pad)
    {
        if (party == null || party.Picking) return;
        var choice = party.Local(pad);
        if (choice.Stage == LoadoutStage.Ready)
        {
            if (pad != 0 || !party.OpenPicker()) return;
        }
        else
            party.Choose(pad, choice with { Stage = choice.Stage + 1 });
        audio.Play("ui-confirm", .24f);
        RefreshParty();
    }

    private void BackLoadout() => BackLoadout(0);
    private void BackLoadout(int pad)
    {
        if (party == null || party.Picking) return;
        var choice = party.Local(pad);
        if (pad == 0 && choice.Stage == LoadoutStage.Character)
        {
            loadoutFlow.ReturnToMenu();
            BindParty(null);
        }
        else if (choice.Stage != LoadoutStage.Empty)
        {
            party.Choose(pad, choice with { Stage = choice.Stage - 1 });
            if (party.Local(pad).Stage == LoadoutStage.Empty) Devices.Release(pad);
        }
        RefreshParty();
    }

    private bool HandleLoadoutInput(HostInput input)
    {
        if (!input.IsActive) return true;
        for (int device = 0; party != null && device <= 4; device++)
        {
            if (!Devices.Connected(device)) continue;
            int seat = Devices.Seat(device);
            bool Press(Buttons b) => Devices.Press(device, b);
            bool Key(Keys k) => device == 0 && Devices.Key(k);
            bool confirm = Devices.Confirm(device) || Press(Buttons.Start);
            if (seat < 0)
            {
                if (!confirm || party.Count >= 4 || party.Picking || Devices.FirstFree < 0) continue;
                seat = Devices.FirstFree;
                Devices.Assign(seat, device);
            }
            if (Press(Buttons.B) || Key(Keys.Back))
            {
                audio.Play("ui-back", .24f);
                BackLoadout(seat);
            }
            else if (confirm) ConfirmLoadout(seat);
            else if (Press(Buttons.DPadLeft) || Press(Buttons.LeftThumbstickLeft) || Key(Keys.Left)) CycleLoadout(seat, -1);
            else if (Press(Buttons.DPadRight) || Press(Buttons.LeftThumbstickRight) || Key(Keys.Right)) CycleLoadout(seat, 1);
        }
        return true;
    }
}
