using System;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Session.Steam;
using Tower.Simulation;

namespace Tower.Session;

// Advances the match from sampled input. Hosts own screen navigation, input
// bindings, and the lifetime of rendered/audio effects.
internal sealed partial class SessionController : IDisposable
{
    public MatchSession Match { get; }
    public event Action<FeedbackFrame> Feedback;
    public event Action PresentationReset;
    public event Action<CoopWorld> OnlineAdvanced;
    public bool Playing => Match.Playing;
    public bool Connecting => Match.Connecting;

    public CoopWorld World => BlockDrill?.World ?? practice ?? Match.World;
    public LevelFile SelectedLevel { get; private set; }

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
            UpdateReplay();
        else if (InPractice)
            UpdatePractice(sampled, additionalInputs);
        else if (Match.Active)
            UpdateMatch(sampled, additionalInputs);
    }

    private void UpdateMatch(CoopInput sampled, ulong additionalInputs)
    {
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

    public void Dispose() => Leave();
}
