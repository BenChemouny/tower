using System;
using System.Runtime.InteropServices;
using static Tower.Simulation.FixedMath;

namespace Tower.Simulation;

public sealed partial class CoopWorld
{
    // The first slots belong to individual arrows. Loose bodies have a separate
    // pool, so a burst of defeats can never evict a body pinned to an arrow.
    private const int LooseCorpseCapacity = 32, CorpseCapacity = ArrowCapacity + LooseCorpseCapacity;
    public const int CorpseLifetime = 180;
    public enum CorpsePhase { None, Attached, Falling, Resting }
    [StructLayout(LayoutKind.Sequential)]
    public struct Corpse
    {
        public CorpsePhase Phase;
        public ArenaPieceKind Kind;
        public int Target, Facing, X, Y, Vx, Vy, OffsetX, OffsetY, Born;
    }
    private readonly Corpse[] corpses = new Corpse[CorpseCapacity];
    public ReadOnlySpan<Corpse> Corpses => corpses;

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
        int oldest = ArrowCapacity;
        for (int i = ArrowCapacity; i < corpses.Length; i++)
        {
            if (corpses[i].Phase == CorpsePhase.None) return i;
            if (corpses[i].Born < corpses[oldest].Born) oldest = i;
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

    private void ReleaseCorpse(int slot)
    {
        ref var body = ref corpses[slot];
        if (body.Phase != CorpsePhase.Attached) return;
        if (Tuning.CorpseRules.Fade is { } fade && ActionTick - body.Born >= fade.DelayTicks + fade.DurationTicks)
        {
            body = default;
            return;
        }
        FollowArrow(ref body, arrows[slot]);
        body.Phase = CorpsePhase.Falling;
        // Once released the horizontal attachment offset is free. Keep the release
        // tick there for the turn onto the floor while Born continues to time the fade.
        if (Tuning.CorpseRules.Fade == null)
            body.Born = ActionTick; // Original v43 replay layout and lifetime.
        else
            body.OffsetX = ActionTick;
        body.Vx = body.Vy = 0;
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
        if (body.Phase != CorpsePhase.Attached) return false;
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
                FollowArrow(ref body, arrows[slot]);
                continue;
            }
            if (ActionTick - body.Born >= lifetime)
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
        }
    }
}
