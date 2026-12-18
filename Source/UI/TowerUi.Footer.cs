using System;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private void Footer(ContainerRuntime page, int top = 420)
    {
        Rect(page, 0, top, CanvasWidth, Height - top, new Color(21, 20, 34));
        Rect(page, 0, top, CanvasWidth, 2, new Color(86, 81, 101));
    }

    private TextRuntime FooterHint(ContainerRuntime page, string text, int x, int y = 434)
    {
        var hint = Label(page, text, x, y, Muted);
        hint.FontScale = 2;
        return hint;
    }

    private Button FooterAction(ContainerRuntime page, string text, int x, int width, Action action, int y = 430)
    {
        var button = Action(page, text, x, y, width, action, 40);
        var label = ((ButtonVisual)button.Visual).TextInstance;
        label.FontScale = 2;
        label.MaxNumberOfLines = 1;
        return button;
    }

    private TextRuntime PageHeading(ContainerRuntime page, string text)
    {
        Rect(page, 0, 0, CanvasWidth, 74, new Color(21, 20, 34));
        Rect(page, 0, 72, CanvasWidth, 2, new Color(86, 81, 101));
        var title = Label(page, text, 24, 17);
        PixelUiTheme.Font(title, "Silkscreen");
        return title;
    }

    private static string LevelLabel(string name) =>
        name.StartsWith("world", StringComparison.OrdinalIgnoreCase) && name.Length > 5 && char.IsDigit(name[5])
            ? "WORLD " + name[5..].ToUpperInvariant()
            : name.Replace('_', ' ').ToUpperInvariant();

    private static double Step30(double seconds) => Math.Floor(seconds * 30 + .0001) / 30;
}
