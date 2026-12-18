using System;
using System.IO;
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
        CheckControlProfiles();
        var keyboardProfile = ControlProfile.Defaults(true);
        var padProfile = ControlProfile.Defaults(false);
        CoopInput Read(HostInput input, bool canGive = false)
        {
            if (!input.IsActive) return 0;
            return keyboardProfile.Read(input.Keyboard, default, true, canGive) |
                padProfile.Read(default, input.GamePad, false, canGive);
        }
        var held = new KeyboardState(Keys.Right, Keys.Up, Keys.C, Keys.X, Keys.Z, Keys.Tab, Keys.RightShift);
        var keyboard = new HostInput(held, default, default, true);
        var expected = CoopInput.Right | CoopInput.Up | CoopInput.Jump | CoopInput.Shoot | CoopInput.ShootAlt |
            CoopInput.Dodge | CoopInput.DodgeRightShift;
        if (Read(keyboard) != expected || !keyboard.Pressed(Keys.C) ||
            (keyboard with { PreviousKeyboard = held }).Pressed(Keys.C))
            throw new InvalidOperationException("Keyboard mapping or press edges changed.");
        var give = keyboard with { Keyboard = new KeyboardState(Keys.V) };
        var stick = keyboard with { Keyboard = default, GamePad = new GamePadState(
            Vector2.Zero, Vector2.Zero, 0f, 0f, Buttons.RightStick) };
        if (Read(give, true) != CoopWorld.Give || Read(stick, true) != CoopWorld.Give ||
            Read(give) != 0 || Read(stick) != 0)
            throw new InvalidOperationException("Gift controls must be confined to PvE runs.");
        var inactive = keyboard with { IsActive = false };
        if (Read(inactive) != default || inactive.Pressed(Keys.C))
            throw new InvalidOperationException("An inactive window accepted gameplay input.");

        var pad = new GamePadState(new Vector2(-.8f, .8f), Vector2.Zero, .2f, .2f,
            Buttons.A | Buttons.X | Buttons.Y | Buttons.B);
        var controller = new HostInput(default, default, pad, true);
        expected = CoopInput.Left | CoopInput.Up | CoopInput.Jump | CoopInput.Shoot | CoopInput.ShootAlt |
            CoopInput.DodgeLeftTrigger | CoopInput.DodgeRightTrigger | CoopInput.DodgeFace;
        if (Read(controller) != expected)
            throw new InvalidOperationException("Controller stick, triggers, or face button mapping changed.");
        pad = new GamePadState(new Vector2(.1f, .1f), Vector2.Zero, .05f, .05f, Buttons.None);
        if (Read(controller with { GamePad = pad }) != default ||
            Read(keyboard with { GamePad = pad }) != Read(keyboard))
            throw new InvalidOperationException("Low trigger noise or a connected idle pad hid keyboard input.");
        pad = new GamePadState(new Vector2(-1, 0), Vector2.Zero, 0f, 0f,
            Buttons.DPadRight | Buttons.LeftShoulder | Buttons.RightShoulder);
        expected = CoopInput.Right | CoopInput.Dodge | CoopInput.DodgeAlt;
        if (Read(controller with { GamePad = pad }) != expected)
            throw new InvalidOperationException("D-pad priority or shoulder mapping changed.");
        var world = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: LevelFiles.LoadMovementLab());
        var first = new GamePadState(Vector2.Zero, Vector2.Zero, 0, 0, Buttons.DPadRight | Buttons.LeftShoulder);
        var second = new GamePadState(Vector2.Zero, Vector2.Zero, .2f, 0, Buttons.DPadRight | Buttons.LeftShoulder);
        world.Step(Read(controller with { GamePad = first }), 0);
        world.Step(Read(controller with { GamePad = second }), 0);
        if (world.SoloMovement != MovementAction.TapCancel || (world.Actors[0].Pressed & (int)CoopInput.DodgeLeftTrigger) == 0)
            throw new InvalidOperationException("A trigger tap was swallowed by an already held shoulder button.");
        Console.WriteLine("Keyboard fallback, focus, and independent controller dodge edges passed.");
    }

    private static void CheckControlProfiles()
    {
        static GamePadState Pad(Buttons buttons = Buttons.None) => new(Vector2.Zero, Vector2.Zero, 0, 0, buttons);
        string directory = Directory.CreateTempSubdirectory("tower-controls-").FullName;
        string path = Path.Combine(directory, "controls.json");
        try
        {
            var profiles = new ControlProfiles(path);
            var draft = profiles.Edit();
            if (!draft[0].Bind((int)Binding.Jump, (int)Keys.R, true) ||
                !draft[3].Bind((int)Binding.Fire, (int)Buttons.A, false) ||
                draft[3].Codes[(int)Binding.Jump] != (int)Buttons.X ||
                draft[3].Bind((int)Binding.Jump, 0, false) ||
                draft[3].Bind((int)Binding.Jump, (int)Buttons.Start, false) ||
                draft[0].Bind((int)Binding.Fire, (int)Keys.Escape, true) ||
                !draft[3].Bind((int)Binding.Face, 0, false) ||
                profiles.Get(0, true).Codes[(int)Binding.Jump] != (int)Keys.C)
                throw new InvalidOperationException("Control capture, conflict swap or draft isolation failed.");
            draft[3].DeadZone = 65;
            draft[3].Trigger = 55;
            if (!profiles.Save(draft))
                throw new InvalidOperationException(profiles.Error);
            var controls = new LocalControls(new ControlProfiles(path));
            var pads = new[] { Pad(), Pad(), Pad(), Pad() };
            void Sample(params Keys[] keys) => controls.Sample(new KeyboardState(keys), true, pads);
            Sample(Keys.Enter);
            controls.BeginParty();
            pads[0] = Pad(Buttons.A);
            Sample();
            if (controls.Device(0) != 0 || !controls.Assign(1, 1) || controls.Assign(2, 1) ||
                controls.Read(1, false) != 0 || controls.Prompt(1, Binding.Fire) != "A" ||
                controls.Prompt(0, Binding.Jump) != "R" || !controls.Bound(Keys.R))
                throw new InvalidOperationException("Mixed device join, held Confirm or persistent prompts failed.");
            pads[0] = new GamePadState(new Vector2(.5f, 0), Vector2.Zero, .5f, .5f, Buttons.B);
            Sample(Keys.R);
            if (controls.Read(0, false) != CoopInput.Jump || controls.Read(1, false) != 0)
                throw new InvalidOperationException("Player profiles, optional bindings or saved thresholds leaked.");
            pads[0] = Pad(Buttons.A | Buttons.Y);
            Sample();
            var both = CoopInput.Shoot | CoopInput.ShootAlt;
            if (controls.Read(1, false) != both || controls.Read(0, false) != 0)
                throw new InvalidOperationException("Simultaneous aim bindings were not independent.");
            var guard = new CoopWorld(GameplayConfiguration.Current, solo: true,
                arena: LevelFiles.LoadMovementLab(), peltastMask: 1);
            guard.Step(controls.Read(1, false), 0);
            pads[0] = default;
            Sample();
            if (controls.Missing != 1 || controls.Read(1, false) != both || !controls.Assign(1, 4) ||
                controls.Read(1, false) != both || controls.Missing != -1)
                throw new InvalidOperationException("Losing or replacing a pad released a held shot.");
            guard.Step(controls.Read(1, false), 0);
            if (guard.Stats.Shots != 0 || guard.Actors[0].Aiming != (int)both)
                throw new InvalidOperationException("Reassigning a controller threw a spear.");
            pads[3] = Pad(Buttons.A | Buttons.Y);
            Sample();
            if (controls.Read(1, false) != both || controls.Suspended(1) != 0)
                throw new InvalidOperationException("Could not regain aim after recovery.");
            pads[3] = Pad(Buttons.Y);
            Sample();
            guard.Step(controls.Read(1, false), 0);
            if (controls.Read(1, false) != CoopInput.ShootAlt || guard.Stats.Shots != 1 ||
                guard.Actors[0].Aiming != (int)CoopInput.ShootAlt)
                throw new InvalidOperationException("Releasing one aim button did not throw while guarding.");
            pads[3] = Pad(Buttons.A);
            Sample();
            controls.BeginParty();
            if (controls.Device(0) != 4 || !controls.Assign(1, 0) || !controls.Assign(2, 3) ||
                !controls.Assign(3, 2) || controls.FirstFree >= 0 || controls.Read(0, false) != 0)
                throw new InvalidOperationException("Pad-first assignment or four-player capacity failed.");
            pads[3] = Pad(Buttons.A | Buttons.DPadRight);
            Sample(Keys.C);
            if (controls.Read(0, false) != CoopInput.Right || controls.Read(1, false) != CoopInput.Jump)
                throw new InvalidOperationException("Blocking a held confirm swallowed another player's input or movement.");
            pads[3] = Pad();
            Sample();
            pads[3] = Pad(Buttons.A);
            Sample();
            if (controls.Read(0, false) != CoopInput.Jump)
                throw new InvalidOperationException("Confirm stayed blocked after release.");
            if (!controls.Swap(0, 1) || controls.Device(0) != 0 || controls.Device(1) != 4 ||
                controls.Prompt(1, Binding.Fire) != "A" || controls.Read(1, false) != 0)
                throw new InvalidOperationException("Device swap lost a profile or leaked the confirmation into play.");
            draft[3].Codes[0] = draft[3].Codes[1];
            File.WriteAllBytes(path, System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(draft, ControlsJson.Default.ControlProfileArray));
            profiles = new ControlProfiles(path);
            if (profiles.Error == null || !profiles.Get(1, false).Valid(false) ||
                profiles.Get(0, true).Codes[(int)Binding.Jump] != (int)Keys.R)
                throw new InvalidOperationException("One invalid layout erased an unrelated binding.");
            File.WriteAllText(path, "{");
            profiles = new ControlProfiles(path);
            if (profiles.Error == null || !profiles.Get(0, true).Valid(true) || !profiles.Get(3, false).Valid(false))
                throw new InvalidOperationException("Damaged controls file did not restore safe defaults.");
            Console.WriteLine("Control profiles, simultaneous players, held confirm and reconnect passed.");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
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
