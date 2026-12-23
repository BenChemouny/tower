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
    // Keep implicit defaults implicit for older level fingerprints. Preserve
    // an explicitly authored default section when reverting a field.
    private readonly bool explicitExchange = Settings.Collector?.Exchange != null;
    public CollectorExchange Exchange => Rack.Duel();
    public BossDraft WithExchange(CollectorExchange exchange) =>
        WithRack(Rack with { Exchange = !explicitExchange && exchange == CollectorExchange.Standard ? null : exchange });
    public CollectorSequence Returns(int phase) => phase == 2 ? Exchange.Arsenal : Exchange.Unbound;
    public BossDraft WithReturn(int phase, int index, CollectorShot shot)
    {
        var sequence = Returns(phase);
        var changed = index switch
        {
            0 => sequence with { First = shot }, 1 => sequence with { Second = shot },
            2 => sequence with { Third = shot }, _ => sequence with { Fourth = shot }
        };
        return WithExchange(phase == 2 ? Exchange with { Arsenal = changed } : Exchange with { Unbound = changed });
    }
    public int PreviewHP { get; init; }
    public int ArmorMask { get; init; }
    public int SwingStart { get; init; }
    public HandSequence Sequence => Settings.Colossus.Sequence(Phase);
    public BossDraft WithSequence(HandSequence score) => WithGuardian(Settings.Colossus.WithSequence(Phase, score));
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
    public PracticeWeapon Partner2 { get; init; }
    public PracticeWeapon Partner3 { get; init; }
    public PracticeWeapon Partner4 { get; init; }

    public PracticeWeapon Loadout(int slot) => slot switch
    {
        1 => Partner2, 2 => Partner3, 3 => Partner4, _ => Weapon
    };

    public BossDraft CyclePartner(int slot)
    {
        var next = (PracticeWeapon)(((int)Loadout(slot) + 1) % 3);
        return slot switch
        {
            1 => this with { Partner2 = next }, 2 => this with { Partner3 = next }, _ => this with { Partner4 = next }
        };
    }

    // An exact plate mask specifies the hits within a cycle. HP chooses the cycle.
    // Using zero HP keeps the phase's usual starting health.
    public (int Phase, int HP, int Armor) Scenario(bool guardian)
    {
        int max = Party.Health;
        int middle = System.Math.Max(2, max * Settings.PhaseTwoPercent / 100);
        int last = guardian ? max / 3 : System.Math.Clamp(max * Settings.Toll.LastTollPercent / 100, 1, middle - 1);
        int health = System.Math.Min(PreviewHP, max);
        int armor = -1;
        if (guardian && (health > 0 || ArmorMask != 0))
        {
            if (ArmorMask == 0) armor = (1 << ((max - health) % 8)) - 1;
            else
            {
                if (health == 0) health = Phase switch { 2 => middle, 3 => last, _ => max };
                armor = ArmorMask;
                health = (health - 1) / 8 * 8 + 8 - System.Numerics.BitOperations.PopCount((uint)armor);
            }
        }
        int phase = health == 0 ? Phase : health <= last ? 3 : health <= middle ? 2 : 1;
        return (phase, health, armor);
    }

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
