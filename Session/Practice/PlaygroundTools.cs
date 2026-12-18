using System;
using System.Collections.Generic;

using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Session.Practice;

// Forecasts reuse the drill's input filter and scripted events on a snapshot.
// Advance must only mutate the supplied world, never the live drill's readouts.
internal interface IPlaygroundDrill
{
    CoopWorld World { get; }
    LevelFile Room { get; }
    bool CanForecast(int frames) => true;
    CoopInput Controls(CoopInput sampled);
    void Advance(CoopWorld world, CoopInput input);
    void Step(PlaygroundTools tools, CoopInput sampled);
}

internal sealed class PlaygroundTools
{
    public const int MaxForecastFrames = 18;
    public const int MaxDelayTicks = 12;
    private readonly Queue<CoopInput> pending = new(MaxDelayTicks + 1);
    private readonly byte[] snapshot = new byte[CoopWorld.StateSize];
    private CoopWorld forecast;
    private int bowAmmo, spearAmmo;

    public void ResetWeapons(CoopWorld world)
    {
        bowAmmo = world.Tuning.Player.StartingArrows;
        spearAmmo = world.Tuning.Peltast.InventoryCapacity;
    }

    public void SwitchWeapon(CoopWorld world, PracticeWeapon weapon)
    {
        if (weapon == world.EquippedWeapon) return;
        switch (world.EquippedWeapon)
        {
            case PracticeWeapon.Bow: bowAmmo = world.Actors[0].Ammo; break;
            case PracticeWeapon.Peltast: spearAmmo = world.Actors[0].Ammo; break;
        }
        world.EquipPracticeWeapon(weapon, weapon switch
        {
            PracticeWeapon.Bow => bowAmmo,
            PracticeWeapon.Peltast => spearAmmo,
            PracticeWeapon.Chakram => 0,
            _ => throw new ArgumentOutOfRangeException(nameof(weapon))
        });
        // Preserve delayed movement, but never release a queued shot on the new weapon.
        for (int i = 0; i < pending.Count; i++)
            pending.Enqueue(pending.Dequeue() & ~(CoopInput.Shoot | CoopInput.ShootAlt));
    }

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

    public CoopWorld Predict(CoopWorld live, CoopInput held, bool seeking, IPlaygroundDrill drill = null) =>
        Predict(live, held, new ShotAssistMode(seeking, seeking), drill);

    public CoopWorld Predict(CoopWorld live, CoopInput held, ShotAssistMode assist, IPlaygroundDrill drill = null)
    {
        if (ForecastFrames == 0 || drill?.CanForecast(ForecastFrames) == false)
            return null;

        if (forecast == null || forecast.Tuning != live.Tuning || forecast.Arena != live.Arena || forecast.PlayerCount != live.PlayerCount)
            forecast = new CoopWorld(live.Tuning, playerCount: live.PlayerCount, arena: live.Arena);
        live.Save(snapshot);
        forecast.Load(snapshot.AsSpan(0, live.SnapshotSize));

        void Advance(CoopInput input)
        {
            if (drill == null) forecast.Step(input, 0, assist);
            else drill.Advance(forecast, input);
        }

        // Honor controls already queued by the delay. Beyond those, assume the current buttons stay held.
        int frames = 0;
        foreach (var input in pending)
        {
            Advance(input);
            if (++frames == ForecastFrames)
                return forecast;
        }
        for (; frames < ForecastFrames; frames++)
            Advance(drill == null ? held : drill.Controls(held));

        return forecast;
    }
}
