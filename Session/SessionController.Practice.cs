using System;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Session.Practice;
using Tower.Simulation;

namespace Tower.Session;

internal sealed partial class SessionController
{
    private CoopWorld practice;
    private bool practicePaused;
    private bool stepRequested;
    private bool practiceSeeking = true;
    private CoopInput heldPlaygroundInput;
    private bool pausedBeforeDrill;

    public bool InPractice => practice != null;
    public bool PracticePaused => practicePaused;
    public bool Seeking => playback?.Seeking ?? practiceSeeking;
    public bool InPlayground { get; private set; }
    public MovementLab Lab { get; private set; }
    public PlaygroundTools Playground { get; } = new();
    public PerfectBlockDrill BlockDrill { get; private set; }
    public LevelFile DisplayLevel => BlockDrill == null ? SelectedLevel : PerfectBlockDrill.Level;
    public bool CanChangeWeapon => InPlayground && BlockDrill == null && !Recording && practice.Solo;

    private static CoopWorld CreatePracticeWorld(ArenaDefinition arena, int players, int weaponMask) =>
        new(GameplayConfiguration.Current, arena: arena, playerCount: players,
            peltastMask: weaponMask & 15, chakramMask: weaponMask >> 4);

    public void OpenPractice(bool playground = false, LevelFile level = null, int players = 1, int weaponMask = 0)
    {
        Leave();
        SelectLevel(level);
        InPlayground = playground;
        ReplayStatus = "";
        practice = CreatePracticeWorld(level?.Arena, players, weaponMask);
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
        practice = CreatePracticeWorld(practice.Arena, practice.PlayerCount, practice.WeaponMask);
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

    private void UpdatePractice(CoopInput sampled, ulong additionalInputs)
    {
        heldPlaygroundInput = InPlayground ? sampled : 0;
        if (practicePaused && !stepRequested)
            return;

        bool waitingForDrill = Lab is { Waiting: true, FeedTicks: 0 } && sampled == 0;
        Lab?.AdvanceGhost(stepRequested);
        if (stepRequested || !waitingForDrill)
            AdvancePractice(sampled, additionalInputs);
        Lab?.TrackInputs(sampled);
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
        RecordPracticeStep(input);
        AdvanceSpawnInput();
        Feedback?.Invoke(FeedbackFrame.Capture(practice));
    }
}
