using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input.Touch;
using Tower.Simulation;

namespace Tower.Input;

internal sealed class TouchControls
{
    internal static readonly CoopInput[] Actions = [CoopInput.Jump, CoopInput.Dodge, CoopInput.Shoot];
    private readonly int?[] fingers = new int?[4];
    private const int Stick = 3;
    public Vector2 Anchor { get; private set; }
    public Vector2 Offset { get; private set; }
    public CoopInput Held { get; private set; }

    // Bounds in a 360-high landscape viewport, relative to the lower right corner.
    internal static Rectangle Bounds(int index, int width, int height)
    {
        Rectangle r = index switch
        {
            0 => new(-148, -116, 54, 110),
            1 => new(-116, -148, 103, 54),
            _ => new(-94, -94, 68, 68)
        };
        float scale = Scale(width, height);
        return new(width + (int)MathF.Round(r.X * scale), height + (int)MathF.Round(r.Y * scale),
            (int)MathF.Round(r.Width * scale), (int)MathF.Round(r.Height * scale));
    }

    private static float Scale(int width, int height) => Math.Min(width / 500f, height / 360f);

    private static bool Hits(int index, Vector2 position, int width, int height)
    {
        float scale = Scale(width, height);
        Vector2 center = new(width - 60 * scale, height - 60 * scale);
        Vector2 delta = (position - center) / scale;
        float radius = delta.Length();
        if (index == 2) return radius <= 38;
        if (radius < 41 || radius > 90) return false;
        float angle = (MathHelper.ToDegrees(MathF.Atan2(delta.Y, delta.X)) + 360) % 360;
        return index == 0 ? angle is >= 139 and <= 223 : angle is >= 227 and <= 305;
    }

    public void Reset()
    {
        Array.Clear(fingers);
        Held = 0;
        Offset = Vector2.Zero;
    }

    public CoopInput Read(TouchCollection touches, int width, int height) =>
        Read(touches, new Rectangle(0, 0, width, height));

    public CoopInput Read(TouchCollection touches, Rectangle area)
    {
        int width = area.Width, height = area.Height;
        Vector2 origin = area.Location.ToVector2();
        Held = 0;
        Offset = Vector2.Zero;
        float scale = Scale(width, height);
        if (scale <= 0) { Reset(); return 0; }
        for (int i = 0; i < fingers.Length; i++)
            if (fingers[i] is int id && (!touches.FindById(id, out var touch) || touch.State == TouchLocationState.Released))
                fingers[i] = null;

        foreach (var touch in touches)
        {
            if (touch.State != TouchLocationState.Pressed || !area.Contains(touch.Position.ToPoint())) continue;
            if (touch.Position.X - origin.X < width * .5f)
            {
                if (fingers[Stick] != null) continue;
                fingers[Stick] = touch.Id;
                Anchor = touch.Position;
                continue;
            }
            for (int i = 0; i < Actions.Length; i++)
            {
                if (fingers[i] == null && Hits(i, touch.Position - origin, width, height))
                {
                    fingers[i] = touch.Id;
                    break;
                }
            }
        }

        for (int i = 0; i < Actions.Length; i++)
            if (fingers[i].HasValue) Held |= Actions[i];

        if (fingers[Stick] is int stick && touches.FindById(stick, out var finger))
        {
            Vector2 delta = finger.Position - Anchor;
            float radius = 28 * scale;
            Offset = delta / Math.Max(1f, delta.Length() / radius);
            Vector2 direction = ArcherInput.Stick(new Vector2(delta.X, -delta.Y) / radius);
            if (direction.X < 0) Held |= CoopInput.Left;
            if (direction.X > 0) Held |= CoopInput.Right;
            if (direction.Y < 0) Held |= CoopInput.Up;
            if (direction.Y > 0) Held |= CoopInput.Down;
        }
        return Held;
    }
}
