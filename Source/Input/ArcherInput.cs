using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

using Tower.Simulation;

namespace Tower.Input;

internal readonly record struct ArcherInput(Vector2 Direction, bool Jump, bool Shoot, bool Dodge,
    bool ShootAlt = false, bool DodgeAlt = false)
{
    public bool Down => Direction.Y > 0;

    public static ArcherInput Read(HostInput input)
    {
        if (!input.IsActive)
            return default;
        var pad = input.GamePad;
        if (pad.IsConnected)
        {
            var direction = new Vector2(
                Axis(pad.DPad.Right == ButtonState.Pressed, pad.DPad.Left == ButtonState.Pressed),
                Axis(pad.DPad.Down == ButtonState.Pressed, pad.DPad.Up == ButtonState.Pressed));
            if (direction == Vector2.Zero)
                direction = Stick(pad.ThumbSticks.Left);
            return new(direction, pad.IsButtonDown(Buttons.A), pad.IsButtonDown(Buttons.X),
                pad.IsButtonDown(Buttons.B) || pad.IsButtonDown(Buttons.LeftShoulder) || pad.Triggers.Left > .5f,
                pad.IsButtonDown(Buttons.Y), pad.IsButtonDown(Buttons.RightShoulder) || pad.Triggers.Right > .5f);
        }

        bool held(Keys key) => input.Keyboard.IsKeyDown(key);
        var arrows = new Vector2(Axis(held(Keys.Right), held(Keys.Left)),
            Axis(held(Keys.Down), held(Keys.Up)));
        return new(arrows, held(Keys.C), held(Keys.X), held(Keys.Tab),
            held(Keys.Z), held(Keys.LeftShift) || held(Keys.RightShift));
    }

    private static int Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);

    private static Vector2 Stick(Vector2 stick)
    {
        if (stick.LengthSquared() < .35f * .35f)
            return Vector2.Zero;
        float sector = MathF.Round(MathF.Atan2(-stick.Y, stick.X) / MathHelper.PiOver4);
        return new(MathF.Round(MathF.Cos(sector * MathHelper.PiOver4)),
            MathF.Round(MathF.Sin(sector * MathHelper.PiOver4)));
    }

    public CoopInput ToSimulationInput()
    {
        CoopInput input = 0;
        if (Direction.X < 0) input |= CoopInput.Left;
        if (Direction.X > 0) input |= CoopInput.Right;
        if (Direction.Y < 0) input |= CoopInput.Up;
        if (Direction.Y > 0) input |= CoopInput.Down;
        if (Jump) input |= CoopInput.Jump;
        if (Shoot) input |= CoopInput.Shoot;
        if (Dodge) input |= CoopInput.Dodge;
        if (DodgeAlt) input |= CoopInput.DodgeAlt;
        if (ShootAlt) input |= CoopInput.ShootAlt;
        return input;
    }
}
