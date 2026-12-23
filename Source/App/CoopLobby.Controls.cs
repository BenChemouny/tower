using Microsoft.Xna.Framework.Input;
using Tower.Input;
using Tower.Session.Practice;
using Tower.Simulation;

namespace Tower.App;

internal sealed partial class CoopLobby
{
    internal LocalControls Controls { get; } = new(new ControlProfiles(ControlProfiles.SavePath));

    private CoopInput Primary(HostInput input) => !input.IsActive ? Controls.Suspended(0) :
        Controls.Read(0, Session.World?.CanGive == true) | input.Touch;

    public void Update(HostInput keys)
    {
        presentation.Advance();
        if (Session.ResultsReady)
        {
            Controls.ClearFire();
            Controls.ConsumeHeld();
            if (keys.Pressed(Keys.F1))
                ExitArena();
            else
            {
                if (keys.Pressed(Keys.R) && !Match.SteamOverlayActive)
                    Session.RetryRun();
                else if (keys.Pressed(Keys.B) && !Match.SteamOverlayActive)
                    Session.RetryBoss();
                Session.Update(0);
            }
            return;
        }
        if (Session.InPractice)
        {
            UpdatePracticeControls(keys);
            return;
        }

        if (!MainMenu && !steamMode && keys.Pressed(Keys.F6) && keys.IsActive)
            ToggleUdpCorrectionSmoothing();

        if (Match.Active)
        {
            if (keys.Pressed(Keys.F1))
                LeaveMatch();
            else
            {
                Session.Update(Primary(keys), OtherInputs(keys));
                if (Session.Playing && Session.World.PlayerCount == 2 && SmoothRemoteCorrections)
                    presentation.UpdateRemote(Session.World.Actors[1 - Match.Slot], Match.RemoteCorrection);
            }
            return;
        }

        if (MainMenu)
            return;

        if (steamMode)
            UpdateSteam(keys);
        else
            UpdateUdp(keys);
    }

    private void UpdatePracticeControls(HostInput keys)
    {
        if (keys.Pressed(Keys.F1))
        {
            ExitArena();
            return;
        }

        if (Session.Tutorial != null)
        {
            Session.Update(Primary(keys));
            return;
        }
        if (Session.World.RunEnded)
        {
            Session.Update(0);
            return;
        }
        if (Session.World.InRelay)
        {
            Session.Update(Primary(keys), OtherInputs(keys));
            return;
        }
        bool Shortcut(Keys key) => keys.Pressed(key) && (Session.InReplay || !Controls.Bound(key));
        // Run restarts go through the confirmation in the match menu.
        if (Shortcut(Keys.R) && (!Session.World.InRun || Party == null))
        {
            if (Session.InReplay)
                Session.RestartReplay();
            else
            {
                Controls.ClearFire();
                Session.ResetPractice();
            }
        }
        if (!Session.InReplay)
        {
            if (Shortcut(Keys.H))
                Session.ToggleSeeking();
            if (Shortcut(Keys.F))
                practiceDark = !practiceDark;
        }
        if (Session.CanChangeWeapon)
        {
            if (Shortcut(Keys.D1)) Session.ChangePlaygroundWeapon(PracticeWeapon.Bow);
            if (Shortcut(Keys.D2)) Session.ChangePlaygroundWeapon(PracticeWeapon.Peltast);
            if (Shortcut(Keys.D3)) Session.ChangePlaygroundWeapon(PracticeWeapon.Chakram);
        }
        if (Session.Lab is { } lab)
        {
            for (int i = 0; i < MovementLab.Stations.Length; i++)
                if (Shortcut(Keys.D1 + i))
                {
                    Session.SelectMovementDrill((MovementLab.Drill)i);
                    break;
                }
            if (Shortcut(Keys.T))
                lab.FeedArrow();
            if (Shortcut(Keys.G))
                lab.ToggleGhostSpeed();
        }
        if ((Session.InPlayground || Session.InReplay || Session.Lab != null) && Shortcut(Keys.B))
            CycleDisplay();
        if (Shortcut(Keys.Enter))
            Session.TogglePracticePause();
        if (Session.InReplay && Session.ReplayFrame > 0 && Shortcut(Keys.OemComma))
            Session.SeekReplay(Session.ReplayFrame - 1);
        else if (Shortcut(Keys.OemPeriod))
            Session.RequestPracticeStep();

        Session.Update(Session.InReplay ? 0 : Primary(keys), OtherInputs(keys));
    }

    private void UpdateSteam(HostInput keys)
    {
        if (!Match.SteamOverlayActive)
        {
            if (keys.Pressed(Keys.F1))
            {
                LeaveMatch();
                Match.Error = null;
                return;
            }
            if (keys.Pressed(Keys.I))
                InviteThroughSteam();
            else if (keys.Pressed(Keys.J))
                InviteSelectedSteamFriend();
            else if (keys.Pressed(Keys.Left))
                SelectSteamFriend(-1);
            else if (keys.Pressed(Keys.Right))
                SelectSteamFriend(1);
            else if (keys.Pressed(Keys.R))
                ToggleSteamReady();
        }

        Match.StartSteamWhenReady();
    }

    internal void UpdateOnlineMenu()
    {
        presentation.Advance();
        Session.Update(Controls.Suspended(0), OtherInputs(default));
    }

    private ulong OtherInputs(HostInput input)
    {
        var party = Party;
        if (party == null) return 0;
        ulong result = 0;
        for (int pad = 1; pad < 4; pad++)
        {
            int actor = party.Actor(party.Peer, pad);
            if (actor < 0) continue;
            var mask = input.IsActive ? Controls.Read(pad, Session.World?.CanGive == true) : Controls.Suspended(pad);
            result |= (ulong)(ushort)mask << (actor * 16);
        }
        return result;
    }
}
