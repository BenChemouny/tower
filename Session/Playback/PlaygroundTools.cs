using System;
using System.Collections.Generic;

using Tower.Simulation;

namespace Tower.Session.Playback;

internal sealed class PlaygroundTools
{
    public const int MaxForecastFrames = 18;
    public const int MaxDelayTicks = 12;
    private readonly Queue<CoopInput> pending = new(MaxDelayTicks + 1);
    private readonly byte[] snapshot = new byte[CoopWorld.StateSize];
    private CoopWorld forecast;

    public int ForecastFrames { get; private set; }
    public int DelayTicks { get; private set; }

    public void AdjustForecast(int delta) =>
        ForecastFrames = Math.Clamp(ForecastFrames + delta, 0, MaxForecastFrames);

    public void AdjustDelay(int delta)
    {
        int next = Math.Clamp(DelayTicks + delta, 0, MaxDelayTicks);
        if (next == DelayTicks)
            return;
        DelayTicks = next;
        ResetInputs();
    }

    public void ResetInputs()
    {
        pending.Clear();
        for (int i = 0; i < DelayTicks; i++)
            pending.Enqueue(0);
    }

    public CoopInput ApplyDelay(CoopInput sampled)
    {
        pending.Enqueue(sampled);
        return pending.Dequeue();
    }

    public CoopWorld Predict(CoopWorld live, CoopInput held, bool seeking)
    {
        if (ForecastFrames == 0)
            return null;

        if (forecast == null || forecast.Tuning != live.Tuning || forecast.Arena != live.Arena)
            forecast = new CoopWorld(live.Tuning, solo: true, arena: live.Arena);
        live.Save(snapshot);
        forecast.Load(snapshot);

        // Honor controls already queued by the delay. Beyond those, assume the current buttons stay held.
        int frames = 0;
        foreach (var input in pending)
        {
            forecast.Step(input, 0, seeking);
            if (++frames == ForecastFrames)
                return forecast;
        }
        for (; frames < ForecastFrames; frames++)
            forecast.Step(held, 0, seeking);

        return forecast;
    }
}
