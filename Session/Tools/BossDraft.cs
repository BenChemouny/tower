using Tower.Simulation;

namespace Tower.Session.Tools;

internal sealed record BossDraft(BossTuning Settings)
{
    public BossPreviewMode Sample { get; init; }
    public int Players { get; init; } = 1;
    public StoragePreview Storage { get; init; }
    public PatternSettings Pattern => Settings.Pattern ?? new();
    public BossDraft WithPattern(PatternSettings p) => this with { Settings = Settings with { Pattern = p == new PatternSettings() ? null : p } };
    public CollectorSettings Rack => Settings.Collector;
    public BossDraft WithRack(CollectorSettings c) => this with { Settings = Settings with { Collector = c } };
    public int Beat { get; init; } = 1;
    public StrokeSettings Stroke => Settings.Colossus.Stroke ?? new();
    public BossDraft WithStroke(StrokeSettings s) => WithGuardian(Settings.Colossus with { Stroke = s });
    public BossDraft WithGuardian(ColossusSettings c)
    {
        var original = Settings.Colossus;
        if (c.Width != original.Width)
            c = c with { Width = System.Math.Min(c.Width, System.Math.Min(c.RightX - c.LeftX, CoopWorld.Width - c.RightX)) };
        if (c.Height != original.Height)
            c = c with { Height = System.Math.Min(c.Height, c.FloorY - c.HomeY - 1) };
        c = c with
        {
            LeftX = System.Math.Clamp(c.LeftX, 0, original.RightX - c.Width),
            RightX = System.Math.Clamp(c.RightX, original.LeftX + c.Width, CoopWorld.Width - c.Width),
            HomeY = System.Math.Clamp(c.HomeY, 0, original.FloorY - c.Height - 1),
            FloorY = System.Math.Clamp(c.FloorY, original.HomeY + c.Height + 1, CoopWorld.Height)
        };
        return this with { Settings = Settings with { Colossus = c } };
    }
    public int Phase { get; init; } = 1;
    public BossAttack Attack { get; init; }
    public PracticeWeapon Weapon { get; init; }
    public bool Safe { get; init; } = true;
    public bool Shield { get; init; }
    public PartySettings Party => Settings.Party(Players);
    public BossDraft WithParty(PartySettings party) => this with
    {
        Settings = Players switch
        {
            1 => Settings with { Solo = party },
            2 => Settings with { Duo = party },
            3 => Settings with { Trio = party },
            _ => Settings with { Squad = party }
        }
    };
}
