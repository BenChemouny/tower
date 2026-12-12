using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.Input;

internal static class ArcherInput
{
    private const float TriggerThreshold = .1f;

    public static CoopInput Read(HostInput input)
    {
        if (!input.IsActive)
            return 0;

        bool Held(Keys key) => input.Keyboard.IsKeyDown(key);
        var direction = new Vector2(Axis(Held(Keys.Right), Held(Keys.Left)), Axis(Held(Keys.Down), Held(Keys.Up)));
        CoopInput buttons = 0;
        if (Held(Keys.C)) buttons |= Jump;
        if (Held(Keys.X)) buttons |= Shoot;
        if (Held(Keys.Z)) buttons |= ShootAlt;
        if (Held(Keys.Tab)) buttons |= Dodge;
        if (Held(Keys.LeftShift)) buttons |= DodgeAlt;
        if (Held(Keys.RightShift)) buttons |= DodgeRightShift;

        var pad = input.GamePad;
        if (pad.IsConnected)
        {
            var stick = new Vector2(
                Axis(pad.DPad.Right == ButtonState.Pressed, pad.DPad.Left == ButtonState.Pressed),
                Axis(pad.DPad.Down == ButtonState.Pressed, pad.DPad.Up == ButtonState.Pressed));
            if (stick == Vector2.Zero)
                stick = Stick(pad.ThumbSticks.Left);
            if (stick != Vector2.Zero)
                direction = stick;
            if (pad.IsButtonDown(Buttons.A)) buttons |= Jump;
            if (pad.IsButtonDown(Buttons.X)) buttons |= Shoot;
            if (pad.IsButtonDown(Buttons.Y)) buttons |= ShootAlt;
            if (pad.IsButtonDown(Buttons.LeftShoulder)) buttons |= Dodge;
            if (pad.IsButtonDown(Buttons.RightShoulder)) buttons |= DodgeAlt;
            if (pad.IsButtonDown(Buttons.B)) buttons |= DodgeFace;
            if (pad.Triggers.Left > TriggerThreshold) buttons |= DodgeLeftTrigger;
            if (pad.Triggers.Right > TriggerThreshold) buttons |= DodgeRightTrigger;
        }

        if (direction.X < 0) buttons |= Left;
        if (direction.X > 0) buttons |= Right;
        if (direction.Y < 0) buttons |= Up;
        if (direction.Y > 0) buttons |= Down;
        return buttons | input.Touch;
    }

    private static int Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);

    internal static Vector2 Stick(Vector2 stick)
    {
        if (stick.LengthSquared() < .35f * .35f)
            return Vector2.Zero;
        float sector = MathF.Round(MathF.Atan2(-stick.Y, stick.X) / MathHelper.PiOver4);
        return new(MathF.Round(MathF.Cos(sector * MathHelper.PiOver4)),
            MathF.Round(MathF.Sin(sector * MathHelper.PiOver4)));
    }
}
