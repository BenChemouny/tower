using System;
using System.Collections.Generic;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Tower.Input;
using Tower.Presentation;

namespace Tower.UI;

// Screens own their actions. The navigator owns focus, return behavior, and input edges.
internal sealed class MenuNavigator
{
    private sealed class Screen(ContainerRuntime view, List<FrameworkElement> controls, Action back, bool ownKeyboard)
    {
        public readonly ContainerRuntime View = view;
        public readonly List<FrameworkElement> Controls = controls;
        public readonly Action Back = back;
        public readonly bool OwnKeyboard = ownKeyboard;
        public int Selection;
    }

    private readonly Dictionary<ContainerRuntime, Screen> screens = new();
    private Screen active;
    private GamePadState previousPad;
    private double entrance;

    public FrameworkElement Selected => active?.Controls[active.Selection];

    public void Register(ContainerRuntime view, List<FrameworkElement> controls, Action back = null, Button initial = null, bool ownKeyboard = true)
    {
        var screen = new Screen(view, controls, back, ownKeyboard);
        if (initial != null)
            screen.Selection = controls.IndexOf(initial);
        screens.Add(view, screen);
        for (int i = 0; i < controls.Count; i++)
        {
            int index = i;
            if (controls[i] is Button button)
                button.Click += (_, _) => screen.Selection = index;
        }
    }

    public void Show(ContainerRuntime view)
    {
        if (view == active?.View) return;
        if (active != null)
        {
            active.Controls[active.Selection].IsFocused = false;
            active.View.X = 0;
        }
        active = view == null ? null : screens[view];
        previousPad = GamePad.GetState(PlayerIndex.One);
        entrance = 0;
        if (active != null)
        {
            if (!Selected.IsEnabled || !Selected.IsVisible)
            {
                int next = active.Controls.FindIndex(c => c.IsEnabled && c.IsVisible);
                if (next < 0) return;
                active.Selection = next;
            }
            Selected.IsFocused = true;
        }
    }

    public void Focus(FrameworkElement item)
    {
        if (active == null || !item.IsEnabled || !item.IsVisible) return;
        int index = active.Controls.IndexOf(item);
        if (index < 0) return;
        active.Selection = index;
        item.IsFocused = true;
    }

    public void Update(double elapsed, bool slide)
    {
        if (active == null || !slide) return;
        entrance = Math.Min(1, entrance + elapsed / .15);
        active.View.X = ArenaLayout.CanvasScale * (int)Math.Round(8 * Math.Pow(1 - entrance, 3));
    }

    public bool Back(GameAudio audio)
    {
        if (active?.Back == null) return false;
        audio.Play("ui-back", .24f);
        active.Back();
        return true;
    }

    public bool Handle(HostInput input, GameAudio audio, bool cyclePadFocus = false)
    {
        var pad = input.GamePad;
        var last = previousPad;
        previousPad = pad;
        if (active == null || !input.IsActive) return false;
        bool Press(Buttons button) => pad.IsButtonDown(button) && last.IsButtonUp(button);
        bool Key(Keys key) => active.OwnKeyboard && input.Pressed(key);
        var controls = active.Controls;
        int focused = controls.FindIndex(c => c.IsFocused);
        if (focused >= 0) active.Selection = focused;
        if (Press(Buttons.B) || Key(Keys.Back) && Selected is not TextBox)
            return Back(audio);
        int direction = 0;
        if (Key(Keys.Tab))
            direction = input.Keyboard.IsKeyDown(Keys.LeftShift) || input.Keyboard.IsKeyDown(Keys.RightShift) ? -1 : 1;
        else if (cyclePadFocus && Press(Buttons.Y)) direction = 1;
        else if (Press(Buttons.DPadUp) || Press(Buttons.LeftThumbstickUp) || Key(Keys.Up)) direction = -1;
        else if (Press(Buttons.DPadDown) || Press(Buttons.LeftThumbstickDown) || Key(Keys.Down)) direction = 1;
        if (direction != 0)
        {
            int index = active.Selection;
            for (int i = 0; i < controls.Count; i++)
            {
                index = (index + controls.Count + direction) % controls.Count;
                if (!controls[index].IsEnabled || !controls[index].Visual.AbsoluteVisible) continue;
                active.Selection = index;
                controls[index].IsFocused = true;
                audio.Play("ui-focus", .16f);
                break;
            }
            return true;
        }
        if ((Key(Keys.Enter) || Press(Buttons.A)) && controls[active.Selection] is Button { IsEnabled: true, IsVisible: true } action && action.Visual.AbsoluteVisible)
        {
            action.Visual.CallClick();
            return true;
        }
        return false;
    }
}
