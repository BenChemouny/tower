using System;
using System.IO;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Session.Steam;
using Tower.Simulation;

namespace Tower.Session.Playback;

// Advances the match from sampled input. Hosts own screen navigation, input
// bindings, and the lifetime of rendered/audio effects.
internal sealed class SessionController : IDisposable
{
    public MatchSession Match { get; }
    public event Action<FeedbackFrame> Feedback;
    public event Action PresentationReset;
    public event Action<CoopWorld> OnlineAdvanced;
    public bool Playing => Match.Playing;
    public bool Connecting => Match.Connecting;

    private CoopWorld practice;
    private bool practicePaused;

    public SessionController(SteamCoopLobby steam, string recordingPath)
    {
        Match = new MatchSession(steam, recordingPath, frame => Feedback?.Invoke(frame));
    }

    private CoopInput pendingSpawn;
    private bool spawnRelease;

    public bool CanSpawn(CoopInput command) => (Playing || (InPractice && !InReplay && Lab == null && BlockDrill == null)) && pendingSpawn == 0 &&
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
    public bool Seeking => playback?.Seeking ?? practiceSeeking;
    public CoopWorld World => BlockDrill?.World ?? practice ?? Match.World;
    public PerfectBlockDrill BlockDrill { get; private set; }
    public LevelFile DisplayLevel => BlockDrill == null ? SelectedLevel : PerfectBlockDrill.Level;
    private bool pausedBeforeDrill;

    public bool CanChangeWeapon => InPlayground && BlockDrill == null && !Recording && practice.Solo;

    public void ChangePlaygroundWeapon(PracticeWeapon weapon)
    {
        if (!CanChangeWeapon || practice.EquippedWeapon == weapon) return;
        Playground.SwitchWeapon(practice, weapon);
        heldPlaygroundInput &= ~(CoopInput.Shoot | CoopInput.ShootAlt);
    }

    public void ToggleBlockDrill()
    {
        if (!InPlayground || Recording) return;
        if (BlockDrill == null)
        {
            pausedBeforeDrill = practicePaused;
            practicePaused = false;
            BlockDrill = new();
        }
        else
        {
            BlockDrill = null;
            practicePaused = pausedBeforeDrill;
        }
        ResetDrillInputs();
    }

    private void ResetDrillInputs()
    {
        pendingSpawn = heldPlaygroundInput = 0;
        stepRequested = spawnRelease = false;
        Playground.ResetInputs();
        PresentationReset?.Invoke();
    }

    public void AdjustPlaygroundDelay(int delta)
    {
        int before = Playground.DelayTicks;
        Playground.AdjustDelay(delta);
        if (BlockDrill != null && before != Playground.DelayTicks) ResetPractice();
    }

    public bool InPlayground { get; private set; }
    public MovementLab Lab { get; private set; }
    public PlaygroundTools Playground { get; } = new();
    private CoopInput heldPlaygroundInput;
    public bool Recording => practiceReplay != null;
    public string ReplayStatus { get; private set; } = "";
    private bool stepRequested;
    private bool practiceSeeking = true;
    private PracticeReplay practiceReplay;
    private PracticeReplay.Playback playback;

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

        Leave();
        playback = loaded;
        replayRateIndex = 2;
        replayRemainder = 0;
        practice = loaded.World;
        practicePaused = loaded.FrameCount == 0;
        return null;
    }

    public void RestartReplay()
    {
        if (!InReplay)
            return;
        playback.Reset();
        PresentationReset?.Invoke();
        replayRemainder = 0;
        ReplayError = null;
        practicePaused = ReplayLength == 0;
        stepRequested = false;
    }

    public void SeekReplay(int frame)
    {
        if (!InReplay)
            return;
        practicePaused = true;
        replayRemainder = 0;
        stepRequested = false;
        PresentationReset?.Invoke();
        try
        {
            playback.Seek(frame);
            ReplayError = null;
        }
        catch (InvalidDataException failure)
        {
            ReplayError = failure.Message;
        }
    }

    public LevelFile SelectedLevel { get; private set; }

    public void SelectLevel(LevelFile level)
    {
        SelectedLevel = level;
        Match.Error = null;
    }

    public void ConnectUdp(int slot, string port, string remote, int latency, bool manual, byte delay, byte prediction)
    {
        Match.ConnectUdp(slot, port, remote, latency, manual, delay, prediction);
    }

    public void ToggleSteamReady()
    {
        Match.Error = null;
        Match.ToggleSteamReady();
    }

    public void OpenPractice(bool playground = false, LevelFile level = null, int players = 1, int weaponMask = 0)
    {
        Leave();
        SelectLevel(level);
        InPlayground = playground;
        ReplayStatus = "";
        practice = new CoopWorld(GameplayConfiguration.Current, playerCount: players, arena: level?.Arena, peltastMask: weaponMask & 15, chakramMask: weaponMask >> 4);
        if (InPlayground) Playground.ResetWeapons(practice);
        practicePaused = false;
    }

    public void OpenMovementLab()
    {
        var lab = new MovementLab();
        var world = lab.Restart(MovementLab.Drill.Dash);
        Leave();
        Lab = lab;
        practice = world;
        practicePaused = false;
        practiceSeeking = false;
    }

    public void SelectMovementDrill(MovementLab.Drill drill)
    {
        if (Lab == null)
            return;
        practice = Lab.Restart(drill);
        stepRequested = false;
        PresentationReset?.Invoke();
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

    public void TogglePracticeRecording()
    {
        if (!InPlayground || BlockDrill != null)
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
            LocalSaveStore.Persist?.Invoke(replay.Path);
            ReplayStatus = Path.GetFileName(replay.Path);
            Console.WriteLine($"Saved Playground replay to {replay.Path}");
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            ReplayStatus = "Could not finish recording.";
            Console.Error.WriteLine(failure.Message);
        }
    }

    public void ResetPractice()
    {
        if (practice == null || InReplay)
            return;
        if (BlockDrill != null)
        {
            BlockDrill = new();
            ResetDrillInputs();
            return;
        }
        if (Lab != null)
        {
            SelectMovementDrill(Lab.Selected);
            return;
        }
        EndPracticeRecording();
        practice = new CoopWorld(GameplayConfiguration.Current, playerCount: practice.PlayerCount, arena: practice.Arena, peltastMask: practice.WeaponMask & 15, chakramMask: practice.WeaponMask >> 4);
        if (InPlayground) Playground.ResetWeapons(practice);
        Playground.ResetInputs();
        PresentationReset?.Invoke();
    }

    public void ToggleSeeking()
    {
        if (practice != null && !InReplay && Lab == null && BlockDrill == null)
            practiceSeeking = !practiceSeeking;
    }

    public CoopWorld Forecast() => InPlayground
        ? Playground.Predict(World, heldPlaygroundInput, practiceSeeking, BlockDrill)
        : null;

    public void Leave()
    {
        EndPracticeRecording();
        playback = null;
        SelectedLevel = null;
        ReplayError = null;
        InPlayground = false;
        BlockDrill = null;
        Lab = null;
        Playground.ResetInputs();
        heldPlaygroundInput = 0;
        stepRequested = false;
        Match.Leave();
        pendingSpawn = 0;
        spawnRelease = false;
        practice = null;
        practiceSeeking = true;
        PresentationReset?.Invoke();
    }

    public void Update(CoopInput sampled, ulong additionalInputs = 0)
    {
        if (InReplay)
        {
            UpdateReplay();
            return;
        }

        if (practice != null)
        {
            heldPlaygroundInput = InPlayground ? sampled : 0;
            bool waitingForDrill = Lab is { Waiting: true, FeedTicks: 0 } && sampled == 0;
            if (stepRequested || !practicePaused)
            {
                Lab?.AdvanceGhost(stepRequested);
                if (stepRequested || !waitingForDrill)
                    AdvancePractice(sampled, additionalInputs);
                Lab?.TrackInputs(sampled);
            }
            return;
        }

        if (!Match.Active)
            return;
        int previousTick = Match.World?.Tick ?? 0;
        Match.Update(sampled | SpawnInput, additionalInputs);
        if (Match.World is { } advanced && advanced.Tick > previousTick)
        {
            AdvanceSpawnInput();
            OnlineAdvanced?.Invoke(advanced);
        }
        if (!Match.Active)
        {
            pendingSpawn = 0;
            spawnRelease = false;
            PresentationReset?.Invoke();
        }
    }

    private void AdvancePractice(CoopInput sampled, ulong additionalInputs)
    {
        stepRequested = false;
        if (BlockDrill != null)
        {
            BlockDrill.Step(Playground, sampled);
            Feedback?.Invoke(FeedbackFrame.Capture(World));
            return;
        }
        var controls = InPlayground ? Playground.ApplyDelay(sampled) : sampled;
        var input = controls | SpawnInput;
        var before = Lab != null ? practice.Actors[0] : default;
        int shotsBefore = Lab != null ? practice.Stats.Shots : 0;
        Lab?.BeforeStep(practice);
        Span<CoopInput> inputs = stackalloc CoopInput[CoopWorld.PlayerCapacity];
        inputs[0] = input;
        for (int i = 1; i < practice.PlayerCount; i++) inputs[i] = (CoopInput)(ushort)(additionalInputs >> (16 * i));
        practice.Step(inputs, practiceSeeking);
        Lab?.AfterStep(practice, input, before, shotsBefore);
        try
        {
            practiceReplay?.Write(practice, input, practiceSeeking);
        }
        catch (IOException failure)
        {
            EndPracticeRecording();
            ReplayStatus = "Recording write failed.";
            Console.Error.WriteLine(failure.Message);
        }
        AdvanceSpawnInput();
        Feedback?.Invoke(FeedbackFrame.Capture(practice));
    }

    private void UpdateReplay()
    {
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
                Feedback?.Invoke(FeedbackFrame.Capture(practice));
            if (ReplayFrame == ReplayLength)
                practicePaused = true;
        }
        catch (InvalidDataException failure)
        {
            practicePaused = true;
            ReplayError = failure.Message;
        }
    }

    public void Dispose() => Leave();
}
