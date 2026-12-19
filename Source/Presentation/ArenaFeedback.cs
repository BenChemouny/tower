using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Tower.Session.Netcode;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed class ArenaFeedback(GameFeelTuning tuning, GameplayTuning gameplay)
{
    public Tower.Session.Playback.BossPlayback Bosses { get; } = new();
    internal readonly record struct Particle(Vector2 Origin, Vector2 Velocity, Color Color, int Born, int Life, int Size, bool Dust);
    // The first four rows use ChalkPuff. Wall jumps use the separate ChalkBloom atlas.
    internal enum PuffKind { Standing, Running, Short, Heavy, WallJump }
    internal readonly record struct Puff(Point Anchor, PuffKind Kind, bool Flip, int Born);
    internal const int PuffFrames = 20;
    private readonly List<Puff> puffs = new();
    public IReadOnlyList<Puff> Puffs => puffs;
    public float PuffOpacity => tuning.ChalkPuff.Opacity;
    public ChalkBloomTuning ChalkBloom => tuning.ChalkBloom;
    public int Age(Puff puff) => tick - puff.Born;
    private readonly List<CombatCue> combat = new();
    public IReadOnlyList<CombatCue> Combat => combat;
    public int Age(CombatCue cue) => tick - cue.Born;

    private struct ActorEffect
    {
        public CoopWorld.Actor Pose;
        public int HoldUntil, FlashUntil, ShieldFlashUntil, StretchUntil, StretchDuration;
        public Vector2 Stretch;
    }

    private readonly (CoopWorld.Actor Pose, Vector2 Travel, int Start, int Duration)[] enemyDefeats =
        new (CoopWorld.Actor, Vector2, int, int)[CoopWorld.ActorCount];
    internal readonly record struct ArcherRelease(int Tick, int Generation, int X, int Y);
    private readonly ArcherRelease[] releases = new ArcherRelease[CoopWorld.ActorCount];
    public ArcherRelease LastArcherRelease(int id) => releases[id];

    public void TrackArcherReleases(FeedbackFrame frame)
    {
        foreach (var hit in frame.Impacts)
            if (hit.Kind == ImpactKind.ArcherRelease)
                releases[hit.Target] = new(frame.Tick, hit.TargetPose.Generation, hit.Vx, hit.Vy);
    }

    private readonly ActorEffect[] actors = new ActorEffect[CoopWorld.ActorCount];
    private readonly (CoopWorld.Arrow Pose, int Until)[] heldArrows = new (CoopWorld.Arrow, int)[CoopWorld.ArrowCapacity];
    private readonly List<Particle> particles = new();
    private readonly Dictionary<int, int> jumpPads = new();
    private const int JumpPadAnimationTicks = 10;
    private const int MaxParticles = 128;
    private int tick, shakeStart, shakeDuration;
    private float shakeStrength;
    private Vector2 shakeDirection;
    private struct Combo
    {
        public int Count, Last;
    }

    private readonly Combo[] kills = new Combo[CoopWorld.ActorCount];
    private readonly Combo[] catches = new Combo[CoopWorld.ActorCount];
    public int KillChain { get; private set; }
    public int CatchChain { get; private set; }
    public IReadOnlyList<Particle> Particles => particles;

    public Point Shake
    {
        get
        {
            int age = tick - shakeStart;
            if (age >= shakeDuration)
                return Point.Zero;
            float remaining = 1 - age / (float)shakeDuration;
            float amplitude = shakeStrength * remaining * remaining * MathF.Cos(age * 1.35f);
            return new Point((int)MathF.Round(shakeDirection.X * amplitude), (int)MathF.Round(shakeDirection.Y * amplitude));
        }
    }

    public void Advance()
    {
        tick++;
        for (int i = puffs.Count - 1; i >= 0; i--)
            if (Age(puffs[i]) >= PuffFrames) puffs.RemoveAt(i);
        for (int i = combat.Count - 1; i >= 0; i--)
            if (Age(combat[i]) >= combat[i].Duration) combat.RemoveAt(i);
        if (jumpPads.Count != 0 && tick % JumpPadAnimationTicks == 0)
        {
            foreach (var (pad, start) in jumpPads)
                if (tick - start >= JumpPadAnimationTicks)
                    jumpPads.Remove(pad);
        }
        for (int i = particles.Count - 1; i >= 0; i--)
            if (tick - particles[i].Born >= particles[i].Life)
                particles.RemoveAt(i);
    }

    public void Apply(FeedbackFrame frame, CoopWorld live = null)
    {
        KillChain = CatchChain = 0;
        Bosses.Remember(frame.BossCues, live);
        ApplyMotion(frame.Impacts, landings: live == null);
        int parried = 0;
        foreach (var impact in frame.Impacts)
        {
            var direction = new Vector2(impact.Vx, impact.Vy);
            direction = direction == Vector2.Zero ? Vector2.UnitY : Vector2.Normalize(direction);
            switch (impact.Kind)
            {
                case ImpactKind.ArrowTerrain:
                case ImpactKind.SpearTerrain:
                case ImpactKind.ChakramRicochet:
                    ShowCombat(impact);
                    break;
                case ImpactKind.DodgeStart when impact.Target < CoopWorld.PlayerCapacity:
                    Burst(impact, -direction, ArenaView.ActorColor(impact.Target), 3, dust: true);
                    break;
                case ImpactKind.BowRelease:
                case ImpactKind.SpearRelease:
                    Burst(impact, direction, ArenaView.ActorColor(impact.Target), 2);
                    break;
                case ImpactKind.CrusherImpact:
                    if (frame.BossCues != null && Array.Exists(frame.BossCues,
                        cue => cue.Moment == BossMoment.Impact && cue.X == impact.X && cue.Y == impact.Y)) break;
                    CrusherDust(impact);
                    StartShake(Vector2.UnitY, tuning.CrusherShakePixels, tuning.CrusherShakeFrames);
                    break;
                case ImpactKind.CrusherTravelStop:
                    StartShake(Vector2.UnitY, tuning.CrusherShakePixels * .5f, tuning.CrusherShakeFrames);
                    break;
                case ImpactKind.BulletImpact:
                    Burst(impact, -direction, ArenaView.BulletColor, 5);
                    break;
                case ImpactKind.BreakableShatter:
                    Burst(impact, -Vector2.UnitY, new Color(200, 133, 224), 7);
                    break;
                case ImpactKind.Catch when impact.TargetPose.Kind == ArenaPieceKind.Collector:
                    break;
                case ImpactKind.Catch:
                    Hold(impact.Target, impact.TargetPose, tuning.CatchHoldFrames, flash: false, live);
                    ShowCombat(impact);
                    StartShake(direction, tuning.LightShakePixels, tuning.LightShakeFrames);
                    CatchChain = Math.Max(CatchChain, CountCombo(ref catches[impact.Target], frame.Tick));
                    break;
                case ImpactKind.Tink:
                    HoldArrow(impact.Target, impact.FirstArrow, live);
                    HoldArrow(impact.Source, impact.SecondArrow, live);
                    ShowCombat(impact);
                    break;
                case ImpactKind.PerfectBlock:
                    // Keep a volley readable with one burst per defender per tick.
                    if ((parried & (1 << impact.Target)) != 0) break;
                    parried |= 1 << impact.Target;
                    actors[impact.Target].ShieldFlashUntil = tick + tuning.PerfectBlockFlashFrames;
                    Hold(impact.Target, impact.TargetPose, tuning.PerfectBlockHoldFrames, false, live);
                    ShowCombat(impact);
                    StartShake(direction, tuning.PerfectBlockShakePixels, tuning.LightShakeFrames);
                    break;
                case ImpactKind.Shield:
                case ImpactKind.PeltastBlock:
                    if (impact.Kind == ImpactKind.PeltastBlock)
                        actors[impact.Target].ShieldFlashUntil = tick + tuning.FlashFrames;
                    else
                        actors[impact.Target].FlashUntil = tick + tuning.FlashFrames;
                    if (impact.Kind == ImpactKind.PeltastBlock ||
                        (uint)impact.Target < CoopWorld.PlayerCapacity && impact.TargetPose.Shield > 0)
                        ShowCombat(impact);
                    else
                        Burst(impact, -direction, Color.LightSkyBlue, tuning.ShieldSparkCount);
                    StartShake(direction, tuning.LightShakePixels, tuning.LightShakeFrames);
                    break;
                case ImpactKind.EnemyHurt:
                    ShowCombat(impact);
                    if (impact.TargetPose.Kind == ArenaPieceKind.BellEye)
                    {
                        if (frame.BossCues is { Length: > 0 }) break;
                        StartShake(direction, tuning.LightShakePixels, tuning.LightShakeFrames);
                        break;
                    }
                    actors[impact.Target].FlashUntil = tick + tuning.FlashFrames;
                    break;
                case ImpactKind.Defeat:
                    if (impact.Target >= CoopWorld.PlayerCapacity && frame.BossCues != null &&
                        Array.Exists(frame.BossCues, cue => cue.Moment == BossMoment.Defeat && cue.Actor == impact.Target))
                        break;
                    if (impact.Source >= 0 && impact.Source != impact.Target)
                        Hold(impact.Source, impact.SourcePose, tuning.CatchHoldFrames, flash: false, live);
                    if (impact.Target < CoopWorld.PlayerCapacity)
                        Hold(impact.Target, impact.TargetPose, tuning.DefeatHoldFrames, flash: true, live);
                    else if (impact.TargetPose.Kind != ArenaPieceKind.BellEye)
                        BeginEnemyDefeat(impact, direction);
                    ShowCombat(impact);
                    StartShake(direction, tuning.DefeatShakePixels, tuning.DefeatShakeFrames);
                    if (impact.Source >= 0)
                        KillChain = Math.Max(KillChain, CountCombo(ref kills[impact.Source], frame.Tick));
                    break;
            }
        }
    }

    public void ApplyMotion(IReadOnlyList<WorldImpact> impacts, bool jumps = true, bool landings = true)
    {
        foreach (var impact in impacts)
        {
            if (jumps && impact.Kind is (ImpactKind.Jump or ImpactKind.WallJump))
            {
                Stretch(impact.Target, new Vector2(tuning.JumpScaleX, tuning.JumpScaleY), tuning.StretchFrames);
                if (impact.JumpPad != 0)
                    jumpPads[impact.JumpPad - 1] = tick;
                bool wallJump = impact.Kind == ImpactKind.WallJump;
                if (wallJump && impact.Target < CoopWorld.PlayerCapacity)
                {
                    // Use the takeoff impact even when confirmation arrives after the player left the wall.
                    int wall = -Math.Sign(impact.Vx);
                    int x = (int)MathF.Round(impact.X / (float)CoopWorld.Scale + wall * gameplay.Player.ActorWidthPixels * .5f);
                    if (ChalkBloom.WallJumpOpacity > 0)
                        puffs.Add(new Puff(new Point(x, impact.Y / CoopWorld.Scale - 5), PuffKind.WallJump, wall > 0, tick));
                    continue;
                }
                if (!wallJump && impact.Target < CoopWorld.PlayerCapacity && impact.TargetPose.WingUsed == 0)
                {
                    bool running = Math.Abs(impact.Vx) >= FixedMath.SpeedPerTick(tuning.ChalkPuff.RunningSpeedPixelsPerSecond);
                    AddPuff(impact, running ? PuffKind.Running : PuffKind.Standing);
                    continue;
                }
                var direction = wallJump ? new Vector2(Math.Sign(impact.Vx), 0) : -Vector2.UnitY;
                Burst(impact, direction, ArenaView.ActorColor(impact.Target, impact.TargetPose.Kind),
                    wallJump ? tuning.WallJumpDustCount : tuning.JumpDustCount, dust: true);
            }
            else if (landings && impact.Kind == ImpactKind.Land)
            {
                Stretch(impact.Target, new Vector2(tuning.LandScaleX, tuning.LandScaleY), tuning.StretchFrames);
                if (impact.Target < CoopWorld.PlayerCapacity)
                {
                    bool heavy = impact.Vy >= FixedMath.SpeedPerTick(tuning.ChalkPuff.HeavyLandingSpeedPixelsPerSecond);
                    AddPuff(impact, heavy ? PuffKind.Heavy : PuffKind.Short);
                }
                else
                    Burst(impact, -Vector2.UnitY, new Color(132, 126, 135), tuning.DustCount, dust: true);
            }
        }
    }

    private void AddPuff(WorldImpact impact, PuffKind kind)
    {
        if (PuffOpacity == 0) return;
        // Collision can leave feet a fraction of a pixel above the supporting face.
        var feet = new Point(impact.X / CoopWorld.Scale, (impact.Y + CoopWorld.Scale - 1) / CoopWorld.Scale);
        puffs.Add(new Puff(feet, kind, kind == PuffKind.Running && impact.Vx < 0, tick));
    }

    private int CountCombo(ref Combo combo, int frame)
    {
        combo.Count = tuning.ComboWindowFrames == 0 || frame - combo.Last > tuning.ComboWindowFrames
            ? 1 : Math.Min(tuning.ComboPitchSteps + 1, combo.Count + 1);
        combo.Last = frame;
        return combo.Count;
    }

    private void HoldArrow(int index, CoopWorld.Arrow pose, CoopWorld live)
    {
        if (index < 0)
            return;
        if (live != null)
        {
            pose = live.Arrows[index];
            if (pose.Mode == 0 || pose.Ricochet != 2)
                return;
        }
        heldArrows[index] = (pose, tick + tuning.ClashHoldFrames);
    }

    public CoopWorld.Arrow DrawnArrow(int index, CoopWorld.Arrow current)
    {
        var hold = heldArrows[index];
        return hold.Until > tick && current.Ricochet == 2 && current.Owner == hold.Pose.Owner
            ? hold.Pose : current;
    }

    private void Hold(int id, CoopWorld.Actor pose, int duration, bool flash, CoopWorld live)
    {
        if (live != null)
        {
            // Stable co-op feedback arrives after prediction. Hold survivors where
            // they are now and do not bring a defeated actor back onto the screen.
            pose = live.Actors[id];
            if (pose.Respawn != 0)
                return;
        }
        ref var effect = ref actors[id];
        if (effect.HoldUntil <= tick + duration)
        {
            effect.HoldUntil = tick + duration;
            effect.Pose = pose;
        }
        if (flash)
            effect.FlashUntil = tick + tuning.FlashFrames;
    }

    private void Stretch(int id, Vector2 scale, int duration)
    {
        actors[id].Stretch = scale;
        actors[id].StretchUntil = tick + duration;
        actors[id].StretchDuration = duration;
    }

    private void StartShake(Vector2 direction, float strength, int duration)
    {
        if (strength == 0 || duration == 0)
            return;
        int age = tick - shakeStart;
        if (age < shakeDuration && strength < shakeStrength)
        {
            float remaining = 1 - age / (float)shakeDuration;
            if (strength < shakeStrength * remaining * remaining)
                return;
        }
        shakeStart = tick;
        shakeDirection = direction;
        shakeStrength = strength;
        shakeDuration = duration;
    }

    private void ShowCombat(WorldImpact impact)
    {
        var cue = CombatCue.Make(impact, tuning, gameplay, tick);
        if (cue.Opacity > 0) combat.Add(cue);
    }

    private void Burst(WorldImpact impact, Vector2 direction, Color color, int count, bool dust = false)
        => Burst(new Vector2(impact.X, impact.Y) / CoopWorld.Scale, direction, color, count, dust);

    private void CrusherDust(WorldImpact impact)
    {
        var center = new Vector2(impact.X, impact.Y) / CoopWorld.Scale - Vector2.UnitY;
        float edge = Math.Max(0, impact.WidthPixels / 2f - 1);
        var color = new Color(197, 155, 127);
        Burst(center - Vector2.UnitX * edge, Vector2.Normalize(new Vector2(-1, -.3f)), color, tuning.CrusherDustPerSide);
        Burst(center + Vector2.UnitX * edge, Vector2.Normalize(new Vector2(1, -.3f)), color, tuning.CrusherDustPerSide);
    }

    private void Burst(Vector2 origin, Vector2 direction, Color color, int count, bool dust = false)
    {
        var across = new Vector2(-direction.Y, direction.X);
        for (int i = 0; i < count && particles.Count < MaxParticles; i++)
        {
            float spread = count == 1 ? 0 : i / (float)(count - 1) * 2 - 1;
            var velocity = direction * (dust ? .25f : .75f + (i % 3) * .25f) +
                across * spread * (dust ? 1.05f : 1.5f);
            int size = dust ? 2 : 1;
            particles.Add(new Particle(origin, velocity, color, tick, tuning.ParticleLifeFrames + i % 5,
                size, dust));
        }
    }

    public int JumpPadFrame(int index)
    {
        if (!jumpPads.TryGetValue(index, out int start))
            return 0;
        return (tick - start) switch
        {
            < 2 => 1,
            < 6 => 2,
            < JumpPadAnimationTicks => 3,
            _ => 0
        };
    }

    public bool TryGetHeldPose(int id, out CoopWorld.Actor pose)
    {
        pose = actors[id].Pose;
        return actors[id].HoldUntil > tick;
    }

    private void BeginEnemyDefeat(WorldImpact impact, Vector2 direction)
    {
        int id = impact.Target;
        var (duration, distance) = impact.TargetPose.Kind switch
        {
            ArenaPieceKind.Archer or ArenaPieceKind.ArmorArcher => (gameplay.Enemies.Archer.DefeatTicks, gameplay.Enemies.Archer.DefeatTravelPixels),
            _ => (gameplay.Enemies.FlyingEye.DefeatTicks, gameplay.Enemies.FlyingEye.DefeatTravelPixels)
        };
        var travel = direction * distance;
        if (ArenaDefinition.IsArcher(impact.TargetPose.Kind))
            travel.Y = 0;
        enemyDefeats[id] = (impact.TargetPose, travel, tick, duration);
        actors[id].FlashUntil = tick + tuning.FlashFrames;
    }

    public bool TryGetEnemyDefeatPose(int id, out CoopWorld.Actor pose)
    {
        var effect = enemyDefeats[id];
        pose = effect.Pose;
        int age = tick - effect.Start;
        if (age >= effect.Duration)
            return false;
        float progress = age / (float)effect.Duration;
        var offset = effect.Travel * (1 - (1 - progress) * (1 - progress));
        if (CoopWorld.IsFlyer(pose.Kind))
            offset.Y += gameplay.Enemies.FlyingEye.DefeatFallPixels * progress * progress;
        pose.X += (int)(offset.X * CoopWorld.Scale);
        pose.Y += (int)(offset.Y * CoopWorld.Scale);
        pose.Aiming = pose.Dash = pose.Shield = pose.Health = pose.Ammo = 0;
        return true;
    }

    public bool IsFlashing(int id) => actors[id].FlashUntil > tick;
    public bool IsShieldFlashing(int id) => actors[id].ShieldFlashUntil > tick;

    public Vector2 GetScale(int id)
    {
        var effect = actors[id];
        return effect.StretchUntil > tick
            ? Vector2.Lerp(Vector2.One, effect.Stretch, (effect.StretchUntil - tick) / (float)effect.StretchDuration)
            : Vector2.One;
    }

    public (Vector2 Position, float Alpha) Sample(Particle particle)
    {
        int age = tick - particle.Born;
        var position = particle.Origin + particle.Velocity * age + Vector2.UnitY * (particle.Dust ? .015f : .035f) * age * age;
        return (position, 1 - age / (float)particle.Life);
    }

    public void Reset()
    {
        Array.Clear(actors);
        Bosses.Reset();
        Array.Clear(enemyDefeats);
        Array.Clear(releases);
        Array.Clear(heldArrows);
        particles.Clear();
        puffs.Clear();
        combat.Clear();
        jumpPads.Clear();
        tick = shakeStart = shakeDuration = 0;
        Array.Clear(kills);
        Array.Clear(catches);
        KillChain = CatchChain = 0;
    }
}
