using System;

namespace Tower.Simulation;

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
    public int CapacityFor(int players, int phase) => phase == 1 ? 1 : Math.Min(CoopWorld.SocketCapacity, Capacity + players - 1);
    public int Threshold(int players) => Overload + players - 1;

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
