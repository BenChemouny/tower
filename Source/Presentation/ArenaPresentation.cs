using Microsoft.Xna.Framework;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed class ArenaPresentation(ArenaView view, GameAudio audio)
{
    private readonly ArenaFeedback feedback = new(GameFeelTuning.Current, GameplayConfiguration.Current);
    private readonly RemoteArcherView remote = new();

    public void SetPlayerAppearance(int slot, PlayerAppearance? appearance) => view.PlayerLooks[slot] = appearance;
    public Point Shake => feedback.Shake;

    public void Present(FeedbackFrame frame, CoopWorld live, bool enhanced)
    {
        feedback.TrackArcherReleases(frame);
        if (enhanced)
            feedback.Apply(frame, live);
        audio.Play(frame, feedback.KillChain, feedback.CatchChain, enhanced);
    }

    public void RestoreBossCue(BossCue cue) => feedback.Bosses.Remember([cue], silent: true);

    public void Advance() => feedback.Advance();
    public void ApplyMotion(CoopWorld world) => feedback.ApplyMotion(world.Impacts, jumps: false);
    public void ResetEffects()
    {
        feedback.Reset();
        view.ResetMovementEffects();
    }
    public void ResetRemote() => remote.Reset();

    public void Reset()
    {
        ResetEffects();
        ResetRemote();
    }

    public void UpdateRemote(CoopWorld.Actor actor, (CoopWorld.Actor Before, CoopWorld.Actor After)? correction = null) =>
        remote.Update(actor, correction);

    public CoopWorld.Actor DrawnActor(CoopWorld world, int id, ArenaDisplay display) =>
        display != ArenaDisplay.Hitboxes && feedback.TryGetHeldPose(id, out var pose) ? pose : world.Actors[id];

    public void Render(CoopWorld world, int localSlot, bool dark, bool showRemote, Matrix transform,
        ArenaDisplay display, CoopWorld forecast, CoopWorld demo, LevelFile level, LightingView lighting = LightingView.Final,
        bool effects = true, bool resultConfirmed = false, bool paused = false)
    {
        feedback.Bosses.Direction = level?.Presentation ?? BossDirection.Standard;
        feedback.Bosses.Opening(world);
        if (effects) audio?.Score(world, feedback.Bosses, paused, resultConfirmed);
        view.Render(world, localSlot, dark, showRemote ? remote.Position : null, transform, display, forecast,
            feedback, demo, level?.Background ?? ArenaBackdrop.CumulusBlue, level?.Lighting, level?.Lighting != null ? lighting : LightingView.Original, effects, resultConfirmed);
    }
}
