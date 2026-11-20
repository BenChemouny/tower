using System;
using Gum;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework;

namespace Tower;

internal sealed class TowerUi
{
    private const int Width = 640, Height = 480;
    private static readonly Color Night = new(17, 16, 30);
    private static readonly Color Panel = new(33, 30, 52);
    private static readonly Color Ink = new(244, 239, 252);
    private static readonly Color Muted = new(188, 180, 210);
    private static readonly Color Mint = new(119, 228, 196);
    private static readonly Color Amber = new(255, 195, 127);

    private readonly GumService gum = GumService.Default;
    private readonly ContainerRuntime canvas = new();
    private readonly ContainerRuntime main, steamPanel, udp, hud, diagnostics, practice;
    private readonly TextRuntime steamStatus, steamMembers, steamCode, steamFriend, udpStatus, steamInitDetail;
    private readonly TextRuntime hudTitle, hudStatus, diagText, practiceText;
    private readonly Button host, invite, inviteFriend, ready, join, friendPrev, friendNext;
    private readonly Button udpSlot, udpPort, udpPeer, udpConnect, udpLatency, udpDelay, udpPrediction, udpSmoothing, udpMode;
    private readonly TextBox joinCode;
    private bool showDiagnostics;
    private bool showPractice = true;
    private CoopWorld practiceWorld;
    private CoopInput lastPracticeEdge;

    public TowerUi(Game1 game, CoopLobby flow)
    {
        gum.Initialize(game);
        canvas.Width = Width;
        canvas.Height = Height;
        gum.Root.Children.Add(canvas);
        main = Page();
        steamPanel = Page();
        udp = Page();
        hud = Layer();

        Rect(main, 44, 56, 552, 362, Panel);
        Rect(main, 44, 56, 552, 3, Mint);
        Label(main, "TOWER", 70, 80, 3.1f);
        Label(main, "ARCHERY CO-OP", 72, 158, 1.05f, Mint);
        Label(main, "Invite a friend or warm up in the arena.", 72, 190, .90f, Muted);
        Action(main, "PLAY ON STEAM", 72, 237, 238, () => flow.OpenLobby(true));
        Action(main, "SOLO PRACTICE", 328, 237, 238, game.OpenSolo);
        Action(main, "DIRECT UDP", 72, 296, 238, () => flow.OpenLobby(false));
        Action(main, "QUIT", 328, 296, 238, game.Exit);
        Label(main, "Enter Steam   /   F2 Solo   /   F4 Direct   /   F3 Diagnostics", 72, 376, .78f, Muted);

        Header(steamPanel, "STEAM CO-OP", "Friends-only lobby");
        host = Action(steamPanel, "CREATE LOBBY", 36, 124, 171, flow.HostSteamLobby);
        joinCode = new TextBox { X = 226, Y = 124, Width = 235, Height = 38 };
        joinCode.Placeholder = "Steam lobby ID";
        joinCode.MaxLength = 20;
        steamPanel.Children.Add(joinCode.Visual);
        join = Action(steamPanel, "JOIN LOBBY", 474, 124, 130, () => flow.JoinByCode(joinCode.Text));
        steamMembers = Label(steamPanel, "", 40, 179, 1.04f);
        steamCode = Label(steamPanel, "", 40, 210, .86f, Muted);
        invite = Action(steamPanel, "STEAM INVITE", 36, 244, 171, flow.InviteThroughSteam);
        ready = Action(steamPanel, "READY", 226, 244, 171, flow.ToggleSteamReady);
        Label(steamPanel, "Starts when both ready", 415, 256, .85f, Muted);
        friendPrev = Action(steamPanel, "<", 36, 302, 42, () => flow.SelectSteamFriend(-1));
        friendNext = Action(steamPanel, ">", 88, 302, 42, () => flow.SelectSteamFriend(1));
        steamFriend = Label(steamPanel, "", 144, 314, .95f);
        inviteFriend = Action(steamPanel, "INVITE FRIEND", 416, 302, 188, flow.InviteSelectedSteamFriend);
        steamStatus = Label(steamPanel, "", 40, 366, .88f, Amber);
        steamInitDetail = Label(steamPanel, "", 40, 389, .78f, Muted);
        Action(steamPanel, "BACK", 36, 418, 100, flow.ReturnToMenu);

        Header(udp, "DIRECT UDP", "Local and LAN testing");
        udpSlot = Action(udp, "", 36, 120, 568, flow.ToggleUdpSlot);
        udpPort = Action(udp, "", 36, 161, 568, () => flow.SelectUdpField(1));
        udpPeer = Action(udp, "", 36, 202, 568, () => flow.SelectUdpField(2));
        udpLatency = Action(udp, "", 36, 243, 568, flow.CycleLatency);
        udpDelay = Action(udp, "", 36, 284, 278, flow.CycleInputDelay);
        udpPrediction = Action(udp, "", 326, 284, 278, flow.CyclePrediction);
        udpSmoothing = Action(udp, "", 36, 325, 568, flow.ToggleUdpCorrectionSmoothing);
        udpMode = Action(udp, "", 150, 418, 240, flow.ToggleManualUdp);
        udpConnect = Action(udp, "CONNECT", 416, 418, 188, flow.ConnectUdp);
        udpStatus = Label(udp, "", 40, 389, .90f, Amber);
        Action(udp, "BACK", 36, 418, 100, flow.ReturnToMenu);

        Rect(hud, 14, 10, 502, 58, new Color(22, 19, 37, 245));
        Rect(hud, 14, 10, 3, 58, Mint);
        hudTitle = Label(hud, "", 28, 17, .96f, Mint);
        hudStatus = Label(hud, "", 28, 41, .90f);
        Action(hud, "MENU", 14, 429, 92, game.OpenMain);

        practice = Layer();
        Rect(practice, 326, 335, 298, 132, new Color(31, 28, 49, 245));
        Rect(practice, 326, 335, 298, 2, Mint);
        Label(practice, "MOVEMENT LAB   /   F5", 339, 345, .91f, Mint);
        practiceText = Label(practice, "", 339, 368, .79f);

        diagnostics = Layer();
        Rect(diagnostics, 274, 58, 350, 232, new Color(35, 31, 54, 250));
        Rect(diagnostics, 274, 58, 350, 2, Mint);
        Label(diagnostics, "ROLLBACK DIAGNOSTICS", 290, 75, .96f, Mint);
        diagText = Label(diagnostics, "", 290, 107, .86f);
        Action(canvas, "i", 566, 10, 58, ToggleDiagnostics);
        Refresh(flow);
    }

    public void TogglePractice() => showPractice = !showPractice;
    public void ToggleDiagnostics() => showDiagnostics = !showDiagnostics;
    public bool EditingJoinCode => steamPanel.Visible && joinCode.IsFocused;
    public void SubmitJoinCode(CoopLobby flow) => flow.JoinByCode(joinCode.Text);

    public void Refresh(CoopLobby flow)
    {
        bool inSolo = flow.InPractice;
        main.Visible = !inSolo && flow.MainMenu;
        steamPanel.Visible = !inSolo && !flow.MainMenu && !flow.Playing && flow.SteamMode;
        udp.Visible = !inSolo && !flow.MainMenu && !flow.Playing && !flow.SteamMode;
        hud.Visible = inSolo || flow.Playing;
        diagnostics.Visible = showDiagnostics;
        practice.Visible = inSolo && showPractice;
        var steam = steamPanel.Visible || showDiagnostics ? flow.ReadSteamLobby() : default;
        if (steamPanel.Visible)
        {
            bool canJoin = steam.Online && !steam.Busy && !steam.InLobby && !flow.Connecting;
            host.IsEnabled = join.IsEnabled = joinCode.IsEnabled = canJoin;
            invite.IsEnabled = inviteFriend.IsEnabled = friendPrev.IsEnabled = friendNext.IsEnabled =
                steam.IsHost && !flow.Connecting;
            ready.IsEnabled = steam.InLobby && !flow.Connecting;
            ready.Text = steam.LocalReady ? "UNREADY" : "READY";
            steamMembers.Text = steam.InLobby
                ? $"You: {Safe(steam.LocalName, 18)} [{(steam.LocalReady ? "ready" : "waiting")}]    Peer: {Safe(steam.PeerName, 18)}"
                : "No active lobby";
            steamCode.Text = steam.InLobby
                ? $"Lobby ID: {steam.LobbyId}   /   Peer {(steam.PeerReady ? "ready" : "waiting")}"
                : "Join with a lobby ID or accept an invite in Steam.";
            steamFriend.Text = steam.IsHost ? $"Friend: {Safe(steam.SelectedFriendName, 20)}" : "";
            steamInitDetail.Text = Safe(steam.InitializationDetail, 75);
            steamStatus.Text = flow.Error ?? flow.ReadyStatus ?? (flow.Connecting ? "Connecting to Steam peer..." : steam.Status);
        }
        if (udp.Visible)
        {
            udpSlot.Text = $"ARCHER {flow.Slot + 1}";
            udpPort.Text = $"UDP PORT   {flow.Port}{(flow.Field == 1 ? " |" : "")}";
            udpPeer.Text = $"PEER   {flow.Remote}{(flow.Field == 2 ? " |" : "")}";
            udpLatency.Text = flow.SimulatedLatency == 0
                ? "SIMULATED LATENCY   OFF" : $"SIMULATED LATENCY   +{flow.SimulatedLatency} ms OUTBOUND";
            udpDelay.Text = flow.ManualUdp ? $"INPUT DELAY   {flow.UdpInputDelay} TICKS" : "INPUT DELAY   AUTO";
            udpPrediction.Text = flow.ManualUdp ? $"ROLLBACK WINDOW   {flow.UdpPrediction} TICKS" : "ROLLBACK WINDOW   AUTO";
            udpMode.Text = flow.ManualUdp ? "MODE   MANUAL" : "MODE   AUTO PROFILE";
            udpConnect.Text = flow.ManualUdp ? "CONNECT" : "READY";
            udpSmoothing.Text = $"CORRECTION SMOOTHING   {(flow.UdpCorrectionSmoothing ? "ON" : "OFF")}   /   F6";
            udpMode.IsEnabled = udpLatency.IsEnabled = !flow.Connecting;
            udpDelay.IsEnabled = udpPrediction.IsEnabled = flow.ManualUdp && !flow.Connecting;
            udpConnect.IsEnabled = udpSlot.IsEnabled = udpPort.IsEnabled = udpPeer.IsEnabled = !flow.Connecting;
            udpStatus.Text = flow.Error ?? flow.ReadyStatus ?? (flow.Connecting ? "Connecting..." : "");
        }

        var n = flow.Network;
        var world = flow.World;
        if (inSolo)
        {
            var actor = world.Actors[0];
            if (!ReferenceEquals(practiceWorld, world))
            {
                practiceWorld = world;
                lastPracticeEdge = 0;
            }
            if (actor.Pressed != 0)
                lastPracticeEdge = (CoopInput)actor.Pressed;
            hudTitle.Text = flow.PracticePaused ? "SOLO PRACTICE   /   PAUSED" : "SOLO PRACTICE";
            hudStatus.Text = $"Arrows {actor.Ammo}   {Status(actor)}   Hits {world.Stats.Hits}   R Reset{(world.Seeking ? "" : "   Seek off")}";
            if (showPractice)
            {
                int age = actor.Dash != 0 ? world.Tick - actor.DashStarted + 1 : 0;
                string move = actor.CatchStop > 0 ? "CATCH STOP" : actor.Slide != 0 ? "SLIDE" :
                    age > world.Tuning.DodgeTicks ? "STALL" : actor.Dash != 0 ? "DODGE" :
                    actor.Ledge != 0 ? "LEDGE" : actor.Boost > 0 ? "BOOST" : "FREE";
                practiceText.Text = $"Tick {world.Tick}  {move}   Dodge {age}   CD {actor.Cooldown}\n" +
                    $"VX {actor.Vx}   VY {actor.Vy}   Coyote {actor.Coyote}\n" +
                    $"Jump buffer {actor.JumpBuffer}   Hold {actor.JumpHold}   Catch {actor.CatchStop}\n" +
                    $"Last edge {(lastPracticeEdge == 0 ? "-" : lastPracticeEdge.ToString())}\n" +
                    $"Wings {(actor.Wings > 0 ? "yes" : "no")}  Pad {actor.LastPad}  Miracle {actor.MiracleTick}";
            }
        }
        else if (flow.Playing)
        {
            var a = world.Actors[0];
            var b = world.Actors[1];
            hudTitle.Text = $"CO-OP   /   YOU ARE ARCHER {flow.Slot + 1}";
            if (!flow.SteamMode)
                hudTitle.Text += $"   /   F6 SMOOTH {(flow.UdpCorrectionSmoothing ? "ON" : "OFF")}";
            hudStatus.Text = $"P1  {a.Ammo} arrows / {Status(a)}    P2  {b.Ammo} arrows / {Status(b)}";
        }

        if (showDiagnostics)
            diagText.Text = world != null && (flow.Playing || flow.Connecting)
                ? $"{Safe(flow.Route, 34)}\nTick {world.Tick}   RTT {n.LastPing} ms\nAverage {n.AveragePing:0} ms   Jitter {n.Jitter:0.0} ms\nAhead {n.FramesAhead:0.0}f   Stalls {n.Stalls}\nRollbacks {n.Rollbacks}   Last {flow.Resimulated}f   Max {n.MaxRollback}f\nInput delay {flow.InputDelay}f   Limit {flow.Prediction}f\nHits {world.Stats.Hits}   Enemy shots {world.Stats.EnemyShots}\nTiles {world.Stats.BrokenTiles}/{world.Stats.FallenTiles}   Wraps {world.Stats.Wraps}" +
                    (flow.SteamMode ? "" : $"\nCorrection smoothing {(flow.UdpCorrectionSmoothing ? "on" : "off")}   F6")
                : flow.ReadyStatus?.Replace("   |   ", "\n") ?? $"{(inSolo ? "Solo practice" : "No rollback session")}\nSteam: {(steam.Online ? "Online" : "Unavailable")}\nRelay access: {Safe(steam.RelayAvailability, 25)}\n{Safe(flow.Error ?? "", 37)}";
    }

    private static string Status(CoopWorld.Actor actor) =>
        actor.Respawn != 0 ? "respawning" : actor.Shield != 0 ? "shield" : "exposed";

    public void Update(GameTime gameTime, int width, int height)
    {
        float zoom = Math.Min(width / (float)Width, height / (float)Height);
        if (zoom <= 0)
            return;
        gum.Renderer.Camera.Zoom = zoom;
        canvas.X = (width / zoom - Width) / 2;
        canvas.Y = (height / zoom - Height) / 2;
        gum.Update(gameTime);

    }

    public void Draw() => gum.Draw();
    public void Close() => gum.Uninitialize();

    private ContainerRuntime Layer()
    {
        var layer = new ContainerRuntime { Width = Width, Height = Height, HasEvents = false };
        canvas.Children.Add(layer);
        return layer;
    }

    private ContainerRuntime Page()
    {
        var page = Layer();
        Rect(page, 0, 0, Width, Height, Night);
        Rect(page, 14, 14, 612, 452, Panel);
        Rect(page, 14, 14, 3, 452, Mint);
        return page;
    }

    private static void Header(ContainerRuntime layer, string title, string subtitle)
    {
        Label(layer, title, 36, 35, 1.8f);
        Label(layer, subtitle, 38, 80, 1.0f, Mint);
    }

    private static void Rect(ContainerRuntime layer, int x, int y, int width, int height, Color color) =>
        layer.Children.Add(new RectangleRuntime
        {
            X = x, Y = y, Width = width, Height = height, IsFilled = true, FillColor = color, StrokeWidth = 0
        });

    private static TextRuntime Label(ContainerRuntime layer, string text, int x, int y, float scale, Color? color = null)
    {
        var label = new TextRuntime { X = x, Y = y, Text = text, FontScale = scale, Color = color ?? Ink };
        layer.Children.Add(label);
        return label;
    }

    private static Button Action(ContainerRuntime layer, string text, int x, int y, int width, Action click)
    {
        var button = new Button { X = x, Y = y, Width = width, Height = 38, Text = text };
        button.Visual.Name = text;
        button.Visual.HeightUnits = DimensionUnitType.Absolute;
        button.Visual.Height = 38;
        if (button.Visual is ButtonVisual styled)
        {
            styled.BackgroundColor = text is "PLAY ON STEAM" or "CREATE LOBBY" or "READY" or "i"
                ? new Color(33, 108, 107) : new Color(63, 53, 86);
            styled.ForegroundColor = Ink;
            styled.FocusedIndicatorColor = Mint;
        }
        button.Click += (_, _) => click();
        layer.Children.Add(button.Visual);
        return button;
    }

    private static string Safe(string text, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";
        return string.Create(Math.Min(max, text.Length), text, (span, source) =>
        {
            for (int i = 0; i < span.Length; i++)
                span[i] = source[i] is >= ' ' and <= '~' ? source[i] : '?';
        });
    }
}
