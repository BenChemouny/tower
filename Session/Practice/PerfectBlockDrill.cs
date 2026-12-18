using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Session.Practice;

// Each attempt uses the real bow, guard, projectile contacts and delayed inputs.
// The drill only supplies the sparring partner's input and isolates the aim buttons.
internal sealed class PerfectBlockDrill : IPlaygroundDrill
{
    public static readonly LevelFile Level = new("training", "Perfect Block", new ArenaDefinition([
        new(ArenaPieceKind.Player1Spawn, 156, 172, 1, 1),
        new(ArenaPieceKind.Player2Spawn, 264, 172, 1, 1),
        new(ArenaPieceKind.SolidBlock, 0, 172, 420, 68),
        new(ArenaPieceKind.SolidBlock, 28, 90, 18, 82),
        new(ArenaPieceKind.SolidBlock, 374, 90, 18, 82)
    ], pvp: true, wavesEnabled: false)) { BackgroundOverride = ArenaBackdrop.LancetChapel };

    public LevelFile Room => Level;
    public bool CanForecast(int frames) => World.Tick + frames <= AttemptTicks;
    public void Advance(CoopWorld world, CoopInput input) => world.Step(input, Archer(world.Tick + 1), false);

    public const int ReleaseTick = 31;
    public const int AttemptTicks = 150;
    private const CoopInput Aim = CoopInput.Shoot | CoopInput.ShootAlt;
    public CoopWorld World { get; private set; }
    public int Perfect { get; private set; }
    public int Normal { get; private set; }
    public int Missed { get; private set; }
    public string Result { get; private set; } = "Ready";
    public bool Resolved { get; private set; }
    private int guardTick;
    private bool requireRelease;

    public PerfectBlockDrill() => BeginAttempt();

    private void BeginAttempt()
    {
        World = CoopWorld.CreateGuardPractice(GameplayConfiguration.Current, Level.Arena);
        guardTick = 0;
        Resolved = false;
    }

    public CoopInput Controls(CoopInput buttons) => requireRelease || (buttons & Aim) == 0 ? 0 : (buttons & Aim) | CoopInput.Right;
    public static CoopInput Archer(int tick) => tick < ReleaseTick ? CoopInput.Shoot | CoopInput.Left : 0;

    public void Step(PlaygroundTools tools, CoopInput sampled)
    {
        if (World.Tick >= AttemptTicks)
        {
            BeginAttempt();
            tools.ResetInputs();
            requireRelease = (sampled & Aim) != 0;
        }
        if ((sampled & Aim) == 0) requireRelease = false;
        var input = tools.ApplyDelay(Controls(sampled));
        bool guarding = World.Actors[0].Aiming != 0;
        Advance(World, input);
        if (!guarding && World.Actors[0].Aiming != 0) guardTick = World.Tick;
        if (Resolved) return;
        foreach (var impact in World.Impacts)
        {
            if (impact.Target != 0) continue;
            int age = World.Tick - guardTick + 1;
            switch (impact.Kind)
            {
                case ImpactKind.PerfectBlock:
                    Perfect++;
                    Result = $"Perfect / frame {age}";
                    break;
                case ImpactKind.PeltastBlock:
                    Normal++;
                    Result = $"Blocked / frame {age}";
                    break;
                case ImpactKind.Defeat:
                    Missed++;
                    Result = "Miss / hit";
                    break;
                default:
                    continue;
            }
            Resolved = true;
            break;
        }
    }
}
