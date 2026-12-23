using System;

namespace Tower.Simulation;

public enum CollectorShot { Direct, Delayed, Moving, Bank, Crossfire, Wrapped }

public sealed record CollectorSequence
{
    public CollectorShot First { get; init; } = CollectorShot.Moving;
    public CollectorShot Second { get; init; } = CollectorShot.Crossfire;
    public CollectorShot Third { get; init; } = CollectorShot.Bank;
    public CollectorShot Fourth { get; init; } = CollectorShot.Delayed;
    public CollectorShot At(int index) => (index % 4) switch
    {
        0 => First, 1 => Second, 2 => Third, _ => Fourth
    };
}

// Keeping the optional section absent preserves the wire representation of old rooms.
public sealed record CollectorExchange
{
    internal static readonly CollectorExchange Standard = new();
    public int RecoilTicks { get; init; } = 64;
    public int ExtraTicks { get; init; } = 12;
    public int OverloadBonus { get; init; } = 45;
    public int ReturnSpeed { get; init; } = 210;
    public int PauseTicks { get; init; } = 36;
    public int EmptyHold { get; init; } = 18;
    public int DelayedTicks { get; init; } = 16;
    public int GreedyTicks { get; init; } = 14;
    public bool AssistSurvivors { get; init; } = true;
    public int RescueTicks { get; init; } = 90;
    public CollectorSequence Arsenal { get; init; } = new();
    public CollectorSequence Unbound { get; init; } = new()
    {
        First = CollectorShot.Wrapped, Second = CollectorShot.Bank, Third = CollectorShot.Crossfire
    };
}

public sealed record CollectorSettings
{
    public int Capacity { get; init; } = 2;
    public int HoldTicks { get; init; } = 40;
    public int WarningTicks { get; init; } = 24;
    public int SpearWindup { get; init; } = 12;
    public int Deadline { get; init; } = 120;
    public int RecoveryTicks { get; init; } = 300;
    public int ReleaseGap { get; init; } = 14;
    public int ArrowSpeed { get; init; } = 270;
    public int SpearSpeed { get; init; } = 345;
    public int RingSpeed { get; init; } = 225;
    public int RackOffset { get; init; } = 22;
    public int RackWidth { get; init; } = 16;
    public int RackHeight { get; init; } = 28;
    public int LockHealth { get; init; } = 1;
    public int RepairTicks { get; init; } = 90;
    public int Overload { get; init; } = 2;
    public int LastPhasePercent { get; init; } = 30;
    public int HitLimit { get; init; } = 2;
    public CollectorExchange Exchange { get; init; }
    public CollectorExchange Duel() => Exchange ?? CollectorExchange.Standard;
    public int CapacityFor(int players, int phase) => phase == 1 ? 1 : Math.Min(CoopWorld.SocketCapacity, Capacity + players - 1);
    public int Threshold(int players) => Overload + players - 1;

    public static BossTuning Production()
    {
        var defaults = Defaults();
        return defaults with
        {
            Duo = defaults.Duo with { Recovery = 150 },
            Trio = defaults.Trio with { Recovery = 135 },
            Squad = defaults.Squad with { Recovery = 135 }
        };
    }

    // Also used for missing fields in archived room definitions.
    public static BossTuning Defaults() => new()
    {
        Collector = new(),
        Solo = new() { Health = 8, Recovery = 150 },
        Duo = new() { Health = 12, Recovery = 135 },
        Trio = new() { Health = 16, Recovery = 120, Targets = 2 },
        Squad = new() { Health = 20, Recovery = 120, Targets = 2 },
        Hover = new() { Amplitude = 82, Duration = 155, Lift = 7 },
        Targeting = new() { Policy = TargetPolicy.Source, RequireSight = false, AvoidRepeat = false }
    };
}
