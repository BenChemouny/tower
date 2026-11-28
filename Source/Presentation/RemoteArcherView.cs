using Microsoft.Xna.Framework;

using Tower.Simulation;

namespace Tower.Presentation;

// Rendering state only. Rollback never reads or restores this offset.
internal sealed class RemoteArcherView
{
    private const float Retention = .70f;
    private const float MaxOffset = 24f;
    private Vector2 offset;
    private bool visible;
    public Vector2 Position { get; private set; }

    public void Reset()
    {
        offset = Vector2.Zero;
        visible = false;
    }

    public void Update(CoopWorld.Actor actor, (CoopWorld.Actor Before, CoopWorld.Actor After)? correction = null)
    {
        if (actor.Respawn != 0)
        {
            Reset();
            return;
        }

        offset *= Retention;
        if (visible && correction is { } poses)
        {
            if (poses.Before.Respawn == 0 && poses.After.Respawn == 0)
            {
                Vector2 delta = Pixels(poses.Before) - Pixels(poses.After);
                offset += new Vector2(Shortest(delta.X, CoopWorld.Width), Shortest(delta.Y, CoopWorld.Height));
                float length = offset.Length();
                if (length > MaxOffset)
                    offset *= MaxOffset / length;
            }
            else
                offset = Vector2.Zero;
        }

        if (offset.LengthSquared() < .01f)
            offset = Vector2.Zero;
        Vector2 target = Pixels(actor) + offset;
        Position = new Vector2(Wrap(target.X, CoopWorld.Width), Wrap(target.Y, CoopWorld.Height));
        visible = true;
    }

    private static Vector2 Pixels(CoopWorld.Actor actor) =>
        new(actor.X / (float)CoopWorld.Scale, actor.Y / (float)CoopWorld.Scale);

    private static float Shortest(float delta, int period) =>
        Wrap(delta + period / 2f, period) - period / 2f;

    private static float Wrap(float value, int period) => (value % period + period) % period;
}
