using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Input;
using Tower.Presentation;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private static readonly string[] ProfileActions = ["Test", "Defaults", "Assign", "Apply", "Back"];

    private static Rectangle Cell(int r, int c) => r switch
    {
        0 => new(32 + c * 406, 58, 394, 34),
        9 => new(32 + c * 162, 386, 152, 36),
        _ => new(32 + c * 406, 68 + r * 34, 394, 30)
    };
    private static Rectangle PauseCell(int i) => new(270, 146 + i * 47, 324, 40);
    private static Rectangle DialogCell(int c) => new(225 + c * 216, 280, 198, 40);

    private void ControlButton(Rectangle rect, string label, bool selected, bool lit = false)
    {
        var face = selected ? PixelUiTheme.Primary : lit ? new Color(49, 84, 81) : new Color(61, 54, 86);
        glass.Box(rect.X, rect.Y, rect.Width, rect.Height, face);
        if (selected)
        {
            glass.Box(rect.Left, rect.Bottom - 2, rect.Width, 2, Mint);
            glass.Text(">", rect.Left + 13, rect.Center.Y, Mint, small: true);
        }
        glass.Text(label, rect.Center.X, rect.Center.Y, selected ? Ink : Muted, small: true);
    }

    private void DrawBindings()
    {
        glass.Box(0, 0, CanvasWidth, Height, CrownCanvas.Dark);
        glass.Text("CONTROLS", 112, 28, stageCream);
        if (HasParty) glass.Text($"Assigned   {LocalControls.Label(Devices.Device(editSeat))}", 432, 27, Mint, small: true);
        glass.Text(dirty ? "Unsaved changes" : "Gameplay bindings", 722, 27, dirty ? Amber : Muted, small: true);
        glass.Box(32, 47, 800, 2, ToolLine);
        bool selected(int r, int c) => panel == Panel.Bindings && r == row && c == column;
        string source = LocalControls.Label(editDevice) + (Devices.Connected(editDevice) ? "" : "  offline");
        ControlButton(Cell(0, 0), $"<   Local player {editSeat + 1}   >", selected(0, 0));
        ControlButton(Cell(0, 1), $"<   {source}   >", selected(0, 1));
        var current = Draft.Read(Devices.KeysNow, Devices.Pad(editDevice), KeyboardProfile, true);
        for (int i = 0; i < BindingNames.Length; i++)
        {
            int r = 1 + i % 7, c = i / 7;
            var area = Cell(r, c);
            int code = Draft.Codes[i];
            bool held = (current & ControlProfile.Actions[i]) != 0;
            ControlButton(area, "", selected(r, c), held);
            glass.Text(BindingNames[i], area.Left + 114, area.Center.Y, Ink, small: true);
            glass.Box(area.Left + 219, area.Top + 3, 166, 24, CrownCanvas.Dark);
            glass.Text(ControlProfile.Name(code, KeyboardProfile), area.Left + 302, area.Center.Y, held ? Amber : Mint, small: true);
        }
        if (!KeyboardProfile)
        {
            ControlButton(Cell(8, 0), $"<   Stick dead zone    {Draft.DeadZone}%   >", selected(8, 0));
            ControlButton(Cell(8, 1), $"<   Trigger threshold    {Draft.Trigger}%   >", selected(8, 1));
        }
        else glass.Text("Esc, Enter, Backspace and F1-F12 are reserved.", 432, 355, Muted, small: true);
        for (int i = 0; i < ProfileActions.Length; i++)
            ControlButton(Cell(9, i), ProfileActions[i], selected(9, i));
        bool pad = Devices.UsingPad;
        string confirm = pad ? "A" : "Enter", back = pad ? "B" : "Esc";
        string hint = row is 0 or 8 ? $"Left / Right   Adjust      {(pad ? "Y" : "Tab")}   Switch column      {back}   Back" :
            row == 9 ? $"Left / Right   Select      {confirm}   Confirm      {back}   Back" :
            BindingIndex == (int)Binding.Give ? $"{confirm}   Change      Hold near a downed ally to give one spare" :
            ControlProfile.Optional(BindingIndex) ? $"{confirm}   Change      {(pad ? "X" : "Del")}   Clear extra dodge      {back}   Back" :
            $"{confirm}   Change      {back}   Back";
        glass.Text(notice ?? hint, 432, 450, notice == null ? Mint : Amber, small: true);
    }

    internal void DrawDeviceHints(SpriteBatch batch, Rectangle bounds)
    {
        if (ControlMenuOpen || ShowingResults || (!HasParty && !TrainingDock)) return;
        glass.Bind(batch, bounds);
        int y = 425;
        if (RecoveringOnline)
        {
            glass.Text($"P{Devices.Missing + 1} disconnected   /   Press Enter or A on a free device", 432, y, Amber, small: true, outline: true);
            y -= 22;
        }
        for (int seat = 0; seat < CoopWorld.PlayerCapacity; seat++)
        {
            var held = Devices.Suspended(seat);
            if (held == 0 || Devices.Device(seat) < 0) continue;
            var key = Devices.Prompt(seat, (held & CoopInput.Shoot) != 0 ? Binding.Fire : Binding.Alternate);
            glass.Text($"P{seat + 1}   Press {key} again to resume aiming", 432, y, Mint, small: true, outline: true);
            y -= 22;
        }
    }

    private string TestActions()
    {
        string result = "";
        for (int i = 0; i < BindingNames.Length; i++)
        {
            if ((testInput & ControlProfile.Actions[i]) == 0) continue;
            if (result.Length > 0) result += "   /   ";
            result += BindingNames[i];
        }
        return Safe(result, 65);
    }

    public void DrawControlMenu(SpriteBatch batch, Rectangle bounds, Texture2D test)
    {
        glass.Bind(batch, bounds);
        if (panel == Panel.Test)
        {
            glass.Box(0, 0, CanvasWidth, Height, CrownCanvas.Dark);
            glass.Text("TEST CONTROLS", 432, 40, stageGold);
            glass.Image(test, test.Bounds, 432, 190, Color.White);
            glass.Text($"P{editSeat + 1}   /   {LocalControls.Label(editDevice)}", 432, 332, Mint, small: true);
            var pad = Devices.Pad(editDevice);
            string input = !testReady ? "Release controls to begin" :
                testInput == 0 ? "Move, jump, aim or dodge" :
                TestActions();
            glass.Text(input, 432, 361, Ink, small: true);
            if (!KeyboardProfile)
                glass.Text($"Stick   {pad.ThumbSticks.Left.X:0.00}   {pad.ThumbSticks.Left.Y:0.00}      LT   {pad.Triggers.Left:0.00}      RT   {pad.Triggers.Right:0.00}",
                    432, 394, Muted, small: true);
            glass.Text("Esc / Start   Return to controls", 432, 444, Mint, small: true);
            return;
        }
        if (drafts != null) DrawBindings();
        if (panel == Panel.Bindings) return;
        glass.Box(0, 0, CanvasWidth, Height, CrownCanvas.Dark * .8f);
        if (panel == Panel.Pause)
        {
            glass.Text(Missing ? "CONTROLLER LOST" : Online ? "MATCH MENU" : "PAUSED", 432, 76, stageCream, 2);
            glass.Text(Missing ? $"Local player {Devices.Missing + 1} needs a device" :
                Online ? "Online play continues" : InTutorial ? "Tutorial" : "Local play", 432, 114, Mint, small: true);
            var choices = PauseChoices;
            for (int i = 0; i < choices.Length; i++) ControlButton(PauseCell(i), choices[i], menuRow == i);
            int seat = pauseSeat;
            if (!Missing)
            {
                string Key(Binding action) => Devices.Prompt(seat, action);
                glass.Text($"P{seat + 1}   {LocalControls.Label(Devices.Device(seat))}      Jump  {Key(Binding.Jump)}      Aim  {Key(Binding.Fire)} / {Key(Binding.Alternate)}      Dodge  {Key(Binding.Dodge)} / {Key(Binding.Cancel)}",
                    432, 406, Mint, small: true);
            }
            glass.Text(Online ? "Online play continues    /    B or Esc to go back" :
                "Enter / A   Select       Esc / B   Back", 432, 444, Muted, small: true);
            return;
        }

        glass.Box(85, 130, 694, 220, CrownCanvas.Dark);
        glass.Box(85, 130, 694, 3, Mint);
        string title = panel switch
        {
            Panel.Assign => $"ASSIGN PLAYER {editSeat + 1}",
            Panel.Capture => BindingNames[BindingIndex].ToUpperInvariant(),
            Panel.Swap => "SWAP BUTTONS?",
            Panel.Switch => "SWAP DEVICES?",
            Panel.Discard => "DISCARD CHANGES?",
            Panel.Reset => "RESTORE DEFAULTS?",
            Panel.Restart => InTutorial ? "RESTART LESSON?" : "RESTART MATCH?",
            Panel.Levels => "CHOOSE LEVEL?",
            _ => InTutorial ? "LEAVE LESSON?" : "LEAVE MATCH?"
        };
        glass.Text(title, 432, 177, stageCream);
        string Name(int code) => ControlProfile.Name(code, KeyboardProfile);
        string message = panel switch
        {
            Panel.Capture => KeyboardProfile ? "Press a key" : $"Press a button on {LocalControls.Label(editDevice)}",
            Panel.Assign => "Press Enter on keyboard or A on the controller",
            Panel.Switch => $"Switch devices for local players {editSeat + 1} and {conflict + 1}?",
            Panel.Swap => $"{BindingNames[BindingIndex]}  {Name(Draft.Codes[BindingIndex])} > {Name(pendingCode)}      {BindingNames[conflict]}  {Name(pendingCode)} > {Name(Draft.Codes[BindingIndex])}",
            Panel.Reset => $"P{editSeat + 1}   /   {LocalControls.Label(editDevice)}",
            Panel.Discard => "Keep the last saved bindings?",
            _ => "Current progress will be lost."
        };
        glass.Text(notice ?? message, 432, 228, notice == null ? Ink : Amber, small: true);
        if (panel is Panel.Assign or Panel.Capture)
            glass.Text(panel == Panel.Assign && drafts == null && LevelScreenActive ?
                "Esc / B   Leave selection" : "Esc / Back   Cancel", 432, 300, Mint, small: true);
        else
        {
            ControlButton(DialogCell(0), "Cancel", menuRow == 0);
            ControlButton(DialogCell(1), "Confirm", menuRow == 1);
        }
    }
}
