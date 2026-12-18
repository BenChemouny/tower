using System;
using System.Collections.Generic;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Tower.App;
using Tower.Input;
using Tower.Session.Netcode;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    // One rail, one active page. Only the session can advance from a room to the archer roster.
    private sealed class OnlineMenus
    {
        private sealed class Page(TowerUi ui, string title)
        {
            public readonly ContainerRuntime View = ui.RailPage(title);
            public readonly List<FrameworkElement> Controls = new();
            public TextRuntime Cursor, Status;

            public Button Add(string text, int y, Action click, int x = 288, int width = 552)
            {
                var button = ui.Action(View, text, x, y, width, click, 48);
                if (button.Visual is ButtonVisual style)
                {
                    style.TextInstance.FontScale = 2;
                    if (width is > 80 and < 180) style.TextInstance.X += 8;
                }
                Controls.Add(button);
                return button;
            }

            public TextBox Field(string hint, int y, int length)
            {
                var field = new TextBox { X = 288, Y = y, Width = 552, Height = 48, MaxLength = length, Placeholder = hint };
                if (field.Visual is TextBoxVisual style)
                {
                    ui.theme.Style(style);
                    style.TextInstance.FontScale = style.PlaceholderTextInstance.FontScale = 2;
                }
                View.Children.Add(field.Visual);
                Controls.Add(field);
                return field;
            }

            public TextRuntime Caption(string text, int y, int x = 288, int width = 552, bool right = false)
            {
                var label = ui.Label(View, text, x, y, Mint);
                PixelUiTheme.Font(label, "Silkscreen");
                label.WidthUnits = DimensionUnitType.Absolute;
                label.Width = width;
                if (right) label.HorizontalAlignment = RenderingLibrary.Graphics.HorizontalAlignment.Right;
                return label;
            }

            public void Register(Action back, Button initial = null, string backText = "BACK")
            {
                Add(backText, 414, back, width: 148);
                Cursor = ui.Label(View, ">", 0, 0, Mint);
                Cursor.FontScale = 2;
                Status = ui.Label(View, "", 450, 414, Amber);
                Status.WidthUnits = DimensionUnitType.Absolute;
                Status.Width = 390;
                Status.MaxNumberOfLines = 2;
                Status.IsTruncatingWithEllipsisOnLastLine = true;
                ui.menus.Register(View, Controls, back, initial, horizontal: true, entranceMs: 150);
                View.Visible = false;
            }
        }

        private readonly TowerUi ui;
        private readonly CoopLobby flow;
        private readonly Page steamHome, join, room, friends, udpHome, address, advanced, waiting;
        private readonly TextBox code, port, peer;
        private readonly Button host, openJoin, accept, invite, ready, friend, connect, mode, profile, delay, rollback, latency, smoothing, done;
        private readonly TextRuntime lobbyId, addressRole, waitingTitle, waitingLine;
        private readonly TextRuntime[] names = new TextRuntime[4], states = new TextRuntime[4];
        private int slot;
        private Page current, requested;
        private FrameworkElement focus;
        public ContainerRuntime Active => current?.View;

        public OnlineMenus(TowerUi ui, CoopLobby flow)
        {
            this.ui = ui;
            this.flow = flow;
            steamHome = new(ui, "STEAM");
            join = new(ui, "STEAM / JOIN");
            room = new(ui, "STEAM");
            friends = new(ui, "STEAM / INVITE");
            udpHome = new(ui, "DIRECT UDP");
            address = new(ui, "DIRECT UDP");
            advanced = new(ui, "DIRECT UDP / SETTINGS");
            waiting = new(ui, "ONLINE");

            host = steamHome.Add("HOST", 96, flow.HostSteamLobby);
            openJoin = steamHome.Add("JOIN", 154, () => requested = join);
            accept = steamHome.Add("ACCEPT INVITE", 238, flow.OpenSteamFriends);
            steamHome.Register(flow.ReturnToMenu);

            join.View.Children.Add(new SpriteRuntime
            {
                Texture = ui.worldCrests, TextureAddress = Gum.Managers.TextureAddress.Custom,
                TextureLeft = 144, TextureWidth = 48, TextureHeight = 48,
                X = 516, Y = 94, Width = 96, Height = 96,
                WidthUnits = DimensionUnitType.Absolute, HeightUnits = DimensionUnitType.Absolute
            });
            join.Caption("LOBBY ID", 208);
            code = join.Field("Steam lobby ID", 246, 20);
            join.Add("JOIN", 310, Join);
            join.Register(SteamHome);

            room.Caption("LOBBY ID", 84);
            lobbyId = room.Caption("", 84, right: true);
            lobbyId.Color = Ink;
            Rect(room.View, 288, 128, 552, 2, new Color(86, 81, 101));
            for (int i = 0; i < names.Length; i++)
            {
                names[i] = ui.Label(room.View, "", 290, 140 + i * 34);
                names[i].FontScale = 2;
                states[i] = room.Caption("", 142 + i * 34, 584, 256, true);
            }
            invite = room.Add("INVITE", 288, () =>
            {
                if (string.IsNullOrEmpty(flow.ReadSteamLobby().SelectedFriendName)) flow.SelectSteamFriend(1);
                requested = friends;
            });
            ready = room.Add("READY", 346, flow.ToggleSteamReady);
            room.Register(SteamHome);

            friends.Caption("FRIEND", 110);
            friends.Add("<", 156, () => flow.SelectSteamFriend(-1), width: 60);
            friend = friends.Add("", 156, () =>
            {
                flow.InviteSelectedSteamFriend();
                requested = room;
            }, 360, 408);
            friends.Add(">", 156, () => flow.SelectSteamFriend(1), 780, 60);
            friends.Add("STEAM OVERLAY", 234, flow.InviteThroughSteam);
            friends.Register(() => requested = room, friend);

            udpHome.Add("HOST", 96, () => SetRole(0));
            udpHome.Add("JOIN", 154, () => SetRole(1));
            udpHome.Register(flow.ReturnToMenu);

            addressRole = address.Caption("", 20, 666, 174, true);
            address.Caption("LOCAL PORT", 92);
            port = address.Field("Port", 128, 5);
            port.Text = "7000";
            address.Caption("PEER", 190);
            peer = address.Field("IPv4:port", 226, 21);
            peer.Text = "127.0.0.1:7001";
            mode = address.Add("AUTO", 300, () => requested = advanced, width: 176);
            connect = address.Add("READY", 300, Connect, 476, 364);
            address.Register(() => { flow.OpenLobby(false); requested = udpHome; }, connect);

            profile = advanced.Add("", 90, flow.ToggleManualUdp);
            delay = advanced.Add("", 142, flow.CycleInputDelay);
            rollback = advanced.Add("", 194, flow.CyclePrediction);
            latency = advanced.Add("", 246, flow.CycleLatency);
            smoothing = advanced.Add("", 298, flow.ToggleUdpCorrectionSmoothing);
            done = advanced.Add("DONE", 350, () => { requested = address; focus = connect; });
            advanced.Register(() => requested = address);

            waitingTitle = waiting.Caption("", 108);
            waitingTitle.HorizontalAlignment = RenderingLibrary.Graphics.HorizontalAlignment.Center;
            waitingLine = waiting.Caption("CONNECTING", 288);
            waitingLine.HorizontalAlignment = RenderingLibrary.Graphics.HorizontalAlignment.Center;
            waitingLine.Color = Amber;
            Rect(waiting.View, 442, 212, 244, 2, new Color(86, 81, 101));
            for (int side = 0; side < 2; side++)
            {
                int x = 394 + side * 244;
                waiting.View.Children.Add(new SpriteRuntime
                {
                    Texture = ui.glass.Glass, TextureAddress = Gum.Managers.TextureAddress.Custom,
                    TextureLeft = side * 48, TextureWidth = 48, TextureHeight = 48,
                    X = x, Y = 164, Width = 96, Height = 96,
                    WidthUnits = DimensionUnitType.Absolute, HeightUnits = DimensionUnitType.Absolute
                });
                var label = waiting.Caption(side == 0 ? "YOU" : "PEER", 196, x, 96);
                label.HorizontalAlignment = RenderingLibrary.Graphics.HorizontalAlignment.Center;
                label.Color = Ink;
            }
            waiting.Register(Cancel, backText: "CANCEL");
        }

        private void SteamHome()
        {
            flow.OpenLobby(true);
            requested = steamHome;
        }

        private void Cancel()
        {
            if (flow.SteamMode) SteamHome();
            else
            {
                flow.OpenLobby(false);
                requested = address;
            }
        }

        private void SetRole(int next)
        {
            // Only swap the loopback defaults. Keep a typed LAN endpoint across Back.
            if (port.Text == $"{7000 + slot}") port.Text = $"{7000 + next}";
            if (peer.Text == $"127.0.0.1:{7001 - slot}") peer.Text = $"127.0.0.1:{7001 - next}";
            slot = next;
            addressRole.Text = slot == 0 ? "HOST" : "JOIN";
            requested = address;
            focus = connect;
        }

        private void Join() => flow.JoinByCode(code.Text ?? "");
        private void Connect() => flow.ConnectUdp(slot, port.Text?.Trim(), peer.Text?.Trim() ?? "");

        public bool Handle(HostInput input)
        {
            if (current == null || !input.IsActive) return false;
            if (ui.menus.Selected is TextBox field && field.IsFocused)
            {
                if (input.Pressed(Keys.Enter))
                {
                    if (field == code) Join();
                    else Connect();
                    return true;
                }
                // Leave cursor movement and editing to the text box.
                if (input.Pressed(Keys.Left) || input.Pressed(Keys.Right) || input.Pressed(Keys.Back))
                    return true;
            }
            return false;
        }

        public void Refresh(bool visible, SteamLobbyStatus steam)
        {
            if (!visible) requested = null;
            else if (flow.SteamMode)
            {
                if (steam.InLobby)
                {
                    if (!steam.IsHost || requested != friends) requested = room;
                    RefreshRoom(steam);
                }
                else if (requested != join) requested = steamHome;
                if (requested == steamHome && steam.Online && !host.IsEnabled) focus = host;
                host.IsEnabled = openJoin.IsEnabled = accept.IsEnabled = steam.Online && !steam.Busy;
            }
            else
            {
                if (requested != advanced && requested != address) requested = udpHome;
                RefreshUdp();
            }

            var next = requested;
            if (visible && (flow.Session.Connecting || steam.Busy && flow.SteamMode))
            {
                next = waiting;
                waitingTitle.Text = flow.SteamMode ? "STEAM" : "DIRECT UDP";
                waitingLine.Text = flow.SteamMode ? "CONNECTING" : "WAITING FOR PEER";
            }
            if (next != current)
            {
                if (current != null) current.View.Visible = false;
                current = next;
                if (current != null) current.View.Visible = true;
            }
            if (current == null) return;
            current.Status.Text = flow.Error ?? (flow.SteamMode ? Safe(steam.Status, 96) : "");
        }

        private void RefreshRoom(SteamLobbyStatus steam)
        {
            lobbyId.Text = steam.LobbyId.ToString();
            for (int i = 0; i < names.Length; i++)
            {
                bool occupied = i < steam.Members.Length;
                names[i].Visible = states[i].Visible = occupied;
                if (!occupied) continue;
                var member = steam.Members[i];
                names[i].Text = member.Local ? "You" : Safe(member.Name, 12);
                names[i].Color = member.Local ? Mint : Ink;
                states[i].Text = (i == 0 ? "HOST " : "") + (member.Ready ? "READY" : "");
                states[i].Color = member.Ready ? Mint : Amber;
            }
            invite.IsVisible = steam.IsHost && steam.Members.Length < 4;
            bool wasReadyVisible = ready.IsVisible;
            ready.IsVisible = steam.Members.Length > 1 || steam.LocalReady;
            ready.Text = steam.LocalReady ? "UNREADY" : "READY";
            friend.IsEnabled = !string.IsNullOrWhiteSpace(steam.SelectedFriendName);
            friend.Text = friend.IsEnabled ? Safe(steam.SelectedFriendName, 15) : "None online";
            if ((current != room || !wasReadyVisible) && requested == room && ready.IsVisible) focus = ready;
        }

        private void RefreshUdp()
        {
            profile.Text = mode.Text = flow.ManualUdp ? "MANUAL" : "AUTO";
            connect.Text = flow.ManualUdp ? "CONNECT" : "READY";
            delay.IsVisible = rollback.IsVisible = flow.ManualUdp;
            delay.Text = $"DELAY   {flow.UdpInputDelay} TICKS";
            rollback.Text = $"ROLLBACK   {flow.UdpPrediction} TICKS";
            latency.Y = flow.ManualUdp ? 246 : 142;
            smoothing.Y = latency.Y + 52;
            done.Y = smoothing.Y + 52;
            latency.Text = flow.SimulatedLatency == 0 ? "LATENCY   OFF" : $"LATENCY   +{flow.SimulatedLatency} MS";
            smoothing.Text = $"SMOOTHING   {(flow.UdpCorrectionSmoothing ? "ON" : "OFF")}";
        }

        public void Focus()
        {
            var menus = ui.menus;
            if (focus != null)
            {
                menus.Focus(focus);
                focus = null;
            }
            if (!menus.Selected.IsVisible || !menus.Selected.IsEnabled)
                menus.Focus(current.Controls.Find(c => c.IsVisible && c.IsEnabled));
            var cursor = current.Cursor;
            cursor.Visible = menus.Selected is Button { Width: > 80 };
            foreach (var control in current.Controls)
                if (control is Button b)
                    ButtonTint(b, b == menus.Selected ? PixelUiTheme.Primary : PixelUiTheme.Button);
            cursor.X = menus.Selected.X + 10 - menus.FocusInset;
            cursor.Y = menus.Selected.Y + 4;
        }
    }
}
