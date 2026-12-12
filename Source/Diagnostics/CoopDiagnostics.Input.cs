using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using Tower.Input;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Diagnostics;

internal static partial class CoopDiagnostics
{
    private static void CheckHostInput()
    {
        CheckTouchControls();
        var held = new KeyboardState(Keys.Right, Keys.Up, Keys.C, Keys.X, Keys.Z, Keys.Tab, Keys.RightShift);
        var keyboard = new HostInput(held, default, default, true);
        var expected = CoopInput.Right | CoopInput.Up | CoopInput.Jump | CoopInput.Shoot | CoopInput.ShootAlt |
            CoopInput.Dodge | CoopInput.DodgeRightShift;
        if (ArcherInput.Read(keyboard) != expected || !keyboard.Pressed(Keys.C) ||
            (keyboard with { PreviousKeyboard = held }).Pressed(Keys.C))
            throw new InvalidOperationException("Keyboard mapping or press edges changed.");
        var inactive = keyboard with { IsActive = false };
        if (ArcherInput.Read(inactive) != default || inactive.Pressed(Keys.C))
            throw new InvalidOperationException("An inactive window accepted gameplay input.");

        var pad = new GamePadState(new Vector2(-.8f, .8f), Vector2.Zero, .2f, .2f,
            Buttons.A | Buttons.X | Buttons.Y | Buttons.B);
        var controller = new HostInput(default, default, pad, true);
        expected = CoopInput.Left | CoopInput.Up | CoopInput.Jump | CoopInput.Shoot | CoopInput.ShootAlt |
            CoopInput.DodgeLeftTrigger | CoopInput.DodgeRightTrigger | CoopInput.DodgeFace;
        if (ArcherInput.Read(controller) != expected)
            throw new InvalidOperationException("Controller stick, triggers, or face button mapping changed.");
        pad = new GamePadState(new Vector2(.1f, .1f), Vector2.Zero, .05f, .05f, Buttons.None);
        if (ArcherInput.Read(controller with { GamePad = pad }) != default ||
            ArcherInput.Read(keyboard with { GamePad = pad }) != ArcherInput.Read(keyboard))
            throw new InvalidOperationException("Low trigger noise or a connected idle pad hid keyboard input.");
        pad = new GamePadState(new Vector2(-1, 0), Vector2.Zero, 0f, 0f,
            Buttons.DPadRight | Buttons.LeftShoulder | Buttons.RightShoulder);
        expected = CoopInput.Right | CoopInput.Dodge | CoopInput.DodgeAlt;
        if (ArcherInput.Read(controller with { GamePad = pad }) != expected)
            throw new InvalidOperationException("D-pad priority or shoulder mapping changed.");
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: LevelFiles.LoadMovementLab());
        var first = new GamePadState(Vector2.Zero, Vector2.Zero, 0, 0, Buttons.DPadRight | Buttons.LeftShoulder);
        var second = new GamePadState(Vector2.Zero, Vector2.Zero, .2f, 0, Buttons.DPadRight | Buttons.LeftShoulder);
        world.Step(ArcherInput.Read(controller with { GamePad = first }), 0);
        world.Step(ArcherInput.Read(controller with { GamePad = second }), 0);
        if (world.SoloMovement != MovementAction.TapCancel || (world.Actors[0].Pressed & (int)CoopInput.DodgeLeftTrigger) == 0)
            throw new InvalidOperationException("A trigger tap was swallowed by an already held shoulder button.");
        Console.WriteLine("Keyboard fallback, focus, and independent controller dodge edges passed.");
    }

    private static void CheckTouchControls()
    {
        const int width = 720, height = 360;
        var controls = new TouchControls();
        var origin = new Vector2(96, 252);
        var shoot = TouchControls.Bounds(2, width, height).Center.ToVector2();
        var jump = TouchControls.Bounds(0, width, height).Center.ToVector2();
        var dash = TouchControls.Bounds(1, width, height).Center.ToVector2();
        CoopInput Read(params TouchLocation[] points) => controls.Read(new TouchCollection(points), width, height);
        var press = TouchLocationState.Pressed;
        var move = TouchLocationState.Moved;
        if (Read(new(1, press, origin), new(2, press, shoot)) != CoopInput.Shoot || controls.Offset != Vector2.Zero)
            throw new InvalidOperationException("Touch anchor or shoot press changed.");
        if (Read(new(1, move, origin + new Vector2(60, -60)), new(2, move, dash), new(3, press, jump)) !=
            (CoopInput.Right | CoopInput.Up | CoopInput.Shoot | CoopInput.Jump) || controls.Offset.Length() > 28.01f)
            throw new InvalidOperationException("Diagonal touch movement, stick radius, or captured buttons changed.");
        if (Read(new(2, TouchLocationState.Released, dash), new(4, press, dash)) != CoopInput.Dodge ||
            controls.Offset != Vector2.Zero || Read() != 0)
            throw new InvalidOperationException("Touch controls retained a missing or released finger.");
        Console.WriteLine("Touch anchor, offset, simultaneous controls, and release passed.");
    }
}
