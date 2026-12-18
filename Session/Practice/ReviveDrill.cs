using Tower.Session.Configuration;
using Tower.Simulation;
using static Tower.Simulation.ArenaPieceKind;

namespace Tower.Session.Practice;

internal sealed class ReviveDrill : IPlaygroundDrill
{
    private static readonly LevelFile Level = new("training", "Revive", new ArenaDefinition([
        new(Player1Spawn, 162, 166, 1, 1), new(Player2Spawn, 242, 166, 1, 1),
        new(SolidBlock, 0, 166, CoopWorld.Width, 74),
        new(SolidBlock, 24, 120, 24, 46), new(SolidBlock, 372, 120, 24, 46),
        new(OneWayPlatform, 84, 126, 56, 6), new(OneWayPlatform, 280, 126, 56, 6),
        new(FlyingEye, 210, 48, 1, 1)
    ])) { BackgroundOverride = ArenaBackdrop.LancetChapel };

    public LevelFile Room => Level;
    public CoopWorld World { get; }
    public bool RescueOnly { get; }
    public bool Pressed { get; private set; }
    public bool Applied { get; private set; }
    public int ReturnIn => World.Actors[1].Respawn is > 0 and < int.MaxValue
        ? World.Actors[1].Respawn - World.ActionTick : 0;

    public ReviveDrill(bool rescueOnly = false, RespawnTuning settings = null)
    {
        RescueOnly = rescueOnly;
        var tuning = GameplayConfiguration.Current;
        if (settings != null) tuning = tuning with { Player = tuning.Player with { Respawn = settings } };
        World = CoopWorld.CreateRevivePractice(tuning, Level.Arena, rescueOnly);
    }

    public CoopInput Controls(CoopInput sampled) => sampled & ~(CoopInput.Shoot | CoopInput.ShootAlt);

    public void Step(PlaygroundTools tools, CoopInput sampled)
    {
        var input = tools.ApplyDelay(Controls(sampled));
        Pressed = (sampled & CoopWorld.Give) == CoopWorld.Give;
        Applied = (input & CoopWorld.Give) == CoopWorld.Give;
        Advance(World, input);
    }

    public void Advance(CoopWorld world, CoopInput input)
    {
        world.Step(input, 0, false);
        // Time the two scripted hits independently of P1's input delay. A short
        // minimum gap keeps a return visible even with protection set to zero.
        const int firstHit = 36;
        if (world.ActionTick == firstHit || world.Results[1].Deaths == 1 && world.IsTangible(1) &&
            world.ProtectionLeft(1) == 0 && world.ActionTick >= firstHit + world.Tuning.Player.Respawn.DelayTicks + 30)
            world.HitPracticePartner();
    }
}
