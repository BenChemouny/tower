using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Tower.Input;
using Tower.Session.Practice;
using Tower.Simulation;

namespace Tower.App;

internal sealed partial class CoopLobby
{
    public void Update(HostInput keys)
    {
        presentation.Advance();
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
                CoopInput input = keys.IsActive && (!steamMode || !Match.SteamOverlayActive)
                    ? ArcherInput.Read(keys) : 0;
                Session.Update(input, OtherInputs(keys));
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

        if (keys.Pressed(Keys.R))
        {
            if (Session.InReplay)
                Session.RestartReplay();
            else
                Session.ResetPractice();
        }
        if (!Session.InReplay)
        {
            if (keys.Pressed(Keys.H))
                Session.ToggleSeeking();
            if (keys.Pressed(Keys.F))
                practiceDark = !practiceDark;
        }
        if (Session.CanChangeWeapon)
        {
            if (keys.Pressed(Keys.D1)) Session.ChangePlaygroundWeapon(PracticeWeapon.Bow);
            if (keys.Pressed(Keys.D2)) Session.ChangePlaygroundWeapon(PracticeWeapon.Peltast);
            if (keys.Pressed(Keys.D3)) Session.ChangePlaygroundWeapon(PracticeWeapon.Chakram);
        }
        if (Session.Lab is { } lab)
        {
            for (int i = 0; i < MovementLab.Stations.Length; i++)
                if (keys.Pressed(Keys.D1 + i))
                {
                    Session.SelectMovementDrill((MovementLab.Drill)i);
                    break;
                }
            if (keys.Pressed(Keys.T))
                lab.FeedArrow();
            if (keys.Pressed(Keys.G))
                lab.ToggleGhostSpeed();
        }
        if ((Session.InPlayground || Session.InReplay || Session.Lab != null) && keys.Pressed(Keys.B))
            CycleDisplay();
        if (keys.Pressed(Keys.Enter))
            Session.TogglePracticePause();
        if (Session.InReplay && Session.ReplayFrame > 0 && keys.Pressed(Keys.OemComma))
            Session.SeekReplay(Session.ReplayFrame - 1);
        else if (keys.Pressed(Keys.OemPeriod))
            Session.RequestPracticeStep();

        Session.Update(Session.InReplay ? 0 : ArcherInput.Read(keys), OtherInputs(keys));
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
            else if (!EditingJoinCode && keys.Pressed(Keys.Enter) && !Match.InSteamLobby)
                HostSteamLobby();
        }

        Match.StartSteamWhenReady();
    }

    private ulong OtherInputs(HostInput input)
    {
        var party = Party;
        if (party == null || !input.IsActive || Match.SteamOverlayActive) return 0;
        ulong result = 0;
        for (int pad = 1; pad < 4; pad++)
        {
            int actor = party.Actor(party.Peer, pad);
            if (actor < 0) continue;
            var keys = new HostInput(default, default, GamePad.GetState((PlayerIndex)pad), true);
            result |= (ulong)(ushort)ArcherInput.Read(keys) << (actor * 16);
        }
        return result;
    }
}
