using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Simulation;

namespace Tower.Diagnostics;

internal static partial class CoopDiagnostics
{
    private static void CheckSoundTimeline()
    {
        var sounds = new CoopFeedback();
        WorldSound heard = WorldSound.None;
        int played = 0;
        int visuals = 0;
        void Play(FeedbackFrame frame) { heard |= frame.Sounds; played++; visuals += frame.Impacts.Length; }
        sounds.Record(new FeedbackFrame(10, WorldSound.Tink, new[] { new WorldImpact(ImpactKind.Tink, 0, 0, 0, 0) }));
        sounds.Record(new FeedbackFrame(11, WorldSound.Terrain, Array.Empty<WorldImpact>()));
        sounds.Present(11, 9, 0, Play);
        sounds.Record(new FeedbackFrame(10, WorldSound.None, Array.Empty<WorldImpact>())); // The correction removes the predicted clash.
        sounds.Record(new FeedbackFrame(11, WorldSound.Shield, new[] { new WorldImpact(ImpactKind.Shield, 0, 0, 1, 0, 0) }));
        sounds.Present(11, 11, 0, Play);
        sounds.Record(new FeedbackFrame(11, WorldSound.Bow, Array.Empty<WorldImpact>()));
        sounds.Present(11, 11, 0, Play);
        if (heard != WorldSound.Shield || played != 1 || visuals != 1)
            throw new InvalidOperationException("Rollback presentation played a corrected or duplicate cue.");
        sounds.Reset();
        sounds.Record(new FeedbackFrame(1, WorldSound.Catch, Array.Empty<WorldImpact>()));
        sounds.Present(1, 1, 0, Play);
        if (heard != (WorldSound.Shield | WorldSound.Catch) || played != 2)
            throw new InvalidOperationException("The next match inherited the audio playback cursor.");
        Console.WriteLine("Rollback presentation corrections, duplicate suppression and match reset passed.");
    }

    private static void CheckJumpAndCatchRollback()
    {
        const int local = 1;
        var world = new CoopWorld(GameplayConfiguration.Current);
        var archer = world.Actors[0];
        world.FixtureActors[local].Coyote = 3;
        world.FixtureActors[0].Coyote = 3;
        world.FixtureArrows[0] = new CoopWorld.Arrow
        {
            Mode = 1, Owner = 2, X = archer.X + 5 * CoopWorld.Scale, Y = archer.Y - 6 * CoopWorld.Scale,
            Vx = world.Tuning.Arrows.ArrowLaunchSpeed * CoopWorld.Scale / 60
        };
        var original = world.InitialSnapshot();
        var feel = new GameFeelTuning();
        var effects = new ArenaFeedback(feel, world.Tuning);
        var timeline = new CoopFeedback();
        int[] jumpSounds = new int[2];
        int catchSounds = 0;
        void Play(FeedbackFrame frame)
        {
            effects.Apply(frame, world);
            if (frame.Sounds.HasFlag(WorldSound.Jump))
                jumpSounds[frame.Impacts.Single().Target]++;
            if (frame.Sounds.HasFlag(WorldSound.Catch))
                catchSounds++;
        }

        world.Step(CoopInput.Right | CoopInput.Dodge, CoopInput.Jump);
        var predicted = FeedbackFrame.Capture(world);
        if (!predicted.Sounds.HasFlag(WorldSound.Catch))
            throw new InvalidOperationException("The predicted arrow missed the catch fixture.");
        timeline.Record(predicted);
        timeline.Present(1, 0, local, Play);
        if (jumpSounds[local] != 1 || effects.Puffs.Count != 1 ||
            catchSounds != 0 || effects.CatchChain != 0 || effects.Shake != Point.Zero || effects.TryGetHeldPose(0, out _))
            throw new InvalidOperationException("Local takeoff and predicted catch used the wrong presentation timing.");

        world.Load(original);
        world.Step(CoopInput.Jump, CoopInput.Jump);
        timeline.Record(FeedbackFrame.Capture(world));
        timeline.Present(1, 0, local, Play);
        if (jumpSounds[0] != 0 || effects.Puffs.Count != 1)
            throw new InvalidOperationException("Resimulation replayed a jump or exposed the remote jump early.");
        timeline.Present(1, 1, local, Play);
        timeline.Present(1, 1, local, Play);
        if (jumpSounds[local] != 1 || jumpSounds[0] != 1 || catchSounds != 0 ||
            effects.CatchChain != 0 || effects.TryGetHeldPose(0, out _) || effects.Shake != Point.Zero ||
            effects.Puffs.Count != 2 || effects.Particles.Count != 0 || effects.Combat.Count != 0)
            throw new InvalidOperationException("A rewritten catch left feedback or simultaneous jumps were lost or repeated.");

        timeline.Reset();
        effects.Reset();
        world.Load(original);
        world.Step(CoopInput.Right | CoopInput.Dodge, CoopInput.Jump);
        timeline.Record(FeedbackFrame.Capture(world));
        timeline.Present(1, 0, local, Play);
        timeline.Record(predicted);
        timeline.Present(1, 1, local, Play);
        timeline.Present(1, 1, local, Play);
        if (jumpSounds[local] != 2 || catchSounds != 1 || effects.CatchChain != 1 ||
            !effects.TryGetHeldPose(0, out _) || effects.Combat.Count != 1 ||
            effects.Combat[0] is not { Sheet: CombatSheet.Crossfire, Row: 1 })
            throw new InvalidOperationException("A confirmed catch failed to present exactly once.");
        Console.WriteLine("Local jump replay, simultaneous remote takeoff, canceled catch and confirmed catch effects passed.");
    }

    private static void CheckDodgeAndBowRollback()
    {
        Check(ImpactKind.DodgeStart, WorldSound.Dash, CoopInput.Dodge | CoopInput.Right, 1);
        Check(ImpactKind.BowRelease, WorldSound.Bow, 0, 2);

        static void Check(ImpactKind kind, WorldSound sound, CoopInput input, int actionsPerPlayer)
        {
            const int local = 1;
            var world = new CoopWorld(GameplayConfiguration.Current);
            if (kind == ImpactKind.BowRelease)
            {
                const CoopInput aim = CoopInput.Shoot | CoopInput.ShootAlt;
                world.Step(aim, aim);
                if (world.Sounds.HasFlag(sound) || world.Impacts.Any(hit => hit.Kind == kind))
                    throw new InvalidOperationException("Aiming played the bow release early.");
            }

            var saved = world.InitialSnapshot();
            var timeline = new CoopFeedback();
            var effects = new ArenaFeedback(new GameFeelTuning(), world.Tuning);
            int[] heard = new int[2];
            int particlesPerAction = kind == ImpactKind.DodgeStart ? 3 : 2;
            void Play(FeedbackFrame frame)
            {
                if (frame.Sounds.HasFlag(sound))
                {
                    var impact = frame.Impacts.Single();
                    if (impact.Kind != kind)
                        throw new InvalidOperationException($"Missing visual cue for {sound}.");
                    heard[impact.Target]++;
                }
                effects.Apply(frame, world);
            }

            world.Step(input, input);
            int tick = world.Tick;
            timeline.Record(FeedbackFrame.Capture(world));
            timeline.Present(tick, tick - 1, local, Play);
            if (heard[local] != actionsPerPlayer || heard[0] != 0 ||
                effects.Particles.Count != actionsPerPlayer * particlesPerAction)
                throw new InvalidOperationException($"Incorrect predicted sound or particles for {kind}.");

            world.Load(saved);
            world.Step(input, input);
            timeline.Record(FeedbackFrame.Capture(world));
            timeline.Present(tick, tick - 1, local, Play);
            timeline.Present(tick, tick, local, Play);
            timeline.Present(tick, tick, local, Play);
            if (heard.Any(count => count != actionsPerPlayer) ||
                effects.Particles.Count != 2 * actionsPerPlayer * particlesPerAction)
                throw new InvalidOperationException($"Rollback lost or duplicated a {kind} cue.");
        }
        Console.WriteLine("Local dodge and dual bow releases paired sound and particles once across rollback.");
    }

    private static void CheckArenaFeedback()
    {
        const int scale = CoopWorld.Scale;
        var feel = new GameFeelTuning();
        var feedback = new ArenaFeedback(feel, GameplayConfiguration.Current);
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true);
        var snapshot = world.InitialSnapshot();
        var pose = world.Actors[0];
        var jump = new WorldImpact(ImpactKind.Jump, pose.X, pose.Y, 0, -scale, 0, pose);
        var wallJump = new WorldImpact(ImpactKind.WallJump, pose.X, pose.Y, -scale, -scale, 1, world.Actors[1]);
        var land = new WorldImpact(ImpactKind.Land, pose.X, pose.Y, 0, scale, 0, pose);
        var defeat = new WorldImpact(ImpactKind.Defeat, pose.X, pose.Y, scale, 0, 0, pose, 1, world.Actors[1]);
        var catchImpact = new WorldImpact(ImpactKind.Catch, pose.X, pose.Y, 0, scale, 0, pose);
        var otherCatch = new WorldImpact(ImpactKind.Catch, pose.X, pose.Y, 0, scale, 1, world.Actors[1]);
        void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException("Game feel check: " + message);
        }

        var debris = new ArenaFeedback(feel, GameplayConfiguration.Current);
        var shatter = new WorldImpact(ImpactKind.BreakableShatter, pose.X, pose.Y, 0, -scale);
        debris.Apply(new FeedbackFrame(1, WorldSound.Break, new[] { shatter }));
        Require(debris.Particles.Count == 7 && debris.Particles.All(p => p.Size == 1 && !p.Dust),
            "breaking a block emits a small burst of one-pixel debris");

        var gameplay = GameplayConfiguration.Current;
        foreach (int id in new[] { CoopWorld.GroundEnemy, CoopWorld.FirstFlyer })
        {
            var enemyFeedback = new ArenaFeedback(feel, gameplay);
            int duration = id == CoopWorld.GroundEnemy ? gameplay.Enemies.Archer.DefeatTicks :
                gameplay.Enemies.FlyingEye.DefeatTicks;
            var enemyPose = pose;
            enemyPose.Kind = id == CoopWorld.GroundEnemy ? ArenaPieceKind.Archer :
                ArenaPieceKind.FlyingEye;
            enemyFeedback.Apply(new FeedbackFrame(1, WorldSound.Hit,
                new[] { new WorldImpact(ImpactKind.Defeat, pose.X, pose.Y, scale, 0, id, enemyPose) }), world);
            Require(enemyFeedback.TryGetEnemyDefeatPose(id, out _) == (duration > 0),
                "confirmed enemy defeat remains visible briefly");
            for (int i = 0; i < duration; i++)
                enemyFeedback.Advance();
            Require(!enemyFeedback.TryGetEnemyDefeatPose(id, out _), "enemy defeat pose expires");
        }

        var padFeedback = new ArenaFeedback(feel, GameplayConfiguration.Current);
        padFeedback.ApplyMotion(new[] { new WorldImpact(ImpactKind.Jump, pose.X, pose.Y, 0, -scale, 0, pose, jumpPad: 2) });
        for (int tick = 0; tick <= 10; tick++)
        {
            int expected = tick < 2 ? 1 : tick < 6 ? 2 : tick < 10 ? 3 : 0;
            Require(padFeedback.JumpPadFrame(0) == 0 && padFeedback.JumpPadFrame(1) == expected,
                "only the activated jump pad compresses, extends, and settles");
            padFeedback.Advance();
        }
        padFeedback.ApplyMotion(new[] { jump });
        Require(padFeedback.JumpPadFrame(1) == 0, "a regular jump does not animate a pad");

        feedback.Apply(new FeedbackFrame(1, WorldSound.None, new[] { jump }));
        Require(feedback.GetScale(0).Y > 1 && feedback.GetScale(0).X < 1, "jump stretches only the sprite");
        Require(feedback.Puffs.Single().Kind == ArenaFeedback.PuffKind.Standing && feedback.Particles.Count == 0,
            "a standing jump emits one chalk puff without generic dust");
        var wallEffects = new ArenaFeedback(feel, world.Tuning);
        wallEffects.ApplyMotion([wallJump, new WorldImpact(ImpactKind.WallJump, pose.X, pose.Y, scale, -scale, 2, pose)]);
        Require(wallEffects.Puffs.Count == 2 && wallEffects.Particles.Count == 0 &&
            wallEffects.Puffs[0] is { Kind: ArenaFeedback.PuffKind.WallJump, Flip: true } &&
            wallEffects.Puffs[1] is { Kind: ArenaFeedback.PuffKind.WallJump, Flip: false } &&
            wallEffects.Puffs[0].Anchor.X > wallEffects.Puffs[1].Anchor.X,
            "wall jumps emit a single mirrored chalk bloom at each wall");
        feedback.Apply(new FeedbackFrame(2, WorldSound.None, new[] { land }));
        Require(feedback.GetScale(0).X > 1 && feedback.GetScale(0).Y < 1 &&
            feedback.Puffs.Count == 2 && feedback.Puffs[1].Kind == ArenaFeedback.PuffKind.Short,
            "a low-speed landing squashes the sprite and emits the smaller puff");
        var running = new WorldImpact(ImpactKind.Jump, 0, 80 * scale, -2 * scale, -scale, 2, pose);
        var heavy = new WorldImpact(ImpactKind.Land, 0, 80 * scale - 1, 0, 3 * scale, 3, pose);
        feedback.ApplyMotion([running, heavy]);
        Require(feedback.Puffs[2] is { Kind: ArenaFeedback.PuffKind.Running, Flip: true } &&
            feedback.Puffs[3] is { Kind: ArenaFeedback.PuffKind.Heavy, Anchor: { X: 0, Y: 80 } },
            "running puffs trail behind the player and heavy landings align with the floor");
        var quiet = new ArenaFeedback(feel with { ChalkPuff = new() { Opacity = 0 }, ChalkBloom = new() { WallJumpOpacity = 0 } }, world.Tuning);
        quiet.ApplyMotion([jump, running, land, heavy, wallJump]);
        Require(quiet.Puffs.Count == 0 && quiet.Particles.Count == 0 && quiet.GetScale(0).X > 1,
            "zero opacity removes jump and landing dust while preserving squash");
        feedback.Apply(new FeedbackFrame(3, WorldSound.Hit, new[] { defeat }));
        Require(feedback.TryGetHeldPose(0, out var held) && held.X == pose.X &&
            feedback.TryGetHeldPose(1, out _) && feedback.IsFlashing(0),
            "defeat holds both poses and flashes the target");
        Require(feedback.Shake == new Point(3, 0), "shake starts along the impact vector");
        for (int i = 0; i < feel.DefeatHoldFrames; i++)
        {
            Require(feedback.IsFlashing(0) == (i < feel.FlashFrames), "flash lasts two presentation ticks");
            Require(feedback.TryGetHeldPose(0, out _), "hold persists for five presentation ticks");
            feedback.Advance();
        }
        Require(!feedback.TryGetHeldPose(0, out _) && !feedback.TryGetHeldPose(1, out _), "hitstop expires on time");
        for (int i = 0; i < 15; i++)
            feedback.Advance();
        Require(feedback.Puffs.Count == 0 && feedback.Particles.Count == 0 && feedback.Shake == Point.Zero && feedback.GetScale(0) == Vector2.One,
            "particles, shake and squash expire");
        Require(world.InitialSnapshot().AsSpan().SequenceEqual(snapshot), "presentation leaves snapshot bytes untouched");

        feedback.Apply(new FeedbackFrame(20, WorldSound.Catch, new[] { catchImpact }));
        Require(feedback.CatchChain == 1 && feedback.TryGetHeldPose(0, out _), "catch starts a chain and a pose hold");
        for (int i = 0; i < feel.CatchHoldFrames; i++)
            feedback.Advance();
        Require(!feedback.TryGetHeldPose(0, out _), "catch holds for three ticks");
        feedback.Apply(new FeedbackFrame(21, WorldSound.Catch, new[] { otherCatch }));
        Require(feedback.CatchChain == 1, "another actor starts their own combo");
        feedback.Apply(new FeedbackFrame(22, WorldSound.Catch, new[] { catchImpact }));
        for (int i = 0; i < 6; i++)
        {
            var tap = new WorldImpact(ImpactKind.ChakramRicochet, 0, 0, 0, 0, spinBefore: 6 - i, spinCapacity: 6);
            Require(Math.Abs(GameAudio.ChakramPitch([tap]) + i / 24f) < .00001f, "Chakram pitch follows spin");
        }
        Require(feedback.CatchChain == 2 && GameAudio.ComboPitch(2, feel) > GameAudio.ComboPitch(1, feel), "combo pitch rises");
        feedback.Apply(new FeedbackFrame(100, WorldSound.Catch, new[] { catchImpact }));
        Require(feedback.CatchChain == 1, "combo expires after the window");

        feedback.Reset();
        world.FixtureActors[0].Respawn = int.MaxValue;
        feedback.Apply(new FeedbackFrame(1, WorldSound.Hit, new[] { defeat }), world);
        Require(!feedback.TryGetHeldPose(0, out _), "late online cues do not redraw defeated actors");
        feedback.Reset();
        Require(feedback.Shake == Point.Zero && feedback.Particles.Count == 0 && feedback.CatchChain == 0,
            "seeking or leaving can clear transient feedback");
        Console.WriteLine("Presentation hitstop, flashes, directional shake, squash, particles and combo pitch passed.");
    }
}
