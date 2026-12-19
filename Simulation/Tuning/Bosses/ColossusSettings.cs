namespace Tower.Simulation;

public enum LeadHand { Alternate, Left, Right }
public enum HandAttack { Hammer, Sweep, Alternating, Clap, Offering }

// Anchors are top-left positions in arena pixels. The head uses the enemy spawn marker.
public sealed record ColossusSettings
{
    public int LeftX { get; init; } = 56;
    public int RightX { get; init; } = 332;
    public int HomeY { get; init; } = 110;
    public int FloorY { get; init; } = 200;
    public int Width { get; init; } = 32;
    public int Height { get; init; } = 32;
    public int SweepTicks { get; init; } = 55;
    public int ClapTicks { get; init; } = 26;
    public int OffsetTicks { get; init; } = 54;
    public StrokeSettings Stroke { get; init; }
    // Retained for v64 recordings.
    public int ArmorMemory { get; init; } = 3;
    public HandAttack First { get; init; } = HandAttack.Hammer;
    public HandAttack Second { get; init; } = HandAttack.Sweep;
    public HandAttack Third { get; init; } = HandAttack.Alternating;
    public HandAttack Fourth { get; init; } = HandAttack.Offering;
    public HandAttack Fifth { get; init; } = HandAttack.Clap;
    public LeadHand FirstHand { get; init; }
    public LeadHand SecondHand { get; init; }
    public LeadHand ThirdHand { get; init; }
    public LeadHand FourthHand { get; init; }
    public LeadHand FifthHand { get; init; }
    public LeadHand LeadAt(int index) => (index % 5) switch
    {
        0 => FirstHand, 1 => SecondHand, 2 => ThirdHand, 3 => FourthHand, _ => FifthHand
    };
    public HandAttack At(int index) => (index % 5) switch
    {
        0 => First, 1 => Second, 2 => Third, 3 => Fourth, _ => Fifth
    };

    public static BossTuning Defaults() => new()
    {
        Solo = new() { Health = 8 },
        Duo = new() { Health = 16, Recovery = 85 },
        Trio = new() { Health = 16, Recovery = 80, Targets = 2 },
        Squad = new() { Health = 24, Recovery = 75, Targets = 2 },
        Colossus = new() { Stroke = new() },
        Hand = new() { Raise = 36, Warning = 10, Slam = 9, Rest = 45, Return = 30, RiseCurve = Easing.Smoothstep, Dangerous = false }
    };
}

public sealed record StrokeSettings
{
    public int PullTicks { get; init; } = 12;
    public int PullPixels { get; init; } = 12;
    public int HoldTicks { get; init; } = 6;
    public int ImpactTicks { get; init; } = 4;
    public int RecoilTicks { get; init; } = 8;
    public int ShatterTicks { get; init; } = 24;
}
