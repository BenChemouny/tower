using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed class ArenaPresentation(GraphicsDevice device, GameAudio audio) : IDisposable
{
    private readonly ArenaView view = new(device);
    private readonly ArenaFeedback feedback = new(GameFeelTuning.Current, GameplayConfiguration.Current);
    private readonly RemoteArcherView remote = new();

    public Point Shake => feedback.Shake;

    public void Present(FeedbackFrame frame, CoopWorld live, bool enhanced)
    {
        if (enhanced)
            feedback.Apply(frame, live);
        audio.Play(frame.Sounds, feedback.KillChain, feedback.CatchChain, enhanced);
    }

    public void Advance() => feedback.Advance();
    public void ApplyMotion(CoopWorld world) => feedback.ApplyMotion(world.Impacts);
    public void ResetEffects() => feedback.Reset();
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
        ArenaDisplay display, CoopWorld forecast) =>
        view.Render(world, localSlot, dark, showRemote ? remote.Position : null, transform, display, forecast, feedback);

    public void Dispose() => view.Dispose();
}
