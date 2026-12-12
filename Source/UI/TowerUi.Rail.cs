using System;
using System.Collections.Generic;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Tower.App;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private readonly List<(Button Button, TextRuntime Marker)> railChoices = new();

    private void UpdateRailFocus()
    {
        foreach (var (button, marker) in railChoices)
        {
            bool selected = menus.Selected == button;
            marker.Visible = selected;
            ButtonTint(button, selected ? PixelUiTheme.Primary : PixelUiTheme.Button);
        }
    }

    private void RailChrome()
    {
        var title = Label(rail, "TOWER", 0, 108);
        PixelUiTheme.Font(title, "SilkscreenTitle");
        var subtitle = Label(rail, "ARCHERY CO-OP", 0, 167, Mint);
        subtitle.FontScale = 2;
        foreach (var label in new[] { title, subtitle })
        {
            label.WidthUnits = DimensionUnitType.Absolute;
            label.Width = 264;
            label.HorizontalAlignment = RenderingLibrary.Graphics.HorizontalAlignment.Center;
        }
        Rect(rail, 262, 0, 2, 426, new Color(86, 81, 101));
        Rect(rail, 0, 426, CanvasWidth, 2, new Color(86, 81, 101));
        Label(rail, "Arrows / D-pad  Move", 24, 440, Muted).FontScale = 2;
        Label(rail, "Enter / A  Select", 376, 440, Muted).FontScale = 2;
        Label(rail, "F3  Info", 702, 440, Muted).FontScale = 2;
    }

    private ContainerRuntime RailPage(string name)
    {
        var page = Layer();
        page.Width = CanvasWidth;
        var heading = Label(page, name, 288, 20);
        PixelUiTheme.Font(heading, "Silkscreen");
        Rect(page, 288, 66, 552, 2, new Color(86, 81, 101));
        return page;
    }

    private Button RailAction(ContainerRuntime page, string text, int y, Action action)
    {
        var button = Action(page, text, 288, y * 2, 552, action, height: 42);
        if (button.Visual is ButtonVisual style)
        {
            style.TextInstance.FontScale = 2;
            style.TextInstance.X += 24;
            style.TextInstance.Width -= 24;
            style.TextInstance.HorizontalAlignment = RenderingLibrary.Graphics.HorizontalAlignment.Left;
        }
        var marker = Label(page, ">", 294, y * 2 + 4, Mint);
        marker.FontScale = 2;
        railChoices.Add((button, marker));
        return button;
    }

    private void CreateRailActions(Game1 game, CoopLobby flow)
    {
        RailAction(main, "LOCAL PLAY", 41, game.OpenSolo);
        RailAction(main, "PLAY ON STEAM", 65, () => game.ChooseLobby(true)).IsEnabled = !OperatingSystem.IsBrowser();
        RailAction(main, "DIRECT UDP", 89, () => game.ChooseLobby(false)).IsEnabled = !OperatingSystem.IsBrowser();
        RailAction(main, "TOOLS", 119, () => flow.OpenSubmenu(MainSubmenu.Tools));
        RailAction(main, "SETTINGS", 143, () => flow.OpenSubmenu(MainSubmenu.Settings));
        RailAction(main, "QUIT", 172, () => flow.OpenSubmenu(MainSubmenu.Quit));

        RailAction(quit, "RETURN TO MENU", 65, () => flow.OpenSubmenu(MainSubmenu.None));
        RailAction(quit, "QUIT GAME", 94, game.Exit);

        RailAction(tools, "MOVEMENT LAB", 48, flow.OpenMovementLab);
        RailAction(tools, "DEBUG PLAYGROUND", 76, game.OpenPlayground);
        RailAction(tools, "PLAY REPLAY", 104, () => replayBrowserPanel.Open(flow));
        RailAction(tools, "LEVEL EDITOR", 132, OpenEditor);
        RailAction(tools, "BACK", 175, () => flow.OpenSubmenu(MainSubmenu.None));
    }
}
