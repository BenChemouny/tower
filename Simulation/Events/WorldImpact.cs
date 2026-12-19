namespace Tower.Simulation;

public enum ImpactKind
{
    Jump, Land, Catch, Tink, Shield, Defeat, WallJump, BreakableShatter, EnemyHurt, BulletImpact,
    CrusherImpact, CrusherTravelStop, ArcherRelease, DodgeStart, BowRelease, ChakramRicochet, PeltastBlock, PerfectBlock,
    ArrowTerrain, SpearTerrain, SpearRelease, ChakramRelease
}

public enum RingContact { Ricochet, DashDeflection, Shield }

// Fixed-point contact coordinates and optional actor poses for presentation.
// This report is regenerated every tick and is deliberately excluded from snapshots.
public readonly struct WorldImpact
{
    public readonly ImpactKind Kind;
    public readonly int X, Y, Vx, Vy, Target, Source;
    // One-based jump pad index, or zero when there was no pad boost.
    public readonly int JumpPad;
    public readonly int WidthPixels;
    // Capture spin at contact. A confirmed sound may arrive after recovery.
    public readonly int SpinBefore, SpinCapacity;
    // Signed unit step into the struck face. Zero for non-terrain hits.
    public readonly int SurfaceX, SurfaceY;
    public readonly RingContact RingContact;
    public readonly CoopWorld.Actor TargetPose, SourcePose;
    public readonly CoopWorld.Arrow FirstArrow, SecondArrow;

    public WorldImpact(ImpactKind kind, int x, int y, int vx, int vy, int target = -1,
        CoopWorld.Actor targetPose = default, int source = -1, CoopWorld.Actor sourcePose = default,
        CoopWorld.Arrow firstArrow = default, CoopWorld.Arrow secondArrow = default, int jumpPad = 0, int widthPixels = 0,
        int spinBefore = 0, int spinCapacity = 0, int surfaceX = 0, int surfaceY = 0,
        RingContact ringContact = RingContact.Ricochet)
    {
        (Kind, X, Y, Vx, Vy, Target, TargetPose, Source, SourcePose) =
            (kind, x, y, vx, vy, target, targetPose, source, sourcePose);
        JumpPad = jumpPad;
        WidthPixels = widthPixels;
        SpinBefore = spinBefore;
        SpinCapacity = spinCapacity;
        (SurfaceX, SurfaceY, RingContact) = (surfaceX, surfaceY, ringContact);
        (FirstArrow, SecondArrow) = (firstArrow, secondArrow);
    }
}
