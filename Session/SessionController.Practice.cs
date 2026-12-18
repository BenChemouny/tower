using System;
using System.IO;
using System.Text.Json;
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
    private ShotAssistMode practiceAssist = ShotAssistMode.Both;
    private CoopInput heldPlaygroundInput;
    private bool pausedBeforeDrill;

    public bool InPractice => practice != null;
    public bool PracticePaused => practicePaused;
    public ShotAssistMode Assist => playback?.Assist ?? practiceAssist;
    public bool InPlayground { get; private set; }
    public TutorialLesson Tutorial { get; private set; }
    public MovementLab Lab { get; private set; }
    public PlaygroundTools Playground { get; } = new();
    public IPlaygroundDrill Drill { get; private set; }
    public LevelFile DisplayLevel => Drill?.Room ?? SelectedLevel;
    public bool CanChangeWeapon => InPlayground && Tutorial == null && Drill == null && !Recording && practice.Solo;

    private static CoopWorld CreatePracticeWorld(ArenaDefinition arena, int players, int weaponMask, bool playRun, MatchRules? rules) =>
        new(GameplayConfiguration.Current with { Rules = rules ?? MatchRules.Default }, arena: arena, playerCount: players,
            peltastMask: weaponMask & 15, chakramMask: weaponMask >> 4, playRun: playRun);

    public void OpenPractice(bool playground = false, LevelFile level = null, int players = 1, int weaponMask = 0, bool playRun = false, MatchRules? rules = null)
    {
        Leave();
        SelectLevel(level);
        InPlayground = playground;
        ReplayStatus = "";
        if (playground && level is { Tutorial: not TutorialKind.None })
            Tutorial = new TutorialLesson(level);
        practice = Tutorial?.World ?? CreatePracticeWorld(level?.Arena, players, weaponMask, playRun && !playground, rules);
        if (InPlayground && Tutorial == null) Playground.ResetWeapons(practice);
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
        practiceAssist = default;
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

    public void StartBlockDrill() => SetDrill(new PerfectBlockDrill());
    public void StartReviveDrill() => StartReviveDrill(false);
    public void StartRescueOnly() => StartReviveDrill(true);

    private void StartReviveDrill(bool rescueOnly) =>
        SetDrill(new ReviveDrill(rescueOnly, (Drill as ReviveDrill)?.World.Tuning.Player.Respawn));

    public string ReviveReloadStatus { get; private set; }

    public void ReloadReviveSettings(string file = "player.json")
    {
        if (Drill is not ReviveDrill revive) return;
        try
        {
            var settings = GameplayConfiguration.ReadPlayer(file).Respawn;
            SetDrill(new ReviveDrill(revive.RescueOnly, settings));
            ReviveReloadStatus = "Respawn settings reloaded";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            ReviveReloadStatus = "Check player.json. Kept previous settings.";
            Console.Error.WriteLine(e.Message);
        }
    }

    public void ExitDrill() => SetDrill(null);

    private void SetDrill(IPlaygroundDrill next)
    {
        if (!InPlayground || Tutorial != null || Recording || next == null && Drill == null) return;
        if (Drill == null)
        {
            pausedBeforeDrill = practicePaused;
            practicePaused = false;
        }
        else if (next == null)
            practicePaused = pausedBeforeDrill;
        ReviveReloadStatus = null;
        Drill = next;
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
        if (Drill != null && before != Playground.DelayTicks) ResetPractice();
    }

    public void ResetPractice()
    {
        if (practice == null || InReplay)
            return;
        if (Tutorial != null)
        {
            Tutorial.Restart();
            practice = Tutorial.World;
            ResetDrillInputs();
            return;
        }
        if (Drill != null)
        {
            if (Drill is ReviveDrill revive) StartReviveDrill(revive.RescueOnly);
            else StartBlockDrill();
            return;
        }
        if (Lab != null)
        {
            SelectMovementDrill(Lab.Selected);
            return;
        }
        EndPracticeRecording();
        practice = CreatePracticeWorld(practice.Arena, practice.PlayerCount, practice.WeaponMask, practice.InRun, practice.Tuning.Rules);
        if (InPlayground) Playground.ResetWeapons(practice);
        Playground.ResetInputs();
        PresentationReset?.Invoke();
    }

    public void ToggleSeeking()
    {
        if (practice != null && !InReplay && Lab == null && Drill == null)
            practiceAssist = practiceAssist == default ? ShotAssistMode.Both : default;
    }

    public void ToggleLaunchAssist()
    {
        if (InPlayground && !InReplay && Drill == null)
            practiceAssist = practiceAssist with { Launch = !practiceAssist.Launch };
    }

    public void ToggleFlightAssist()
    {
        if (InPlayground && !InReplay && Drill == null)
            practiceAssist = practiceAssist with { Flight = !practiceAssist.Flight };
    }

    public CoopWorld Forecast() => InPlayground && Tutorial == null
        ? Playground.Predict(World, heldPlaygroundInput, practiceAssist, Drill)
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
        if (Tutorial != null)
        {
            int tick = practice.Tick;
            Tutorial.Step(sampled);
            if (practice != Tutorial.World)
            {
                practice = Tutorial.World;
                PresentationReset?.Invoke();
            }
            if (practice.Tick != tick) Feedback?.Invoke(FeedbackFrame.Capture(practice));
            return;
        }
        if (Drill != null)
        {
            Drill.Step(Playground, sampled);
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
        practice.Step(inputs, practiceAssist);
        localClip.Capture(practice);
        if (practice.RunEnded)
            practicePaused = false;
        Lab?.AfterStep(practice, input, before, shotsBefore);
        RecordPracticeStep(input);
        AdvanceSpawnInput();
        Feedback?.Invoke(FeedbackFrame.Capture(practice));
    }
}
