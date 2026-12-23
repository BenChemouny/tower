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

    public CoopWorld World => Drill?.World ?? practice ?? Match.World;
    public LevelFile SelectedLevel { get; private set; }

    public SessionController(SteamCoopLobby steam, string recordingPath)
    {
        Match = new MatchSession(steam, recordingPath, frame => Feedback?.Invoke(frame));
    }

    private Playback.RoundClip localClip = new();
    public CoopWorld RenderWorld => InPractice ? localClip.Frame(World) : Match.RenderWorld;

    // Give the last impact and Bell Eye's defeat animation time to finish.
    public bool ResultsReady => Tutorial == null && !InReplay && World is { RunEnded: true, WatchingRound: false } world &&
        world.Tick - world.RunEndTick >= (world.InRelay ? CoopWorld.ResultDelay : 60) && (InPractice || Match.ResultConfirmed);
    private CoopInput resultCommand;
    public bool RetryPending => resultCommand != 0;

    public void ReplayRound()
    {
        if (ResultsReady && !RetryPending && World.Phase == CoopWorld.RunPhase.RoundOver && (InPractice || Match.Loadout.Host))
            resultCommand = CoopWorld.ReplayRound;
    }

    public void RetryBoss()
    {
        if (ResultsReady && !RetryPending && World.BossCheckpoint > 0 && (InPractice || Match.Loadout.Host))
            resultCommand = CoopWorld.RetryBoss;
    }

    public void RetryRun()
    {
        if (ResultsReady && !RetryPending && (InPractice || Match.Loadout.Host))
            resultCommand = World.Phase == CoopWorld.RunPhase.RoundOver ? CoopWorld.ContinueRound : CoopWorld.RetryRun;
    }

    private CoopInput pendingSpawn;
    private bool spawnRelease;

    public bool CanSpawn(CoopInput command) => (Playing || (InPractice && !InReplay && Lab == null && Drill == null && Tutorial == null)) && pendingSpawn == 0 &&
        !World.InRun && World.HasSpawnSlot(command);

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
        resultCommand = 0;
        localClip = new();
        EndPracticeRecording();
        playback = null;
        SelectedLevel = null;
        ReplayError = null;
        InPlayground = false;
        Drill = null;
        Tutorial = null;
        Lab = null;
        Playground.ResetInputs();
        heldPlaygroundInput = 0;
        stepRequested = false;
        Match.Leave();
        pendingSpawn = 0;
        spawnRelease = false;
        practice = null;
        practiceAssist = ShotAssistMode.Both;
        PresentationReset?.Invoke();
    }

    public void Update(CoopInput sampled, ulong additionalInputs = 0)
    {
        int start = World?.RunStartTick ?? 0;
        var phase = World?.Phase;
        bool replaying = World?.WatchingRound == true;
        if (RetryPending) sampled = resultCommand;
        if (InReplay)
            UpdateReplay();
        else if (InPractice)
            UpdatePractice(sampled, additionalInputs);
        else if (Match.Active)
            UpdateMatch(sampled, additionalInputs);

        // Repeat the host command through input delay and network stalls.
        if (World?.RunEnded != true || World.Phase != phase || World.WatchingRound)
            resultCommand = 0;
        if (World is { InRun: true } current && (current.RunStartTick != start || replaying != current.WatchingRound))
            PresentationReset?.Invoke();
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
