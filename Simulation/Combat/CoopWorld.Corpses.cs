using System;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    public bool UsesCorpse(int target)
    {
        var rules = Tuning.CorpseRules;
        return !Tuning.LegacyCorpses && (target < PlayerCapacity ? rules.Players : actors[target].Kind switch
        {
            ArenaPieceKind.Archer => rules.Archer,
            ArenaPieceKind.ArmorArcher => rules.ArmorArcher,
            ArenaPieceKind.FlyingEye => rules.FlyingEye,
            ArenaPieceKind.BellEye => rules.BellEye,
            _ => false
        });
    }

    private int LooseCorpseSlot()
    {
        int oldest = -1;
        for (int i = ArrowCapacity; i < corpses.Length; i++)
        {
            if (corpses[i].Phase == CorpsePhase.None) return i;
            if (IsReturnBody(corpses[i])) continue;
            if (oldest < 0 || corpses[i].Born < corpses[oldest].Born) oldest = i;
        }
        return oldest;
    }

    private void CreateCorpse(int target, int vx, int vy, int arrowSlot, int source)
    {
        var actor = actors[target];
        bool eye = actor.Kind == ArenaPieceKind.FlyingEye;
        int facing = actor.Facing < 0 ? -1 : 1;
        var body = new Corpse
        {
            Kind = actor.Kind, Target = target, Facing = facing, Born = ActionTick,
            X = Wrap(actor.X - facing * Scale, Width * Scale),
            Y = Wrap(actor.Y - (eye ? 5 : actor.Kind == ArenaPieceKind.BellEye ? 13 : 9) * Scale, Height * Scale),
            Vx = Math.Clamp(vx / 2, -2 * Scale, 2 * Scale),
            Vy = -Math.Clamp(Math.Abs(vy) / 2, Scale, 3 * Scale),
            Phase = CorpsePhase.Falling
        };
        if (arrowSlot >= 0)
        {
            ref var arrow = ref arrows[arrowSlot];
            body.Phase = CorpsePhase.Attached;
            body.OffsetX = Difference(arrow.X, body.X, Width);
            body.OffsetY = Difference(arrow.Y, body.Y, Height);
            arrow.SeekTarget = -1;
            corpses[arrowSlot] = body;
        }
        else
        {
            if (vx == 0 && source >= 0)
                body.Vx = actors[source].Facing * Scale;
            body.Vy = Math.Min(body.Vy, -2 * Scale);
            corpses[LooseCorpseSlot()] = body;
        }
    }

    private bool FullyFaded(in Corpse body) =>
        !IsReturnBody(body) && Tuning.CorpseRules.Fade is { } fade && ActionTick - body.Born >= fade.DelayTicks + fade.DurationTicks;

    private void ReleaseCorpse(int slot, bool keepArrow = false)
    {
        ref var body = ref corpses[slot];
        if (body.Phase == CorpsePhase.None) return;
        if (body.Phase != CorpsePhase.Attached)
        {
            // Another archer took the embedded arrow before the player returned.
            corpses[LooseCorpseSlot()] = body;
            body = default;
            return;
        }
        if (FullyFaded(body))
        {
            body = default;
            return;
        }
        FollowArrow(ref body, arrows[slot]);
        body.Phase = CorpsePhase.Falling;
        // Once released the horizontal attachment offset is free. Keep the release
        // tick there for the turn onto the floor while Born continues to time the fade.
        if (Tuning.CorpseRules.Fade == null && !IsReturnBody(body))
            body.Born = ActionTick; // Original v43 replay layout and lifetime.
        else
            body.OffsetX = ActionTick;
        body.Vx = body.Vy = 0;
        if (keepArrow)
        {
            // The arrow now rests in the body instead of the wall. Keeping the shared
            // slot preserves the link across rollback until pickup or revival.
            ref var arrow = ref arrows[slot];
            arrow.SupportTile = arrow.SupportOffsetX = arrow.SupportOffsetY = 0;
            return;
        }
        corpses[LooseCorpseSlot()] = body;
        body = default;
    }

    private void FollowArrow(ref Corpse body, Arrow arrow)
    {
        int x = Wrap(arrow.X + body.OffsetX, Width * Scale);
        int y = Wrap(arrow.Y + body.OffsetY, Height * Scale);
        // Keep the silhouette on the exposed side of the surface as the tip embeds.
        int largest = Math.Max(Math.Abs(arrow.Vx), Math.Abs(arrow.Vy));
        for (int pixels = 0; pixels <= 24; pixels++)
        {
            int foot = y + 8 * Scale;
            if (!MovementWorld.BlocksActor(foot, x, foot, true, 15, 16))
            {
                body.X = x;
                body.Y = y;
                return;
            }
            if (largest == 0) return;
            x = Wrap(x - arrow.Vx * Scale / largest, Width * Scale);
            y = Wrap(y - arrow.Vy * Scale / largest, Height * Scale);
        }
    }

    private bool TouchesPinnedBody(int target, int slot)
    {
        var body = corpses[slot];
        if (body.Phase != CorpsePhase.Attached || !Tuning.LegacyFadedCarriers && FullyFaded(body) ||
            !Tuning.LegacyProjectileSafety && arrows[slot].Mode != 2) return false;
        FollowArrow(ref body, arrows[slot]);
        return ArrowZoneContains(target, body.X, body.Y, 7);
    }

    private void StepCorpses()
    {
        var fade = Tuning.CorpseRules.Fade;
        int lifetime = fade == null ? CorpseLifetime : fade.DelayTicks + fade.DurationTicks;
        for (int slot = 0; slot < corpses.Length; slot++)
        {
            ref var body = ref corpses[slot];
            if (body.Phase == CorpsePhase.None) continue;
            if (body.Phase == CorpsePhase.Attached)
            {
                if (!IsReturnBody(body) || ActionTick - body.Born < 30)
                {
                    FollowArrow(ref body, arrows[slot]);
                    continue;
                }
                ReleaseCorpse(slot, UsesBowRevival(body.Target) && CanRecoverEmbeddedArrow(body.Target, slot));
                if (body.Phase == CorpsePhase.None) continue;
            }
            if (ActionTick - body.Born >= lifetime && !IsReturnBody(body))
            {
                body = default;
                continue;
            }
            body.Vy = Math.Min(3 * Scale, body.Vy + Scale / 9);
            int steps = Math.Max(1, (Math.Max(Math.Abs(body.Vx), Math.Abs(body.Vy)) + Scale - 1) / Scale);
            for (int step = 0; step < steps; step++)
            {
                int foot = body.Y + 8 * Scale;
                int x = Wrap(body.X + Slice(body.Vx, step, steps), Width * Scale);
                if (!MovementWorld.BlocksActor(foot, x, foot, true, 7, 8))
                    body.X = x;
                else body.Vx = 0;
                int dy = Slice(body.Vy, step, steps);
                if (!MovementWorld.BlocksActor(foot, body.X, foot + dy, false, 7, 8))
                {
                    body.Y = Wrap(body.Y + dy, Height * Scale);
                    body.Phase = CorpsePhase.Falling;
                    continue;
                }
                if (dy > 0 && body.Vy <= Scale)
                {
                    body.Phase = CorpsePhase.Resting;
                    body.Vx = body.Vy = 0;
                }
                else
                {
                    body.Vy = -body.Vy / 3;
                    body.Vx /= 2;
                }
                break;
            }
            if (slot < ArrowCapacity)
                (arrows[slot].X, arrows[slot].Y) = (body.X, body.Y);
        }
    }
}
