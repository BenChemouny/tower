namespace Tower.Simulation;

public enum LeadHand { Alternate, Left, Right }
public enum HandAttack { Hammer, Sweep, Alternating, Clap, Offering, Crossing, Ascension }

// Offering retains its serialized value for the v64–67 readers only.
// The first five fields stay flat in the original room format.
public readonly record struct HandSequence(
    HandAttack First, HandAttack Second, HandAttack Third, HandAttack Fourth, HandAttack Fifth,
    LeadHand FirstHand = default, LeadHand SecondHand = default, LeadHand ThirdHand = default,
    LeadHand FourthHand = default, LeadHand FifthHand = default)
{
    public HandAttack Attack(int beat) => beat switch
    {
        0 => First, 1 => Second, 2 => Third, 3 => Fourth, _ => Fifth
    };
    public LeadHand Lead(int beat) => beat switch
    {
        0 => FirstHand, 1 => SecondHand, 2 => ThirdHand, 3 => FourthHand, _ => FifthHand
    };
    public HandSequence SetAttack(int beat, HandAttack value) => beat switch
    {
        0 => this with { First = value }, 1 => this with { Second = value }, 2 => this with { Third = value },
        3 => this with { Fourth = value }, _ => this with { Fifth = value }
    };
    public HandSequence SetLead(int beat, LeadHand value) => beat switch
    {
        0 => this with { FirstHand = value }, 1 => this with { SecondHand = value }, 2 => this with { ThirdHand = value },
        3 => this with { FourthHand = value }, _ => this with { FifthHand = value }
    };
}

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

    public HandSequence? PhaseTwo { get; init; }
    public HandSequence? PhaseThree { get; init; }

    public HandSequence Sequence(int phase)
    {
        if (phase == 3 && PhaseThree.HasValue) return PhaseThree.Value;
        if (phase == 2 && PhaseTwo.HasValue) return PhaseTwo.Value;
        return new(First, Second, Third, Fourth, Fifth, FirstHand, SecondHand, ThirdHand, FourthHand, FifthHand);
    }

    public ColossusSettings WithSequence(int phase, HandSequence s) => phase switch
    {
        2 => this with { PhaseTwo = s },
        3 => this with { PhaseThree = s },
        _ => this with
        {
            First = s.First, Second = s.Second, Third = s.Third, Fourth = s.Fourth, Fifth = s.Fifth,
            FirstHand = s.FirstHand, SecondHand = s.SecondHand, ThirdHand = s.ThirdHand,
            FourthHand = s.FourthHand, FifthHand = s.FifthHand
        }
    };

    public static BossTuning Defaults() => LegacyDefaults() with
    {
        FinaleTicks = 78,
        Colossus = new()
        {
            Stroke = new(), Third = HandAttack.Hammer, Fourth = HandAttack.Alternating,
            PhaseTwo = new(HandAttack.Sweep, HandAttack.Alternating, HandAttack.Crossing, HandAttack.Clap, HandAttack.Hammer),
            PhaseThree = new(HandAttack.Ascension, HandAttack.Crossing, HandAttack.Clap, HandAttack.Alternating, HandAttack.Sweep)
        }
    };

    // Decoding an older file must not supply today's additional phases.
    public static BossTuning LegacyDefaults() => new()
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
