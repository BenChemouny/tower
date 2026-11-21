using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Tower;

internal enum MainSubmenu { None, Tools, Replays, Settings }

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

    private CoopInput pendingSpawn;
    private bool spawnRelease;

    public bool CanSpawn(CoopInput command) => (Playing || (InPractice && !InReplay)) && pendingSpawn == 0 &&
        World.HasSpawnSlot(command);

    public void RequestSpawn(CoopInput command)
    {
        if (CanSpawn(command))
            pendingSpawn = command;
    }

    private CoopInput SpawnInput => spawnRelease ? 0 : pendingSpawn;

    private void AdvanceSpawnInput()
    {
        if (spawnRelease)
            spawnRelease = false;
        else if (pendingSpawn != 0)
        {
            pendingSpawn = 0;
            spawnRelease = true;
        }
    }

    public bool EditingJoinCode { get; set; }
    public bool MainMenu { get; set; } = true;
    public MainSubmenu Submenu { get; private set; }
    public bool SteamMode => steamMode;
    public bool Playing => match.Playing;
    public bool Connecting => match.Connecting;
    public string Error => match.Error;
    public int Slot => Playing ? match.Slot : udpSlot;
    public string Port => port;
    public string Remote => remote;
    public int Field => this.field;
    public bool InPractice => practice != null;
    public bool InReplay => playback != null;
    public int ReplayFrame => playback?.Position ?? 0;
    public int ReplayLength => playback?.FrameCount ?? 0;
    public CoopInput ReplayInput => playback?.AppliedInput ?? 0;
    // Quarter-frame units keep playback pacing exact at each supported speed.
    private static readonly int[] ReplayRates = { 1, 2, 4, 8, 16 };
    private int replayRateIndex = 2, replayRemainder;
    public double ReplaySpeed => ReplayRates[replayRateIndex] / 4.0;
    public void CycleReplaySpeed()
    {
        replayRateIndex = (replayRateIndex + 1) % ReplayRates.Length;
        replayRemainder = 0;
    }
    public string ReplayError { get; private set; }
    public bool PracticePaused => practicePaused;
    public CoopWorld World => practice ?? match.World;
    public bool InPlayground { get; private set; }
    public PlaygroundTools Playground { get; } = new();
    private CoopInput heldPlaygroundInput;
    public ArenaDisplay Display { get; private set; }
    public bool Recording => practiceReplay != null;
    public string ReplayStatus { get; private set; } = "";
    private bool stepRequested;
    private PracticeReplay practiceReplay;
    private PracticeReplay.Playback playback;

    public void OpenSubmenu(MainSubmenu page)
    {
        ReturnToMenu();
        Submenu = page;
    }

    public string OpenReplay(string path)
    {
        PracticeReplay.Playback loaded;
        try
        {
            loaded = new PracticeReplay.Playback(File.ReadAllBytes(path));
        }
        catch (InvalidDataException failure)
        {
            return failure.Message;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or FormatException or InvalidOperationException)
        {
            Console.Error.WriteLine(failure.Message);
            return "Could not load this replay.";
        }

        LeaveMatch();
        MainMenu = false;
        playback = loaded;
        replayRateIndex = 2;
        replayRemainder = 0;
        practice = loaded.World;
        Display = ArenaDisplay.Sprites;
        practiceDark = false;
        practicePaused = loaded.FrameCount == 0;
        return null;
    }

    public void RestartReplay()
    {
        if (!InReplay)
            return;
        playback.Reset();
        replayRemainder = 0;
        ReplayError = null;
        practicePaused = ReplayLength == 0;
        stepRequested = false;
        heardMiracleTick = 0;
    }

    public void SeekReplay(int frame)
    {
        if (!InReplay)
            return;
        practicePaused = true;
        replayRemainder = 0;
        stepRequested = false;
        try
        {
            playback.Seek(frame);
            ReplayError = null;
        }
        catch (InvalidDataException failure)
        {
            ReplayError = failure.Message;
        }
        heardMiracleTick = practice.Actors[0].MiracleTick;
    }

    public void ExitArena()
    {
        if (InReplay)
            OpenSubmenu(MainSubmenu.Replays);
        else if (InPlayground)
            OpenSubmenu(MainSubmenu.Tools);
        else
            ReturnToMenu();
    }

    public LevelFile SelectedLevel { get; private set; }

    public void SelectLevel(LevelFile level)
    {
        SelectedLevel = level;
        match.Arena = level?.Arena;
        match.Error = null;
    }

    public void OpenPractice(bool playground = false, LevelFile level = null)
    {
        LeaveMatch();
        MainMenu = false;
        SelectLevel(level);
        InPlayground = playground;
        Display = playground ? ArenaDisplay.Overlay : ArenaDisplay.Sprites;
        ReplayStatus = "";
        practice = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: level?.Arena);
        practicePaused = practiceDark = false;
    }

    public void TogglePracticePause()
    {
        if (InPractice && (!InReplay || ReplayFrame < ReplayLength && ReplayError == null))
        {
            practicePaused = !practicePaused;
            stepRequested = false;
        }
    }

    public void RequestPracticeStep()
    {
        if (InPractice && practicePaused)
            stepRequested = true;
    }

    public void CycleDisplay() => Display = (ArenaDisplay)(((int)Display + 1) % 3);

    public void TogglePracticeRecording()
    {
        if (!InPlayground)
            return;
        if (Recording)
            EndPracticeRecording();
        else
        {
            try
            {
                practiceReplay = new PracticeReplay(practice);
                ReplayStatus = "Recording...";
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                ReplayStatus = "Could not start recording.";
                Console.Error.WriteLine(failure.Message);
            }
        }
    }

    private void EndPracticeRecording()
    {
        var replay = practiceReplay;
        practiceReplay = null;
        if (replay == null)
            return;
        try
        {
            replay.Dispose();
            ReplayStatus = Path.GetFileName(replay.Path);
            Console.WriteLine($"Saved Playground replay to {replay.Path}");
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            ReplayStatus = "Could not finish recording.";
            Console.Error.WriteLine(failure.Message);
        }
    }

    public GekkoSession.NetworkStatus Network => match.Stats;
    public int Resimulated => match.Resimulated;
    public string Route => match.Route ?? (SimulatedLatency == 0 ? "DIRECT UDP" : $"UDP / +{SimulatedLatency} ms outbound");

    public void OpenLobby(bool useSteam, LevelFile level = null)
    {
        LeaveMatch();
        MainMenu = false;
        steamMode = useSteam;
        SelectLevel(level);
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
        if (InReplay || MainMenu || steamMode || Connecting || !char.IsAsciiDigit(character) && (field != 2 || character is not ('.' or ':')))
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
        EndPracticeRecording();
        playback = null;
        SelectedLevel = null;
        match.Arena = null;
        ReplayError = null;
        Submenu = MainSubmenu.None;
        InPlayground = false;
        Playground.ResetInputs();
        heldPlaygroundInput = 0;
        stepRequested = false;
        match.Leave();
        pendingSpawn = 0;
        spawnRelease = false;
        practice = null;
        heardMiracleTick = 0;
        remoteView.Reset();
    }

    public void Update(HostInput keys)
    {
        if (InReplay)
        {
            UpdateReplay(keys);
            return;
        }

        if (practice != null)
        {
            if (keys.Pressed(Keys.F1))
                ExitArena();
            else
            {
                if (keys.Pressed(Keys.R))
                {
                    EndPracticeRecording();
                    practice = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: practice.Arena) { Seeking = practice.Seeking };
                    Playground.ResetInputs();
                    heardMiracleTick = 0;
                }
                if (keys.Pressed(Keys.H))
                    practice.Seeking = !practice.Seeking;
                if (keys.Pressed(Keys.F))
                    practiceDark = !practiceDark;
                if (keys.Pressed(Keys.Enter))
                    TogglePracticePause();
                if (keys.Pressed(Keys.OemPeriod))
                    RequestPracticeStep();
                if (InPlayground && keys.Pressed(Keys.B))
                    CycleDisplay();
                if (InPlayground)
                    heldPlaygroundInput = Encode(ArcherInput.Read(keys));
                if (!practicePaused || stepRequested)
                {
                    stepRequested = false;
                    var controls = InPlayground ? Playground.ApplyDelay(heldPlaygroundInput) : Encode(ArcherInput.Read(keys));
                    var input = controls | SpawnInput;
                    practice.Step(input, 0);
                    try
                    {
                        practiceReplay?.Write(practice, input);
                    }
                    catch (IOException failure)
                    {
                        EndPracticeRecording();
                        ReplayStatus = "Recording write failed.";
                        Console.Error.WriteLine(failure.Message);
                    }
                    AdvanceSpawnInput();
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
                int previousTick = match.World?.Tick ?? 0;
                match.Update(input | SpawnInput);
                if (match.World?.Tick > previousTick)
                    AdvanceSpawnInput();
                if (!match.Active)
                {
                    heardMiracleTick = 0;
                    pendingSpawn = 0;
                    spawnRelease = false;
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
            return;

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

    private void UpdateReplay(HostInput keys)
    {
        if (keys.Pressed(Keys.F1))
        {
            ExitArena();
            return;
        }
        if (keys.Pressed(Keys.R))
            RestartReplay();
        if (keys.Pressed(Keys.B))
            CycleDisplay();
        if (keys.Pressed(Keys.Enter))
            TogglePracticePause();
        if (keys.Pressed(Keys.OemPeriod))
            RequestPracticeStep();
        if (practicePaused && !stepRequested)
            return;

        int frames = 1;
        if (!stepRequested)
        {
            replayRemainder += ReplayRates[replayRateIndex];
            frames = replayRemainder / 4;
            replayRemainder %= 4;
        }
        stepRequested = false;
        if (ReplayError != null)
            return;
        try
        {
            for (int i = 0; i < frames && playback.Advance(); i++)
                PlayMiracle(practice, 0, 0);
            if (ReplayFrame == ReplayLength)
                practicePaused = true;
        }
        catch (InvalidDataException failure)
        {
            practicePaused = true;
            ReplayError = failure.Message;
        }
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

    public void ConnectUdp()
    {
        if (SelectedLevel == null)
        {
            match.Error = "SELECT A LEVEL FIRST";
            return;
        }
        match.ConnectUdp(udpSlot, port, remote, SimulatedLatency, ManualUdp, UdpInputDelay, UdpPrediction);
    }

    public SteamLobbyStatus ReadSteamLobby() => match.ReadSteamLobby();
    public void HostSteamLobby() => match.HostSteamLobby();
    public void InviteThroughSteam() => match.InviteThroughSteam();
    public void SelectSteamFriend(int direction) => match.SelectSteamFriend(direction);
    public void InviteSelectedSteamFriend() => match.InviteSelectedSteamFriend();

    public void ToggleSteamReady()
    {
        if (SelectedLevel == null)
        {
            match.Error = "SELECT THE SAME LEVEL AS YOUR PEER";
            return;
        }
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
        {
            var forecast = InPlayground && Display != ArenaDisplay.Sprites
                ? Playground.Predict(practice, heldPlaygroundInput) : null;
            arenaView.Render(World, InPractice ? 0 : match.Slot, InPractice && practiceDark,
                Playing && SmoothRemoteCorrections ? remoteView.Position : null, transform,
                InPlayground || InReplay ? Display : ArenaDisplay.Sprites, forecast);
        }
    }

    public void Dispose()
    {
        LeaveMatch();
        arenaView.Dispose();
        miracleSound?.Dispose();
    }
}
