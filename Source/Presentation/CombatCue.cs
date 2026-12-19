using System;
using Microsoft.Xna.Framework;
using Tower.Simulation;

namespace Tower.Presentation;

// One tag per action in the corresponding Aseprite sheet. The origin stays at the
// confirmed contact even if the projectile has already bounced or changed hands.
internal enum CombatSheet { Flint, Crossfire, Orbit, Waveguard, EmberCut, Starfall }

internal readonly record struct CombatCue(CombatSheet Sheet, int Row, Point At, float Angle, float Opacity,
    int Owner, int Born, int Duration)
{
    public const int Frames = 20;

    public Rectangle Cell(int age)
    {
        if (Sheet is not (CombatSheet.EmberCut or CombatSheet.Starfall))
            return new Rectangle(age * 56, Row * 48, 56, 48);

        // Each 80x80 tag occupies two physical rows. Retime only the visible cels.
        int count = (Sheet, Row) switch
        {
            (CombatSheet.EmberCut, 0) => 15,
            (CombatSheet.Starfall, 1) => 36,
            _ => 27
        };
        int frame = age * count / Duration;
        return new Rectangle(frame % 18 * 80, (Row * 2 + frame / 18) * 80, 80, 80);
    }

    public static CombatCue Make(WorldImpact hit, GameFeelTuning settings, GameplayTuning gameplay, int tick)
    {
        var at = new Point(hit.X / CoopWorld.Scale, hit.Y / CoopWorld.Scale);
        var face = new Point(hit.SurfaceX, hit.SurfaceY);
        float angle = 0;
        CombatCue Cue(CombatSheet sheet, int row, float opacity, int owner = 0, int duration = Frames) =>
            new(sheet, row, at, angle, opacity, owner, tick, duration);

        switch (hit.Kind)
        {
            case ImpactKind.EnemyHurt:
                // The small cut was authored for a hit from underneath Bell Eye.
                angle = Octant(-hit.Vy, hit.Vx);
                return Cue(CombatSheet.EmberCut, 0, settings.EmberCut.DamageOpacity,
                    duration: settings.EmberCut.DamageTicks);
            case ImpactKind.Defeat:
                if ((uint)hit.Target < CoopWorld.PlayerCapacity)
                    return Cue(CombatSheet.Starfall, 0, settings.Starfall.PlayerDeathOpacity,
                        hit.Target, settings.Starfall.PlayerDeathTicks);
                if (hit.TargetPose.Kind == ArenaPieceKind.BellEye)
                    return Cue(CombatSheet.Starfall, 1, settings.Starfall.BossDefeatOpacity,
                        duration: settings.Starfall.BossDefeatTicks);
                angle = hit.Vx < 0 ? MathHelper.Pi : 0;
                return Cue(CombatSheet.EmberCut, 1, settings.EmberCut.EnemyDefeatOpacity,
                    duration: settings.EmberCut.EnemyDefeatTicks);
            case ImpactKind.ArrowTerrain:
            case ImpactKind.SpearTerrain:
                angle = MathF.Atan2(face.Y, face.X);
                return hit.Kind == ImpactKind.SpearTerrain
                    ? Cue(CombatSheet.Flint, 1, settings.Flint.SpearOpacity)
                    : Cue(CombatSheet.Flint, 0, settings.Flint.ArrowOpacity);
            case ImpactKind.Tink:
                return Cue(CombatSheet.Crossfire, 0, settings.Crossfire.ClashOpacity);
            case ImpactKind.Catch:
                return Cue(CombatSheet.Crossfire, 1, settings.Crossfire.CatchOpacity);
            case ImpactKind.ChakramRicochet:
                // The shield already supplies its own effect. Keep the ricochet for audio.
                if (hit.RingContact == RingContact.Shield) return default;
                if (hit.RingContact == RingContact.DashDeflection)
                {
                    angle = Octant(hit.Vx, hit.Vy);
                    return Cue(CombatSheet.Crossfire, 2, settings.Crossfire.DeflectOpacity);
                }
                if (face != Point.Zero)
                {
                    int radius = gameplay.Chakram.CollisionRadiusPixels;
                    at += new Point(face.X * radius, face.Y * radius);
                    angle = MathF.Atan2(face.Y, face.X);
                }
                else angle = Octant(-hit.Vx, -hit.Vy);
                if (hit.SpinBefore == 1)
                    return Cue(CombatSheet.Orbit, 2, settings.Orbit.ExhaustOpacity, hit.Source);
                return (hit.SpinBefore - 1) * 3 <= hit.SpinCapacity
                    ? Cue(CombatSheet.Orbit, 1, settings.Orbit.LowSpinOpacity, hit.Source)
                    : Cue(CombatSheet.Orbit, 0, settings.Orbit.RicochetOpacity, hit.Source);
            case ImpactKind.PerfectBlock:
            case ImpactKind.PeltastBlock:
                // The simulation reports the generous guard boundary. Set the art
                // slightly inside that boundary so the wave starts at the shield.
                bool perfect = hit.Kind == ImpactKind.PerfectBlock;
                int dx = perfect ? hit.Vx : hit.TargetPose.AimX;
                int dy = perfect ? hit.Vy : hit.TargetPose.AimY;
                if (dx == 0 && dy == 0) (dx, dy) = (-hit.Vx, -hit.Vy);
                angle = Octant(dx, dy);
                at -= new Point((int)MathF.Round(4 * MathF.Cos(angle)), (int)MathF.Round(4 * MathF.Sin(angle)));
                return perfect
                    ? Cue(CombatSheet.Waveguard, 1, settings.Waveguard.PerfectBlockOpacity, hit.Target)
                    : Cue(CombatSheet.Waveguard, 0, settings.Waveguard.BlockOpacity);
            case ImpactKind.Shield when (uint)hit.Target < CoopWorld.PlayerCapacity && hit.TargetPose.Shield > 0:
                return Cue(CombatSheet.Waveguard, 2, settings.Waveguard.BarrierBreakOpacity, hit.Target);
            default:
                return default;
        }
    }

    private static float Octant(int x, int y) =>
        MathF.Round(MathF.Atan2(y, x) / MathHelper.PiOver4) * MathHelper.PiOver4;
}
