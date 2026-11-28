using Microsoft.Xna.Framework.Input;

namespace Tower.Input;

internal readonly record struct HostInput(KeyboardState Keyboard, KeyboardState PreviousKeyboard,
    GamePadState GamePad, bool IsActive)
{
    public bool Pressed(Keys key) =>
        IsActive && Keyboard.IsKeyDown(key) && PreviousKeyboard.IsKeyUp(key);
}
