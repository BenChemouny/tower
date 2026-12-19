namespace Tower.Simulation;

public enum ComponentResponse { Ignore, Deflect, Embed, Damage, Capture, Eject }

public sealed partial class CoopWorld
{
    // Resolve in projectile traversal order. Physical surfaces keep their terrain
    // contact path. Non-solid components share one contact path for all weapons.
    private readonly record struct Strike(int Weapon, ProjectileKind Kind, int X, int Y, int Vx, int Vy, int Source);

    public ComponentResponse SurfaceResponse(int part, ProjectileKind kind)
    {
        ref readonly var p = ref parts[part];
        if (p.IsHand || p.Role == PartRole.Segment && p.Health > 0 && !SegmentVulnerable(part))
            return kind is ProjectileKind.Arrow or ProjectileKind.Spear ? ComponentResponse.Embed : ComponentResponse.Deflect;
        if (p.Role == PartRole.Segment && p.Health > 0) return ComponentResponse.Damage;
        return ComponentResponse.Ignore;
    }

    private ComponentResponse ResolveComponent(int id, in Strike hit)
    {
        if (actors[id].Kind == ArenaPieceKind.Collector) return CollectorContact(id, hit);
        if (actors[id].Kind == ArenaPieceKind.Colossus)
            return HitHead(id, hit.X, hit.Y, hit.Vx, hit.Vy, hit.Source)
                ? ComponentResponse.Damage : ComponentResponse.Deflect;
        return ComponentResponse.Ignore;
    }
}
