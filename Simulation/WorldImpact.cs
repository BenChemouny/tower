namespace Tower;

public enum ImpactKind { Jump, Land, Catch, Tink, Shield, Defeat }

// Fixed-point contact coordinates and optional actor poses for presentation.
// This report is regenerated every tick and is deliberately excluded from snapshots.
public readonly struct WorldImpact
{
    public readonly ImpactKind Kind;
    public readonly int X, Y, Vx, Vy, Target, Source;
    public readonly CoopWorld.Actor TargetPose, SourcePose;
    public readonly CoopWorld.Arrow FirstArrow, SecondArrow;

    public WorldImpact(ImpactKind kind, int x, int y, int vx, int vy, int target = -1,
        CoopWorld.Actor targetPose = default, int source = -1, CoopWorld.Actor sourcePose = default,
        CoopWorld.Arrow firstArrow = default, CoopWorld.Arrow secondArrow = default)
    {
        (Kind, X, Y, Vx, Vy, Target, TargetPose, Source, SourcePose) =
            (kind, x, y, vx, vy, target, targetPose, source, sourcePose);
        (FirstArrow, SecondArrow) = (firstArrow, secondArrow);
    }
}
