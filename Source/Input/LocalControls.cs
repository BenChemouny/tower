using System;
using Microsoft.Xna.Framework.Input;
using Tower.Simulation;

namespace Tower.Input;

// Device 0 is the keyboard. Devices 1..4 are MonoGame pads. Only local seat
// numbers cross into MatchLoadout, even after a controller is replaced.
internal sealed class LocalControls
{
    public ControlProfiles Profiles { get; }
    private const int Disconnected = -2;
    private const CoopInput FireButtons = CoopInput.Shoot | CoopInput.ShootAlt;
    private readonly CoopInput[] previousFire = new CoopInput[4], suspendedFire = new CoopInput[4];
    private readonly int[] seats = [-1, -1, -1, -1];
    private readonly GamePadState[] pads = new GamePadState[5], oldPads = new GamePadState[5];
    private readonly CoopInput[] blocked = new CoopInput[4];
    private KeyboardState keys, previousKeys;
    private bool active;
    private int lastPad;
    public bool UsingPad => LastDevice > 0;
    public int LastDevice { get; private set; }
    public KeyboardState KeysNow => keys;
    public GamePadState Pad(int device) => device > 0 ? pads[device] : default;
    public GamePadState OldPad(int device) => device > 0 ? oldPads[device] : default;
    public int Device(int seat) => seats[seat];
    public int Seat(int device) => device < 0 ? -1 : Array.IndexOf(seats, device);
    public bool Connected(int device) => device == 0 || Pad(device).IsConnected;
    public static string Label(int device) => device == 0 ? "Keyboard" : device < 0 ? "Unassigned" : $"Pad {device}";
    public int Missing => Array.IndexOf(seats, Disconnected);
    public int FirstFree => Array.IndexOf(seats, -1);

    public LocalControls(ControlProfiles profiles) => Profiles = profiles;

    public void BeginParty()
    {
        Array.Fill(seats, -1);
        Array.Clear(blocked);
        ClearFire();
        Assign(0, Connected(LastDevice) ? LastDevice : 0);
    }

    public void Release(int seat)
    {
        seats[seat] = -1;
        previousFire[seat] = suspendedFire[seat] = blocked[seat] = 0;
    }

    public void ClearFire()
    {
        Array.Clear(previousFire);
        Array.Clear(suspendedFire);
    }

    // A zero mask releases a nocked shot. Across an interruption, retain only
    // the previous fire bits until the player deliberately takes them back.
    public void Suspend(int seat) => suspendedFire[seat] = previousFire[seat];
    public CoopInput Suspended(int seat) => suspendedFire[seat];

    public bool Swap(int first, int second)
    {
        if (first == second || !Connected(seats[first]) || !Connected(seats[second])) return false;
        (seats[first], seats[second]) = (seats[second], seats[first]);
        ConsumeHeld();
        return true;
    }

    // In single-player training there is no lobby. Switch on gameplay input
    // only, so a keyboard tool shortcut does not take over a controller.
    public void FollowTrainingDevice()
    {
        if (!active || LastDevice == seats[0]) return;
        var profile = Profiles.Get(0, LastDevice == 0);
        if (seats[0] >= 0 && profile.Read(keys, Pad(LastDevice), LastDevice == 0, true) == 0) return;
        Suspend(0);
        seats[0] = LastDevice;
        blocked[0] = 0;
    }

    public bool Assign(int seat, int device)
    {
        if ((uint)seat >= seats.Length || (uint)device >= pads.Length || !Connected(device)) return false;
        int owner = Seat(device);
        if (owner >= 0 && owner != seat) return false;
        seats[seat] = device;
        blocked[seat] = Raw(seat, true) & ~ControlProfile.Direction;
        return true;
    }

    public bool Press(int device, Buttons button) =>
        active && device > 0 && pads[device].IsButtonDown(button) && oldPads[device].IsButtonUp(button);
    public bool Key(Keys key) => active && keys.IsKeyDown(key) && previousKeys.IsKeyUp(key);
    public bool Confirm(int device) => device == 0 ? Key(Keys.Enter) || Key(Keys.Space) : Press(device, Buttons.A);
    public int PauseDevice()
    {
        if (Key(Keys.Escape) || Key(Keys.Enter)) return 0;
        for (int d = 1; d <= 4; d++)
            if (Press(d, Buttons.Start)) return d;
        return -1;
    }

    public void Sample(KeyboardState keyboard, bool focused, ReadOnlySpan<GamePadState> controllers)
    {
        previousKeys = keys;
        keys = keyboard;
        active = focused;
        for (int device = 1; device <= 4; device++)
        {
            oldPads[device] = pads[device];
            pads[device] = controllers[device - 1];
            if (!active || !Connected(device)) continue;
            foreach (var button in ControlProfile.PadButtons)
                if (Press(device, button)) lastPad = LastDevice = device;
            if (Press(device, Buttons.Start) || Press(device, Buttons.Back) ||
                Press(device, Buttons.LeftThumbstickUp) || Press(device, Buttons.LeftThumbstickDown) ||
                Press(device, Buttons.LeftThumbstickRight) || Press(device, Buttons.LeftThumbstickLeft))
                lastPad = LastDevice = device;
        }
        if (active && keys != previousKeys && keys.GetPressedKeyCount() > 0) LastDevice = 0;
        if (!Connected(lastPad)) lastPad = 0;
        if (!Connected(LastDevice)) LastDevice = 0;
        for (int seat = 0; seat < seats.Length; seat++)
        {
            if (!active) Suspend(seat);
            if (seats[seat] > 0 && !Connected(seats[seat]))
            {
                Suspend(seat);
                seats[seat] = Disconnected;
            }
            if (blocked[seat] != 0) blocked[seat] &= Raw(seat, true);
        }
    }

    public HostInput MenuInput(bool assigned)
    {
        int device = assigned ? seats[0] : lastPad;
        bool useKeys = !assigned || device == 0;
        return new(useKeys ? keys : default, useKeys ? previousKeys : default,
            active ? Pad(device) : default, active, PreviousPad: OldPad(device));
    }

    public ControlProfile Profile(int seat) => Profiles.Get(seat, seats[seat] == 0);
    public string Prompt(int seat, Binding binding) =>
        ControlProfile.Name(Profile(seat).Codes[(int)binding], seats[seat] == 0);

    private CoopInput Raw(int seat, bool give)
    {
        int device = seats[seat];
        if (!active || device < 0) return 0;
        return Profile(seat).Read(keys, Pad(device), device == 0, give);
    }

    public void ConsumeHeld()
    {
        for (int seat = 0; seat < seats.Length; seat++)
            blocked[seat] |= Raw(seat, true) & ~ControlProfile.Direction;
    }

    public CoopInput Read(int seat, bool give)
    {
        var input = Raw(seat, give) & ~blocked[seat];
        suspendedFire[seat] &= ~input;
        input |= suspendedFire[seat];
        previousFire[seat] = input & FireButtons;
        return input;
    }

    public bool Bound(Keys key)
    {
        int seat = Seat(0);
        return seat >= 0 && Array.IndexOf(Profile(seat).Codes, (int)key) >= 0;
    }
}
