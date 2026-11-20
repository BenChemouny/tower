using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Tower;

internal sealed class CoopLobby : IDisposable
{
    private readonly ArenaView arenaView;
    private readonly MatchSession match;
    public string ReadyStatus => match.ReadyStatus;
    public bool ManualUdp { get; private set; }
    public void ToggleManualUdp() => ManualUdp = !ManualUdp;
    private readonly RemoteArcherView remoteView = new();
    private CoopWorld practice;
    private bool practicePaused, practiceDark;
    private int heardMiracleTick;
    private readonly Microsoft.Xna.Framework.Audio.SoundEffect miracleSound;
    private bool steamMode;
    private static readonly int[] LatencyOptions = { 0, 30, 60, 100, 150, 200 };
    private int latencyIndex;
    public int SimulatedLatency => LatencyOptions[latencyIndex];
    public void CycleLatency() => latencyIndex = (latencyIndex + 1) % LatencyOptions.Length;

    public bool UdpCorrectionSmoothing { get; private set; } = true;
    private bool SmoothRemoteCorrections => steamMode || UdpCorrectionSmoothing;

    public void ToggleUdpCorrectionSmoothing()
    {
        UdpCorrectionSmoothing = !UdpCorrectionSmoothing;
        remoteView.Reset();
        if (Playing)
            remoteView.Update(World.Actors[1 - match.Slot]);
    }

    public byte UdpInputDelay { get; private set; } = GekkoSession.DefaultLocalDelay;
    public byte UdpPrediction { get; private set; } = GekkoSession.DefaultPrediction;
    public void CycleInputDelay() => UdpInputDelay = UdpInputDelay == 6 ? (byte)0 : (byte)(UdpInputDelay + 1);
    public void CyclePrediction() => UdpPrediction = UdpPrediction == 18 ? (byte)6 : (byte)(UdpPrediction + 2);
    public byte InputDelay => match.InputDelay ?? UdpInputDelay;
    public byte Prediction => match.Prediction ?? UdpPrediction;

    private int udpSlot;
    private int field;
    private string port = "7000";
    private string remote = "127.0.0.1:7001";

    public double FramePacingSeconds => match.FramePacingSeconds;

    public bool EditingJoinCode { get; set; }
    public bool MainMenu { get; set; } = true;
    public bool SteamMode => steamMode;
    public bool Playing => match.Playing;
    public bool Connecting => match.Connecting;
    public string Error => match.Error;
    public int Slot => Playing ? match.Slot : udpSlot;
    public string Port => port;
    public string Remote => remote;
    public int Field => this.field;
    public bool InPractice => practice != null;
    public bool PracticePaused => practicePaused;
    public CoopWorld World => practice ?? match.World;
    public void OpenPractice()
    {
        LeaveMatch();
        MainMenu = false;
        practice = new CoopWorld(GameplayConfiguration.Current, solo: true);
        practicePaused = practiceDark = false;
    }
    public GekkoSession.NetworkStatus Network => match.Stats;
    public int Resimulated => match.Resimulated;
    public string Route => match.Route ?? (SimulatedLatency == 0 ? "DIRECT UDP" : $"UDP / +{SimulatedLatency} ms outbound");

    public void OpenLobby(bool useSteam)
    {
        LeaveMatch();
        MainMenu = false;
        steamMode = useSteam;
        match.Error = null;
    }

    public void ReturnToMenu()
    {
        LeaveMatch();
        MainMenu = true;
        match.Error = null;
    }

    public void JoinByCode(string code)
    {
        if (ulong.TryParse(code.Trim(), out ulong id) && id != 0)
            JoinSteamInvite(id);
        else
            match.Error = "Enter a valid Steam lobby ID.";
    }

    public void SelectUdpField(int index) => field = index;

    public CoopLobby(GraphicsDevice device, SteamCoopLobby steam, string recordingPath)
    {
        match = new MatchSession(steam, recordingPath);
        steamMode = match.SteamOnline;
        arenaView = new ArenaView(device);
        try
        {
            var sample = new byte[3600];
            for (int i = 0; i < sample.Length / 2; i++)
            {
                short value = (short)(6500 * (1 - i / 1800.0) *
                    Math.Sin(i * (i < 700 ? .20 : .30)));
                System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(sample.AsSpan(i * 2), value);
            }
            miracleSound = new Microsoft.Xna.Framework.Audio.SoundEffect(sample, 22050,
                Microsoft.Xna.Framework.Audio.AudioChannels.Mono);
        }
        catch (Microsoft.Xna.Framework.Audio.NoAudioHardwareException)
        {
            // The practice readout still indicates a successful cancel.
        }
    }

    public void Text(char character)
    {
        if (MainMenu || steamMode || Connecting || !char.IsAsciiDigit(character) && (field != 2 || character is not ('.' or ':')))
            return;
        if (field == 1 && port.Length < 5)
            port += character;
        else if (field == 2 && remote.Length < 21)
            remote += character;
    }

    public void QueueSteamInvite(ulong id)
    {
        MainMenu = false;
        steamMode = true;
        match.QueueSteamInvite(id);
    }

    public void JoinSteamInvite(ulong id)
    {
        if (match.IsSteamLobby(id))
            return;
        LeaveMatch();
        MainMenu = false;
        steamMode = true;
        match.Error = null;
        match.JoinSteamLobby(id);
    }

    public void LeaveMatch()
    {
        match.Leave();
        practice = null;
        heardMiracleTick = 0;
        remoteView.Reset();
    }

    public void Update(HostInput keys)
    {
        if (keys.Pressed(Keys.F4))
        {
            OpenLobby(!MainMenu && !steamMode);
            return;
        }

        if (practice != null)
        {
            if (keys.Pressed(Keys.F1))
                ReturnToMenu();
            else
            {
                if (keys.Pressed(Keys.R))
                {
                    practice = new CoopWorld(GameplayConfiguration.Current, solo: true) { Seeking = practice.Seeking };
                    heardMiracleTick = 0;
                }
                if (keys.Pressed(Keys.H))
                    practice.Seeking = !practice.Seeking;
                if (keys.Pressed(Keys.F))
                    practiceDark = !practiceDark;
                if (keys.Pressed(Keys.Enter))
                    practicePaused = !practicePaused;
                if (!practicePaused)
                {
                    practice.Step(Encode(ArcherInput.Read(keys)), 0);
                    PlayMiracle(practice, 0, 0);
                }
            }
            return;
        }

        if (!MainMenu && !steamMode && keys.Pressed(Keys.F6) && keys.IsActive)
            ToggleUdpCorrectionSmoothing();

        if (match.Active)
        {
            if (keys.Pressed(Keys.F1))
                LeaveMatch();
            else
            {
                CoopInput input = keys.IsActive && (!steamMode || !match.SteamOverlayActive)
                    ? Encode(ArcherInput.Read(keys)) : 0;
                match.Update(input);
                if (!match.Active)
                {
                    heardMiracleTick = 0;
                    remoteView.Reset();
                }
                else if (match.World is { } world)
                {
                    if (Playing && SmoothRemoteCorrections)
                        remoteView.Update(world.Actors[1 - match.Slot], match.RemoteCorrection);
                    PlayMiracle(world, match.Slot, Prediction + 1);
                }
            }
            return;
        }

        if (MainMenu)
        {
            if (keys.Pressed(Keys.Enter))
                OpenLobby(true);
            return;
        }

        if (steamMode)
        {
            UpdateSteam(keys);
            return;
        }

        if (keys.Pressed(Keys.L))
            CycleLatency();
        if (keys.Pressed(Keys.Up))
            field = (field + 2) % 3;
        if (keys.Pressed(Keys.Down) || keys.Pressed(Keys.Tab))
            field = (field + 1) % 3;
        if (field == 0 && (keys.Pressed(Keys.Left) || keys.Pressed(Keys.Right)))
            ToggleUdpSlot();
        if (keys.Pressed(Keys.Back))
        {
            if (field == 1 && port.Length > 0) port = port[..^1];
            if (field == 2 && remote.Length > 0) remote = remote[..^1];
        }
        if (keys.Pressed(Keys.Delete))
        {
            if (field == 1) port = "";
            if (field == 2) remote = "";
        }
        if (keys.Pressed(Keys.Enter))
            ConnectUdp();
    }

    public void ToggleUdpSlot()
    {
        bool defaultPeer = remote == $"127.0.0.1:{7001 - udpSlot}";
        bool defaultPort = port == $"{7000 + udpSlot}";
        udpSlot = 1 - udpSlot;
        if (defaultPeer)
            remote = $"127.0.0.1:{7001 - udpSlot}";
        if (defaultPort)
            port = $"{7000 + udpSlot}";
    }

    public void ConnectUdp() =>
        match.ConnectUdp(udpSlot, port, remote, SimulatedLatency, ManualUdp, UdpInputDelay, UdpPrediction);

    public SteamLobbyStatus ReadSteamLobby() => match.ReadSteamLobby();
    public void HostSteamLobby() => match.HostSteamLobby();
    public void InviteThroughSteam() => match.InviteThroughSteam();
    public void SelectSteamFriend(int direction) => match.SelectSteamFriend(direction);
    public void InviteSelectedSteamFriend() => match.InviteSelectedSteamFriend();

    public void ToggleSteamReady()
    {
        match.Error = null;
        match.ToggleSteamReady();
    }

    private void UpdateSteam(HostInput keys)
    {
        if (!match.SteamOverlayActive)
        {
            if (keys.Pressed(Keys.F1))
            {
                LeaveMatch();
                match.Error = null;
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
            else if (!EditingJoinCode && keys.Pressed(Keys.Enter) && !match.InSteamLobby)
                HostSteamLobby();
        }

        match.StartSteamWhenReady();
    }

    private void PlayMiracle(CoopWorld world, int player, int safeAge)
    {
        int tick = world.Actors[player].MiracleTick;
        if (tick <= heardMiracleTick || world.Tick - tick < safeAge)
            return;
        heardMiracleTick = tick;
        miracleSound?.Play(.45f, 0, 0);
    }

    private static CoopInput Encode(ArcherInput a)
    {
        CoopInput input = 0;
        if (a.Direction.X < 0) input |= CoopInput.Left;
        if (a.Direction.X > 0) input |= CoopInput.Right;
        if (a.Direction.Y < 0) input |= CoopInput.Up;
        if (a.Direction.Y > 0) input |= CoopInput.Down;
        if (a.Jump) input |= CoopInput.Jump;
        if (a.Shoot) input |= CoopInput.Shoot;
        if (a.Dodge) input |= CoopInput.Dodge;
        if (a.DodgeAlt) input |= CoopInput.DodgeAlt;
        if (a.ShootAlt) input |= CoopInput.ShootAlt;
        return input;
    }

    public void Render(Matrix transform)
    {
        if (Playing || InPractice)
            arenaView.Render(World, InPractice ? 0 : match.Slot, InPractice && practiceDark,
                Playing && SmoothRemoteCorrections ? remoteView.Position : null, transform);
    }

    public void Dispose()
    {
        LeaveMatch();
        arenaView.Dispose();
        miracleSound?.Dispose();
    }
}
