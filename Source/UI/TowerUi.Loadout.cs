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
    private readonly bool[] connectedPads = new bool[4];
    private readonly GamePadState[] previousPads = new GamePadState[4];
    private CoopLobby loadoutFlow;
    private LoadoutStage loadoutStep;
    private GamePadState lastLoadoutPad;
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

    internal void OpenLocalParty()
    {
        loadoutFlow.ReturnToMenu();
        loadoutFlow.LocalParty = new MatchLoadout(0, 1);
        loadoutFlow.LocalParty.Choose(0, new((byte)loadoutFlow.SelectedAppearance.Character, (byte)loadoutFlow.SelectedAppearance.Weapon, LoadoutStage.Character));
        BindParty(loadoutFlow.LocalParty);
    }

    private void BindParty(MatchLoadout roster)
    {
        CancelLevelPicker();
        party = roster;
        displayedFocus = null;
        for (int i = 0; i < previousPads.Length; i++)
            previousPads[i] = GamePad.GetState((PlayerIndex)i);
        RefreshParty();
    }

    private void RefreshOnlineLoadout(CoopLobby flow)
    {
        var roster = flow.Session.Match.SelectingLoadout ? flow.Session.Match.Loadout :
            flow.LocalParty is { IntroFinished: false } local ? local : null;
        if (party != roster) BindParty(roster);
        else RefreshParty();
    }

    private void RefreshParty()
    {
        if (party == null) return;
        for (int i = 1; i < connectedPads.Length; i++)
        {
            bool connected = GamePad.GetState((PlayerIndex)i).IsConnected;
            if (!connected && connectedPads[i]) party.DisconnectPad(i);
            connectedPads[i] = connected;
        }
        if (party.Picking)
        {
            if (levelChosen == null) OpenLevelPicker(level => party.Select(level));
            if (!party.Host && displayedFocus != party.Focus)
            {
                var focus = party.Focus;
                SetPickerGroup(focus.PvP ? PickerGroup.PvP : PickerGroup.PvE);
                int world = Array.IndexOf(levelWorlds, focus.World);
                if (focus.InWorld) OpenWorld(world);
                else ChooseWorld(world);
                ChooseLevel(Array.FindIndex(worldLevels, l => l.Name == focus.Level));
                displayedFocus = focus;
            }
            return;
        }
        displayedFocus = null;
        if (levelChosen != null)
        {
            CancelLevelPicker();
            for (int i = 0; i < previousPads.Length; i++) previousPads[i] = GamePad.GetState((PlayerIndex)i);
        }
        int count = 0;
        for (int peer = 0; peer < party.Peers; peer++)
        {
            for (int pad = 0; pad < 4; pad++)
            {
                var choice = party.Choice(peer, pad);
                if (choice.Stage == LoadoutStage.Empty || count == 4) continue;
                ShowSlot(count++, choice, peer == party.Peer, peer == 0 && pad == 0);
            }
        }
        while (count < 4) ShowSlot(count++, default, false);
        loadoutStep = party.Local(0).Stage;
        loadoutTitle.Text = "Character Selection";
        loadoutNext.IsVisible = !party.Picking && (loadoutStep != LoadoutStage.Ready || party.Host);
        loadoutNext.IsEnabled = loadoutStep != LoadoutStage.Ready || party.AllReady;
        loadoutNext.Text = loadoutStep switch
        {
            LoadoutStage.Character => "Choose archer",
            LoadoutStage.Weapon => "Equip " + PlayerAppearance.Weapons[party.Local(0).Weapon],
            _ => "Choose level  >"
        };
        loadoutBack.Text = loadoutStep == LoadoutStage.Character ? "Leave" : "Back";
        loadoutBack.IsEnabled = !party.Picking;
        loadoutHint.Text = LoadoutHint();
    }

    private string LoadoutHint()
    {
        if (party.Count > 4)
            return "Four slots available. One controller must leave.";
        if (loadoutStep == LoadoutStage.Ready)
        {
            if (!party.AllReady)
                return "Waiting for all archers";
            return party.Host ? "Party ready" : "Waiting for host";
        }
        if (loadoutStep == LoadoutStage.Weapon && party.Local(0).Weapon == 2)
            return "Hold X / Z or pad X / Y to aim   Release to throw";
        return "Left / Right to browse   A to choose or join";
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
            if (pad == 0) party.OpenPicker();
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
            party.Choose(pad, choice with { Stage = choice.Stage - 1 });
        RefreshParty();
    }

    private bool HandleLoadoutInput(HostInput input)
    {
        for (int i = 0; party != null && i < previousPads.Length; i++)
        {
            var pad = i == 0 ? input.GamePad : GamePad.GetState((PlayerIndex)i);
            var old = previousPads[i];
            previousPads[i] = pad;
            if (!input.IsActive) continue;
            bool Press(Buttons b) => pad.IsButtonDown(b) && old.IsButtonUp(b);
            bool Key(Keys k) => i == 0 && input.Pressed(k);
            if (Press(Buttons.B) || Key(Keys.Back)) BackLoadout(i);
            else if (Press(Buttons.A) || Press(Buttons.Start) || Key(Keys.Enter) || Key(Keys.Space)) ConfirmLoadout(i);
            else if (Press(Buttons.DPadLeft) || Press(Buttons.LeftThumbstickLeft) || Key(Keys.Left)) CycleLoadout(i, -1);
            else if (Press(Buttons.DPadRight) || Press(Buttons.LeftThumbstickRight) || Key(Keys.Right)) CycleLoadout(i, 1);
        }
        return true;
    }
}
