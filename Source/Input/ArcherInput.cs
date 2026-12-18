using System;
using Microsoft.Xna.Framework;
using Tower.Simulation;

namespace Tower.Input;

internal static class ArcherInput
{
    internal static CoopInput Direction(Vector2 v) =>
        (v.X < 0 ? CoopInput.Left : v.X > 0 ? CoopInput.Right : 0) |
        (v.Y < 0 ? CoopInput.Up : v.Y > 0 ? CoopInput.Down : 0);

    internal static Vector2 Stick(Vector2 stick, float deadZone = .35f)
    {
        if (stick.LengthSquared() < deadZone * deadZone)
            return Vector2.Zero;
        float sector = MathF.Round(MathF.Atan2(-stick.Y, stick.X) / MathHelper.PiOver4);
        return new(MathF.Round(MathF.Cos(sector * MathHelper.PiOver4)),
            MathF.Round(MathF.Sin(sector * MathHelper.PiOver4)));
    }
}
