using Microsoft.Xna.Framework.Input;
using Tower.Simulation;

namespace Tower.Input;

internal readonly record struct HostInput(KeyboardState Keyboard, KeyboardState PreviousKeyboard,
    GamePadState GamePad, bool IsActive, CoopInput Touch = 0)
{
    public bool Pressed(Keys key) =>
        IsActive && Keyboard.IsKeyDown(key) && PreviousKeyboard.IsKeyUp(key);
}
