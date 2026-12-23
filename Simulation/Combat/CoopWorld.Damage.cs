using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    private void Hurt(int target, int vx = 0, int vy = Scale, int source = -1, bool bellEyeWeakHit = false, int arrowSlot = -1)
    {
        ref Actor a = ref actors[target];
        if (a.Kind is ArenaPieceKind.Colossus or ArenaPieceKind.Collector || !IsTangible(target) || ProtectionLeft(target) > 0 || Tuning.PracticeSafe && target < PlayerCount)
            return;
        a.WallJumpCancelTicks = 0;
        if (a.Kind == ArenaPieceKind.BellEye && !bellEyeWeakHit)
        {
            PushBellEye(target, vx, vy);
            ReportImpact(ImpactKind.Shield, target, a.X, Wrap(a.Y - BodyHeight(target, a) * Scale, Height * Scale), vx, vy);
            Sounds |= WorldSound.Shield;
            return;
        }
        counters.Hits++;
        if (a.Shield > 0)
        {
            ReportImpact(ImpactKind.Shield, target, a.X, a.Y - BodyHeight(target, a) * Scale / 2, vx, vy);
            a.Shield--;
            if (Tuning.Player.ShieldRecoilPercent != 0 || Tuning.Player.ShieldRecoilLiftSpeed != 0)
            {
                a.Vx = vx * Tuning.Player.ShieldRecoilPercent / 100;
                a.Vy = Math.Min(vy * Tuning.Player.ShieldRecoilPercent / 100, -Tuning.Player.ShieldRecoilLiftSpeed * Scale / 60);
                a.JumpHold = a.Aiming = 0;
            }
            Sounds |= WorldSound.Shield;
        }
        else if (a.Kind == ArenaPieceKind.BellEye && SurviveBossHit(target, source))
        {
            ReportImpact(ImpactKind.EnemyHurt, target, a.X, a.Y, vx, vy, source);
            Sounds |= WorldSound.Hit;
        }
        else
            Kill(target, vx, vy, source, arrowSlot);
    }

    private void Kill(int target, int vx = 0, int vy = Scale, int source = -1, int arrowSlot = -1)
    {
        ref Actor actor = ref actors[target];
        if (UsesBowRevival(target) && actor.Aiming != 0 && actor.Ammo > 0)
            DropDrawnArrow(target);
        if (UsesCorpse(target) || UsesRevivals && target < PlayerCount) CreateCorpse(target, vx, vy, arrowSlot, source);
        ReportImpact(ImpactKind.Defeat, target, actor.X, actor.Y - BodyHeight(target, actor) * Scale / 2,
            vx, vy, source);
        Sounds |= WorldSound.Hit;
        actor.Shield = actor.Health = 0;
        actor.WallJumpCancelTicks = 0;
        if (actor.Kind is ArenaPieceKind.BellEye or ArenaPieceKind.Colossus or ArenaPieceKind.Collector)
        {
            actor.FlyerTarget = 0;
            actor.FlyerAttackTick = ActionTick;
            CaptureDefeat(target, source);
            EndBoss(id: target);
        }
        if (InRun && target >= PlayerCapacity && (uint)source < PlayerCount)
            results[source].Eliminations++;
        actor.Respawn = target < PlayerCapacity ? PlayerRespawn(target) : int.MaxValue;
    }
}
