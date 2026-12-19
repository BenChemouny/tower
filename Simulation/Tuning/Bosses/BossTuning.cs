namespace Tower.Simulation;

// The classic profile continues to use the historical enemy settings.
public enum BossMode { Classic, Trial, Hand, Bell, Colossus, Collector }
public enum BossAttack { Auto, Volley, Split }
public enum BossOrder { Alternate, Weighted, Shuffle }

public sealed record BossTuning
{
    public HandSettings Hand { get; init; } = new();
    public TargetSettings Targeting { get; init; } = new();
    public PartySettings Solo { get; init; } = new();
    public PartySettings Duo { get; init; } = new() { Health = 15, Recovery = 85 };
    public PartySettings Trio { get; init; } = new() { Health = 19, Recovery = 80, Targets = 2 };
    public PartySettings Squad { get; init; } = new() { Health = 23, Recovery = 75, Targets = 2 };
    public PartySettings Party(int players) => players switch { 1 => Solo, 2 => Duo, 3 => Trio, _ => Squad };

    public BossDefense Defense { get; init; } = new();
    public VolleySettings Volley { get; init; } = new();
    public HoverSettings Hover { get; init; } = new();
    public BossOrder Order { get; init; }
    public int SplitPercent { get; init; } = 50;
    public int TransitionTicks { get; init; } = 36;
    public int PhaseTwoPercent { get; init; } = 65;
    public int FinaleTicks { get; init; } = 45;
    public PatternSettings Pattern { get; init; }
    public CollectorSettings Collector { get; init; }
    public ColossusSettings Colossus { get; init; }
    public TollSettings Toll { get; init; } = new();
}

public sealed record TollSettings
{
    public int LastTollPercent { get; init; } = 30;
    public int SwingTicks { get; init; } = 108;
    public int ArcDegrees { get; init; } = 55;
    public int StrikeWarning { get; init; } = 36;
    public int CrashTicks { get; init; } = 48;
}

public sealed record VolleySettings
{
    public int TrackTicks { get; init; } = 24;
    public int WarningTicks { get; init; } = 12;
    public int Pulses { get; init; } = 3;
    public int IntervalTicks { get; init; } = 15;
    public int Rays { get; init; } = 5;
    public int Spread { get; init; } = 76;
    public int Speed { get; init; } = 165;
    public int Range { get; init; } = 220;
}

public sealed record HoverSettings
{
    public int Duration { get; init; } = 90;
    public int Amplitude { get; init; } = 12;
    public int Lift { get; init; } = 4;
    public Easing Curve { get; init; } = Easing.SineInOut;
}

public enum InterruptRule { Interruptible, Committed, Stagger, Counter }
public enum ThresholdRule { Carry, Stop, Bank }

public sealed record BossDefense
{
    public int Width { get; init; } = 16;
    public int Closing { get; init; } = 15;
    public int Armored { get; init; } = 30;
    public int Opening { get; init; } = 15;
    public int HitLimit { get; init; } = 2;
    public int StaggerHits { get; init; } = 2;
    public int StaggerTicks { get; init; } = 36;
    public InterruptRule Interrupt { get; init; } = InterruptRule.Interruptible;
    public ThresholdRule Threshold { get; init; } = ThresholdRule.Stop;
}

public enum TargetPolicy { Nearest, Farthest, Rotate, Varied, Source, Predicted, Group, Region }
public enum Formation { Fan, Parallel, Radial, Alternating, Rotating }

public sealed record PatternSettings
{
    public Formation Shape { get; init; }
    public int TurnDegrees { get; init; }
    public int RegionX { get; init; }
    public int RegionY { get; init; }
}

public sealed record PartySettings
{
    public int Health { get; init; } = 10;
    public int Recovery { get; init; } = 90;
    public int Targets { get; init; } = 1;
}

public sealed record TargetSettings
{
    public TargetPolicy Policy { get; init; } = TargetPolicy.Rotate;
    public bool RequireSight { get; init; } = true;
    public bool IncludeProtected { get; init; }
    public int LeadTicks { get; init; }
    public bool AvoidRepeat { get; init; } = true;
}

public sealed record HandSettings
{
    public int Raise { get; init; } = 24;
    public int Track { get; init; } = 36;
    public int Warning { get; init; } = 18;
    public int Slam { get; init; } = 12;
    public int Rest { get; init; } = 60;
    public int Return { get; init; } = 45;
    public int TrackSpeed { get; init; } = 4;
    public Easing RiseCurve { get; init; } = Easing.CubicOut;
    public Easing SlamCurve { get; init; } = Easing.CubicIn;
    public Easing ReturnCurve { get; init; } = Easing.Smoothstep;
    public bool Dangerous { get; init; } = true;
}
