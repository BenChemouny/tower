using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Tower.Input;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private enum Panel { None, Pause, Bindings, Capture, Swap, Reset, Discard, Assign, Switch, Test, Restart, Levels, Leave }
    private Panel panel;
    private bool fromPause, dirty, captureReady, testReady;
    private int menuRow, column, row, editSeat, editDevice, pendingCode, conflict, pauseSeat;
    private string notice;
    private ControlProfile[] drafts;
    private ControlProfile Draft => drafts[editSeat * 2 + (editDevice == 0 ? 0 : 1)];
    private int BindingIndex => row - 1 + column * 7;
    private bool KeyboardProfile => editDevice == 0;
    private MouseState lastPointer;
    private Point pointer;
    private CoopWorld testRoom;
    private CoopInput testInput;
    private static readonly string[] BindingNames =
    [
        "Move left", "Move right", "Aim up", "Aim down", "Jump", "Aim / fire", "Alternate fire",
        "Dodge", "Second dodge", "Give respawn", "Dodge 3", "Dodge 4", "Dodge 5", "Dodge 6"
    ];

    internal bool ControlMenuOpen => panel != Panel.None;
    internal CoopWorld TestRoom => panel == Panel.Test ? testRoom : null;
    private bool HasParty => loadoutFlow.Party != null;
    private bool RecoveringOnline => Online && Missing && panel == Panel.None;
    private bool Online => loadoutFlow.Session.Playing;
    private bool Missing => HasParty && Devices.Missing >= 0;
    private bool CanChooseLevel => loadoutFlow.LocalParty is { Committed: true } && !Online;

    private void ChangePanel(Panel next)
    {
        panel = next;
        menuRow = 0;
        notice = null;
        lastPointer = Mouse.GetState();
        Devices.ConsumeHeld();
    }

    internal void CloseControlMenu()
    {
        testRoom = null;
        drafts = null;
        ChangePanel(Panel.None);
    }

    private void OpenPause(int seat)
    {
        for (int i = 0; i < CoopWorld.PlayerCapacity; i++) Devices.Suspend(i);
        pauseSeat = seat;
        ChangePanel(Panel.Pause);
    }

    private void OpenControls(int seat, bool paused = false)
    {
        fromPause = paused;
        editSeat = seat;
        editDevice = (HasParty || InTutorial) && Devices.Device(seat) >= 0 ? Devices.Device(seat) : Devices.LastDevice;
        drafts = Devices.Profiles.Edit();
        dirty = false;
        row = column = 0;
        ChangePanel(Panel.Bindings);
        notice = Devices.Profiles.Error;
    }

    private void EndEdit()
    {
        drafts = null;
        ChangePanel(fromPause ? Panel.Pause : Panel.None);
    }

    private void SelectSeat(int delta)
    {
        do editSeat = (editSeat + delta + 4) % 4;
        while (HasParty && Devices.Device(editSeat) == -1 && editSeat != 0);
        if (HasParty && Devices.Device(editSeat) >= 0) editDevice = Devices.Device(editSeat);
    }

    private void SelectDevice(int delta)
    {
        // Pad profiles are editable even without a controller connected.
        do editDevice = (editDevice + delta + 5) % 5;
        while (editDevice > 0 && !Devices.Connected(editDevice) &&
            (editDevice != 1 || Devices.Connected(2) || Devices.Connected(3) || Devices.Connected(4)));
    }

    private void EditValue(int delta)
    {
        notice = null;
        if (row == 0)
        {
            if (column == 0) SelectSeat(delta);
            else SelectDevice(delta);
        }
        else if (row == 8 && !KeyboardProfile)
        {
            if (column == 0) Draft.DeadZone = Math.Clamp(Draft.DeadZone + 5 * delta, 5, 80);
            else Draft.Trigger = Math.Clamp(Draft.Trigger + 5 * delta, 5, 90);
            dirty = true;
        }
    }

    private void ApplyBinding(int code)
    {
        ChangePanel(Panel.Bindings);
        if (Draft.Bind(BindingIndex, code, KeyboardProfile)) dirty = true;
        else notice = "This would leave a required action empty.";
    }

    private void Capture()
    {
        if (Devices.Key(Keys.Escape) || Devices.Key(Keys.Back) || Devices.Press(Devices.LastDevice, Buttons.Back) ||
            KeyboardProfile && Devices.Press(Devices.LastDevice, Buttons.B))
        {
            ChangePanel(Panel.Bindings);
            return;
        }
        int code = 0;
        if (KeyboardProfile)
        {
            foreach (Keys key in Devices.KeysNow.GetPressedKeys())
                if (ControlProfile.Allowed(key)) { code = (int)key; break; }
        }
        else
        {
            var pad = Devices.Pad(editDevice);
            foreach (Buttons button in ControlProfile.PadButtons)
                if (Draft.Held(pad, button)) { code = (int)button; break; }
        }
        if (code == 0) { captureReady = true; return; }
        if (!captureReady) return;
        pendingCode = code;
        conflict = Array.IndexOf(Draft.Codes, code);
        if (conflict < 0 || conflict == BindingIndex) ApplyBinding(code);
        else if (Draft.Codes[BindingIndex] == 0 && !ControlProfile.Optional(conflict))
        {
            ChangePanel(Panel.Bindings);
            notice = $"{BindingNames[conflict]} needs a button. Rebind it first.";
        }
        else ChangePanel(Panel.Swap);
    }

    private void ActivateBinding()
    {
        if (row == 0 || row == 8) { EditValue(1); return; }
        if (row <= 7)
        {
            if (!Devices.Connected(editDevice)) { notice = "Connect a controller to bind it."; return; }
            captureReady = false;
            ChangePanel(Panel.Capture);
            return;
        }
        switch (column)
        {
            case 0:
                if (!Devices.Connected(editDevice)) { notice = "Connect a controller to test it."; return; }
                testRoom = new CoopWorld(GameplayConfiguration.Current, solo: true, arena: LevelFiles.LoadMovementLab());
                testInput = 0;
                testReady = false;
                ChangePanel(Panel.Test);
                break;
            case 1: ChangePanel(Panel.Reset); break;
            case 2:
                if (!HasParty) { notice = "Assign devices in Character Selection or Pause."; return; }
                ChangePanel(Panel.Assign);
                break;
            case 3:
                if (Devices.Profiles.Save(drafts)) EndEdit();
                else notice = Devices.Profiles.Error ?? "Check required controls.";
                break;
            case 4: BackFromBindings(); break;
        }
    }

    private void BackFromBindings()
    {
        if (dirty) ChangePanel(Panel.Discard);
        else EndEdit();
    }

    private void UpdateBindings(bool accept, bool back, int dx, int dy, bool click)
    {
        if (back) { BackFromBindings(); return; }
        if (dy != 0)
        {
            row = (row + dy + 10) % 10;
            if (row == 8 && KeyboardProfile) row += dy;
            column = Math.Min(column, 1);
            notice = null;
        }
        if (row == 9) column = (column + dx + 5) % 5;
        else if (row == 8 || row == 0)
        {
            if (dx != 0) EditValue(dx);
            if (Devices.Key(Keys.Tab) || Devices.Press(Devices.LastDevice, Buttons.Y)) column ^= 1;
        }
        else if (dx != 0) column ^= 1;

        if (click)
        {
            for (int r = 0; r <= 9; r++)
            for (int c = 0; c < (r == 9 ? 5 : 2); c++)
                if (Cell(r, c).Contains(pointer) && (r != 8 || !KeyboardProfile))
                {
                    row = r;
                    column = c;
                    if (row is 0 or 8) EditValue(pointer.X < Cell(r, c).Center.X ? -1 : 1);
                    else ActivateBinding();
                    return;
                }
        }
        if (row is >= 1 and <= 7 && (Devices.Key(Keys.Delete) || Devices.Press(Devices.LastDevice, Buttons.X)))
        {
            if (ControlProfile.Optional(BindingIndex)) ApplyBinding(0);
            else notice = "Required action. Choose another button.";
        }
        else if (accept) ActivateBinding();
    }

    private static readonly string[] TutorialChoices = ["Resume", "Controls", "Restart lesson", "Leave lesson"];
    private static readonly string[] RecoveryChoices = ["Reconnect", "Controls", "Leave match"];
    private static readonly string[] LocalChoices = ["Resume", "Controls", "Restart", "Choose level", "Main menu"];
    private static readonly string[] OnlineChoices = ["Resume", "Controls", "Leave match"];
    private string[] PauseChoices => InTutorial ? TutorialChoices : Missing ? RecoveryChoices : CanChooseLevel ? LocalChoices : OnlineChoices;

    private void PauseAction()
    {
        if (menuRow == 0)
        {
            if (!Missing) CloseControlMenu();
            else { editSeat = Devices.Missing; ChangePanel(Panel.Assign); }
        }
        else if (menuRow == 1) OpenControls(pauseSeat, true);
        else if (InTutorial) ChangePanel(menuRow == 2 ? Panel.Restart : Panel.Leave);
        else ChangePanel(Missing || !CanChooseLevel || menuRow == 4 ? Panel.Leave : menuRow == 2 ? Panel.Restart : Panel.Levels);
    }

    private void ConfirmAction()
    {
        switch (panel)
        {
            case Panel.Swap: ApplyBinding(pendingCode); break;
            case Panel.Switch:
                if (Devices.Swap(editSeat, conflict)) FinishAssignment();
                else ChangePanel(Panel.Assign);
                break;
            case Panel.Discard: EndEdit(); break;
            case Panel.Reset:
                drafts[editSeat * 2 + (KeyboardProfile ? 0 : 1)] = ControlProfile.Defaults(KeyboardProfile);
                dirty = true;
                ChangePanel(Panel.Bindings);
                break;
            case Panel.Restart: Devices.ClearFire(); loadoutFlow.Session.ResetPractice(); CloseControlMenu(); break;
            case Panel.Levels: ContinueParty(loadoutFlow, null); CloseControlMenu(); break;
            case Panel.Leave:
                if (InTutorial) LeaveTraining();
                else loadoutFlow.ExitArena();
                CloseControlMenu();
                break;
        }
    }

    private void FinishAssignment()
    {
        if (drafts != null) editDevice = Devices.Device(editSeat);
        ChangePanel(drafts != null ? Panel.Bindings : LevelScreenActive ? Panel.None : Panel.Pause);
    }

    // A modal owns all local input. Online callers must still service the peer clock.
    internal bool HandleControls(bool active, Rectangle bounds)
    {
        if (!active) return ControlMenuOpen;
        int device = Devices.LastDevice;
        bool Press(Buttons b) => Devices.Press(device, b);
        bool Key(Keys k) => Devices.Key(k);
        bool accept = Key(Keys.Enter) || Press(Buttons.A);
        bool back = Key(Keys.Escape) || Key(Keys.Back) || Press(Buttons.B) || Press(Buttons.Back);
        bool play = !LevelScreenActive && (InTutorial || HasParty && (loadoutFlow.Session.InPractice || Online));
        if (ControlMenuOpen && (drafts == null || fromPause) && !play && !(panel == Panel.Assign && HasParty))
        {
            CloseControlMenu();
            return true;
        }
        if (!ControlMenuOpen)
        {
            if (InTutorial && LessonComplete && accept)
            {
                ContinueTutorial();
                return true;
            }
            if (Missing && (play || ShowingLoadout || PartyPickerVisible))
            {
                if (play && Online && !ShowingResults)
                {
                    // Connected players on this machine keep playing during recovery.
                    if (Key(Keys.Escape) || Press(Buttons.Start)) OpenPause(Devices.Missing);
                    else if (accept) Devices.Assign(Devices.Missing, Key(Keys.Enter) ? 0 : device);
                    return ControlMenuOpen;
                }
                if (play) OpenPause(Devices.Missing);
                else
                {
                    editSeat = Devices.Missing;
                    ChangePanel(Panel.Assign);
                }
                return true;
            }
            if (ShowingLoadout && (Key(Keys.F8) || Press(Buttons.Y)))
            {
                OpenControls(Math.Max(0, Devices.Seat(device)));
                return true;
            }
            if (!play || ShowingResults || loadoutFlow.Session.World?.RunEnded != false) return false;
            int source = Devices.PauseDevice();
            if (source < 0 && !Key(Keys.F1)) return false;
            OpenPause(Math.Max(0, Devices.Seat(source)));
            return true;
        }

        var mouse = Mouse.GetState();
        pointer = new Point((mouse.X - bounds.X) * CanvasWidth / Math.Max(1, bounds.Width),
            (mouse.Y - bounds.Y) * Height / Math.Max(1, bounds.Height));
        bool click = mouse.LeftButton == ButtonState.Pressed && lastPointer.LeftButton == ButtonState.Released;
        lastPointer = mouse;
        int dx = Key(Keys.Left) || Press(Buttons.DPadLeft) || Press(Buttons.LeftThumbstickLeft) ? -1 :
            Key(Keys.Right) || Press(Buttons.DPadRight) || Press(Buttons.LeftThumbstickRight) ? 1 : 0;
        int dy = Key(Keys.Up) || Press(Buttons.DPadUp) || Press(Buttons.LeftThumbstickUp) ? -1 :
            Key(Keys.Down) || Press(Buttons.DPadDown) || Press(Buttons.LeftThumbstickDown) ? 1 : 0;

        if (panel == Panel.Assign)
        {
            if (back || click)
            {
                if (drafts == null && !play)
                {
                    if (editSeat == 0 || party.Prepared) loadoutFlow.ReturnToMenu();
                    else { party.DisconnectPad(editSeat); Devices.Release(editSeat); }
                    CloseControlMenu();
                }
                else FinishAssignment();
            }
            else if (accept)
            {
                int source = Key(Keys.Enter) ? 0 : device;
                if (Devices.Assign(editSeat, source)) FinishAssignment();
                else if (drafts != null && Devices.Device(editSeat) >= 0 && Devices.Seat(source) >= 0)
                {
                    conflict = Devices.Seat(source);
                    ChangePanel(Panel.Switch);
                }
                else notice = "Device already in use.";
            }
        }
        else if (panel == Panel.Test)
        {
            if (Key(Keys.Escape) || Press(Buttons.Start) || Press(Buttons.Back) || click)
            {
                testRoom = null;
                ChangePanel(Panel.Bindings);
            }
            else
            {
                testInput = Draft.Read(Devices.KeysNow, Devices.Pad(editDevice), KeyboardProfile, true);
                if (testInput == 0) testReady = true;
                if (testReady) testRoom.Step(testInput & ~CoopWorld.Give, 0);
            }
        }
        else if (panel == Panel.Capture)
        {
            if (click || Press(Buttons.Start)) ChangePanel(Panel.Bindings);
            else Capture();
        }
        else if (panel == Panel.Bindings) UpdateBindings(accept, back, dx, dy, click);
        else if (panel == Panel.Pause)
        {
            int n = PauseChoices.Length;
            menuRow = (menuRow + dy + n) % n;
            if (click)
                for (int i = 0; i < n; i++)
                    if (PauseCell(i).Contains(pointer)) { menuRow = i; accept = true; break; }
            if (back || Press(Buttons.Start))
            {
                if (!Missing) CloseControlMenu();
            }
            else if (accept) PauseAction();
        }
        else
        {
            if (dx != 0 || dy != 0) menuRow ^= 1;
            if (click && DialogCell(0).Contains(pointer)) back = true;
            if (click && DialogCell(1).Contains(pointer)) { menuRow = 1; accept = true; }
            if (back || accept && menuRow == 0) ChangePanel(drafts == null ? Panel.Pause : Panel.Bindings);
            else if (accept) ConfirmAction();
        }
        return true;
    }
}
