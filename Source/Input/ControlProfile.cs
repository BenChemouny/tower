using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Input;

// Keep the saved slot order stable. Alternate presses have distinct bits, even
// when two buttons perform the same action (guard throws and dodge cancels).
internal enum Binding
{
    Left, Right, Up, Down, Jump, Fire, Alternate, Dodge, Cancel, Give,
    TriggerLeft, TriggerRight, Face, Shift
}

internal sealed class ControlProfile
{
    internal static ReadOnlySpan<CoopInput> Actions =>
    [
        CoopInput.Left, CoopInput.Right, CoopInput.Up, CoopInput.Down, CoopInput.Jump,
        CoopInput.Shoot, CoopInput.ShootAlt, CoopInput.Dodge, CoopInput.DodgeAlt, CoopWorld.Give,
        CoopInput.DodgeLeftTrigger, CoopInput.DodgeRightTrigger, CoopInput.DodgeFace, CoopInput.DodgeRightShift
    ];

    public static readonly Buttons[] PadButtons =
    [
        Buttons.A, Buttons.B, Buttons.X, Buttons.Y, Buttons.LeftShoulder, Buttons.RightShoulder,
        Buttons.LeftTrigger, Buttons.RightTrigger, Buttons.LeftStick, Buttons.RightStick,
        Buttons.DPadLeft, Buttons.DPadRight, Buttons.DPadUp, Buttons.DPadDown
    ];

    public int[] Codes { get; set; }
    public int DeadZone { get; set; } = 35;
    public int Trigger { get; set; } = 10;

    public static ControlProfile Defaults(bool keyboard) => new()
    {
        Codes = keyboard
            ? Array.ConvertAll<Keys, int>([Keys.Left, Keys.Right, Keys.Up, Keys.Down, Keys.C, Keys.X, Keys.Z,
                Keys.Tab, Keys.LeftShift, Keys.V, Keys.None, Keys.None, Keys.None, Keys.RightShift], k => (int)k)
            : Array.ConvertAll<Buttons, int>([Buttons.DPadLeft, Buttons.DPadRight, Buttons.DPadUp, Buttons.DPadDown,
                Buttons.A, Buttons.X, Buttons.Y, Buttons.LeftShoulder, Buttons.RightShoulder, Buttons.RightStick,
                Buttons.LeftTrigger, Buttons.RightTrigger, Buttons.B, Buttons.None], b => (int)b)
    };

    public ControlProfile Copy() => new() { Codes = (int[])Codes.Clone(), DeadZone = DeadZone, Trigger = Trigger };

    public static bool Optional(int slot) => slot >= (int)Binding.TriggerLeft;

    public static bool Allowed(Keys key) => key is not (Keys.None or Keys.Escape or Keys.Enter or Keys.Back
        or Keys.LeftWindows or Keys.RightWindows or >= Keys.F1 and <= Keys.F12) && Enum.IsDefined(key);

    public bool Valid(bool keyboard)
    {
        if (Codes?.Length != Actions.Length || DeadZone is < 5 or > 80 || Trigger is < 5 or > 90) return false;
        for (int i = 0; i < Codes.Length; i++)
        {
            int code = Codes[i];
            if (code == 0 && Optional(i)) continue;
            if (Array.IndexOf(Codes, code) != i ||
                !(keyboard ? Allowed((Keys)code) : Array.IndexOf(PadButtons, (Buttons)code) >= 0))
                return false;
        }
        return true;
    }

    public bool Bind(int slot, int code, bool keyboard)
    {
        var next = Copy();
        int other = code == 0 ? -1 : Array.IndexOf(Codes, code);
        if (other >= 0) next.Codes[other] = Codes[slot];
        next.Codes[slot] = code;
        if (!next.Valid(keyboard)) return false;
        Codes = next.Codes;
        return true;
    }

    public static string Name(int code, bool keyboard)
    {
        if (code == 0) return "-";
        if (keyboard) return (Keys)code switch
        {
            Keys.LeftShift => "L Shift", Keys.RightShift => "R Shift",
            Keys.LeftControl => "L Ctrl", Keys.RightControl => "R Ctrl",
            Keys.LeftAlt => "L Alt", Keys.RightAlt => "R Alt",
            Keys.OemPeriod => ".", Keys.OemComma => ",", Keys.OemMinus => "-", Keys.OemPlus => "=",
            Keys.OemOpenBrackets => "[", Keys.OemCloseBrackets => "]", Keys.OemQuestion => "/",
            Keys.OemSemicolon => ";", Keys.OemQuotes => "'", Keys.OemTilde => "`", Keys.OemPipe => "\\",
            >= Keys.D0 and <= Keys.D9 => (code - (int)Keys.D0).ToString(),
            _ => ((Keys)code).ToString()
        };
        return (Buttons)code switch
        {
            Buttons.LeftShoulder => "LB", Buttons.RightShoulder => "RB",
            Buttons.LeftTrigger => "LT", Buttons.RightTrigger => "RT",
            Buttons.LeftStick => "L3", Buttons.RightStick => "R3",
            Buttons.DPadLeft => "D-Left", Buttons.DPadRight => "D-Right",
            Buttons.DPadUp => "D-Up", Buttons.DPadDown => "D-Down",
            _ => ((Buttons)code).ToString()
        };
    }

    public bool Held(GamePadState pad, Buttons button) => button switch
    {
        Buttons.LeftTrigger => pad.Triggers.Left > Trigger / 100f,
        Buttons.RightTrigger => pad.Triggers.Right > Trigger / 100f,
        _ => pad.IsButtonDown(button)
    };

    public CoopInput Read(KeyboardState keys, GamePadState pad, bool keyboard, bool canGive)
    {
        if (!keyboard && !pad.IsConnected) return 0;
        CoopInput mask = 0;
        for (int i = 0; i < Codes.Length; i++)
        {
            int code = Codes[i];
            if (code == 0 || i == (int)Binding.Give && !canGive) continue;
            if (keyboard ? keys.IsKeyDown((Keys)code) : Held(pad, (Buttons)code))
                mask |= Actions[i];
        }
        if ((mask & Direction) == 0 && !keyboard)
            mask |= ArcherInput.Direction(ArcherInput.Stick(pad.ThumbSticks.Left, DeadZone / 100f));
        if ((mask & Horizontal) == Horizontal) mask &= ~Horizontal;
        if ((mask & Vertical) == Vertical) mask &= ~Vertical;
        return mask;
    }

    private const CoopInput Horizontal = CoopInput.Left | CoopInput.Right, Vertical = CoopInput.Up | CoopInput.Down;
    internal const CoopInput Direction = Horizontal | Vertical;
}

[JsonSerializable(typeof(ControlProfile[]))]
[JsonSourceGenerationOptions(WriteIndented = true)]
internal partial class ControlsJson : JsonSerializerContext;

internal sealed class ControlProfiles
{
    public static string SavePath => Path.GetFullPath(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tower", "controls-v1.json"));

    private readonly ControlProfile[] profiles;
    private readonly string path;
    public string Error { get; private set; }

    public ControlProfiles(string path)
    {
        this.path = path;
        profiles = Enumerable.Range(0, 8).Select(i => ControlProfile.Defaults(i % 2 == 0)).ToArray();
        if (!File.Exists(path)) return;
        try
        {
            var stored = JsonSerializer.Deserialize(File.ReadAllBytes(path), ControlsJson.Default.ControlProfileArray);
            if (stored?.Length != profiles.Length) throw new InvalidDataException();
            for (int i = 0; i < stored.Length; i++)
                if (stored[i]?.Valid(i % 2 == 0) == true) profiles[i] = stored[i];
                else Error = "Invalid profile. Defaults restored.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            Error = "Could not read controls. Using defaults.";
        }
    }

    private static int Index(int seat, bool keyboard) => seat * 2 + (keyboard ? 0 : 1);
    public ControlProfile Get(int seat, bool keyboard) => profiles[Index(seat, keyboard)];

    public ControlProfile[] Edit() => Array.ConvertAll(profiles, p => p.Copy());

    public bool Save(ControlProfile[] next)
    {
        if (next.Length != profiles.Length) return false;
        for (int i = 0; i < next.Length; i++)
            if (!next[i].Valid(i % 2 == 0)) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path + ".tmp", JsonSerializer.SerializeToUtf8Bytes(next, ControlsJson.Default.ControlProfileArray));
            File.Move(path + ".tmp", path, true);
            LocalSaveStore.Persist?.Invoke(path);
            for (int i = 0; i < next.Length; i++) profiles[i] = next[i].Copy();
            Error = null;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Error = "Could not save controls. Check storage.";
            return false;
        }
    }
}
