using Microsoft.Xna.Framework;
using Monocle;

namespace Tower;

internal abstract class CombatTarget : Entity
{
    protected CombatTarget(uint id, Vector2 position) : base(position)
    {
        SimulationId = id;
    }

    public uint SimulationId { get; }
    public abstract bool Alive { get; }
    public abstract Vector2 CenterPoint { get; }
    public abstract void Hit(Player attacker);
}
