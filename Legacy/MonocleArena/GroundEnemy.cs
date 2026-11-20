using Microsoft.Xna.Framework;

namespace Tower;

internal sealed class GroundEnemy : Player
{
    private const ulong RespawnDelayTicks = 90;
    private readonly Arena arena;
    private readonly uint seed;
    private ulong respawnTick;

    public GroundEnemy(Arena arena, Vector2 spawn, uint id, uint seed) : base(arena, spawn, id)
    {
        this.arena = arena;
        this.seed = seed;
    }

    public override bool Alive => respawnTick == 0;

    public void ResetPatrol()
    {
        respawnTick = 0;
        Reset();
    }

    public override void Update()
    {
        if (respawnTick != 0)
        {
            if (arena.SimulationTick < respawnTick)
                return;

            Reset();
            // Wait for the spawn point to clear before becoming solid again.
            if (arena.BodyAt(this, Position) != null)
                return;
            respawnTick = 0;
        }
        base.Update();
    }

    protected override ArcherInput ReadInput()
    {
        const int scale = IntegerValueNoise.Scale;
        ulong tick = arena.SimulationTick;
        int movement = IntegerValueNoise.Sample(tick, 55, SimulationId, seed);
        int direction = movement < scale * 3 / 8 ? -1 : movement > scale * 5 / 8 ? 1 : 0;
        bool jump = IntegerValueNoise.Sample(tick, 24, SimulationId, seed ^ 0x9E3779B9u)
            >= scale * 5 / 8;
        return new ArcherInput(new Vector2(direction, 0), jump, false, false);
    }

    public override void Hit(Player attacker)
    {
        if (!Alive)
            return;
        respawnTick = arena.SimulationTick + RespawnDelayTicks;
        attacker.Score++;
    }
}
