using System;
using System.IO;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Session.Playback;
using Tower.Simulation;

namespace Tower.Session;

internal sealed partial class SessionController
{
    private PracticeReplay practiceReplay;
    private PracticeReplay.Playback playback;

    public event Action<BossCue> RestoreBossCue;

    public bool Recording => practiceReplay != null;
    public string ReplayStatus { get; private set; } = "";
    public bool InReplay => playback != null;
    public int ReplayFrame => playback?.Position ?? 0;
    public int ReplayLength => playback?.FrameCount ?? 0;
    public CoopInput ReplayInput => playback?.AppliedInput ?? 0;
    public string ReplayError { get; private set; }

    // Quarter-frame units keep playback pacing exact at each supported speed.
    private static ReadOnlySpan<int> ReplayRates => [1, 2, 4, 8, 16];
    private int replayRateIndex = 2, replayRemainder;
    public double ReplaySpeed => ReplayRates[replayRateIndex] / 4.0;

    public void CycleReplaySpeed()
    {
        replayRateIndex = (replayRateIndex + 1) % ReplayRates.Length;
        replayRemainder = 0;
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
            if (practice.Arena.IsBossLevel && RestoreBossCue != null)
            {
                // Regenerate recent cosmetic history silently, including when
                // the target lands exactly on a replay checkpoint.
                int target = Math.Clamp(frame, 0, playback.FrameCount);
                playback.Seek(Math.Max(0, target - 240));
                while (playback.Position < target && playback.Advance())
                    foreach (var cue in practice.BossCues) RestoreBossCue(cue);
            }
            else playback.Seek(frame);
            ReplayError = null;
        }
        catch (InvalidDataException failure)
        {
            ReplayError = failure.Message;
        }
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

    public void TogglePracticeRecording()
    {
        if (!InPlayground || Tutorial != null || Drill != null)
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

    private void RecordPracticeStep(CoopInput input)
    {
        try
        {
            practiceReplay?.Write(practice, input, practiceAssist);
        }
        catch (IOException failure)
        {
            EndPracticeRecording();
            ReplayStatus = "Recording write failed.";
            Console.Error.WriteLine(failure.Message);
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
}
