using Microsoft.Xna.Framework;
using Monocle;

namespace Tower;

internal sealed class PracticeEnemy : CombatTarget
{
    private const ulong RespawnDelayTicks = 90;
    private readonly uint seed;
    private ulong respawnTick;

    public PracticeEnemy(uint id, uint seed) : base(id, Vector2.Zero)
    {
        this.seed = seed;
        Collider = new Hitbox(12, 10, -6, -5);
        Position = PatrolPosition(0);
    }

    public ulong Tick { get; private set; }
    public override bool Alive => respawnTick == 0;
    public override Vector2 CenterPoint => Position;

    public void Step(ulong tick, Arena arena)
    {
        Tick = tick;
        Vector2 desired = PatrolPosition(tick);
        if (!Alive)
        {
            if (Tick < respawnTick || arena.BodyAt(this, desired) != null)
                return;
            Position = desired;
            respawnTick = 0;
        }
        // Walk one pixel along each axis toward the noise sample so a blocked
        // flyer cannot jump through a body when the patrol moves past it.
        var horizontal = new Vector2(Position.X + System.Math.Sign(desired.X - Position.X), Position.Y);
        if (arena.BodyAt(this, horizontal) == null)
            Position = horizontal;
        var vertical = new Vector2(Position.X, Position.Y + System.Math.Sign(desired.Y - Position.Y));
        if (arena.BodyAt(this, vertical) == null)
            Position = vertical;
    }

    private Vector2 PatrolPosition(ulong tick)
    {
        // The patrol rectangle keeps the entire collider clear of the terrain.
        int x = 55 + 39 * IntegerValueNoise.Sample(tick, 100, SimulationId, seed) / IntegerValueNoise.Scale;
        int y = 83 + 10 * IntegerValueNoise.Sample(tick, 71, SimulationId, seed ^ 0x9E3779B9u)
            / IntegerValueNoise.Scale;
        return new Vector2(x, y);
    }

    public void Reset()
    {
        respawnTick = 0;
        Tick = 0;
        Position = PatrolPosition(0);
    }

    public override void Hit(Player attacker)
    {
        if (!Alive)
            return;
        respawnTick = Tick + RespawnDelayTicks;
        attacker.Score++;
    }
}
