using System;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private static void WidenMenu(ContainerRuntime page)
    {
        // Convert the original menu coordinates once at initialization. Window resizing
        // changes only the Gum camera zoom and canvas offset.
        page.Width = CanvasWidth;
        page.Children[0].Width = CanvasWidth - 28;
        const float scale = (CanvasWidth - 72f) / (PanelWidth - 72f);
        for (int i = 1; i < page.Children.Count; i++)
        {
            var element = page.Children[i];
            element.X = 36 + (element.X - 36) * scale;
            if (element.WidthUnits == DimensionUnitType.Absolute)
                element.Width *= scale;
        }
    }

    private ContainerRuntime Layer()
    {
        var layer = new ContainerRuntime { Width = PanelWidth, Height = Height, HasEvents = false };
        canvas.Children.Add(layer);
        return layer;
    }

    private ContainerRuntime Page(int width = PanelWidth)
    {
        var page = Layer();
        page.Width = width;
        page.Children.Add(theme.Frame(14, 14, width - 28, 452, new Color(74, 66, 99)));
        return page;
    }

    private void Header(ContainerRuntime layer, string title, string subtitle)
    {
        PixelUiTheme.Font(Label(layer, title, 36, 39), "Silkscreen");
        Label(layer, subtitle, 38, 80, Mint);
    }

    private static void Rect(ContainerRuntime layer, int x, int y, int width, int height, Color color) =>
        layer.Children.Add(new RectangleRuntime
        {
            X = x,
            Y = y,
            Width = width,
            Height = height,
            IsFilled = true,
            FillColor = color,
            StrokeWidth = 0
        });

    private TextRuntime Label(ContainerRuntime layer, string text, int x, int y, Color? color = null)
    {
        var label = new TextRuntime { X = x, Y = y, Text = text, Color = color ?? Ink };
        PixelUiTheme.Font(label);
        layer.Children.Add(label);
        return label;
    }

    private ContainerRuntime PracticeTabPanel()
    {
        var panel = new ContainerRuntime { Width = CanvasWidth, Height = Height, HasEvents = false };
        practice.Children.Add(panel);
        return panel;
    }

    private TextRuntime SidePanelText(ContainerRuntime panel, string text, int x, int y, Color color)
    {
        var label = Label(panel, text, x, y, color);
        label.Width = SideWidth - 16;
        label.WidthUnits = DimensionUnitType.Absolute;
        label.FontScale = .65f;
        return label;
    }

    private TextRuntime ConnectionLabel(ContainerRuntime layer, int y)
    {
        var label = Label(layer, "", 48, y, Amber);
        label.Width = 544;
        label.WidthUnits = DimensionUnitType.Absolute;
        label.MaxNumberOfLines = 2;
        label.IsTruncatingWithEllipsisOnLastLine = true;
        return label;
    }

    private Button Action(ContainerRuntime layer, string text, int x, int y, int width, Action click, int height = 38)
    {
        var button = new Button { X = x, Y = y, Width = width, Height = height, Text = text };
        button.Visual.Name = text;
        button.Visual.HeightUnits = DimensionUnitType.Absolute;
        button.Visual.Height = height;
        if (button.Visual is ButtonVisual styled)
        {
            styled.ForegroundColor = Ink;
            theme.Style(styled, text is "PLAY ON STEAM" or "CREATE LOBBY" or "READY" or "CONNECT" or "i" or "s"
                ? PixelUiTheme.Primary : PixelUiTheme.Button);
        }
        string cue = text switch
        {
            "BACK" or "MENU" or "QUIT" => "ui-back",
            "READY" or "CONNECT" => "ui-ready",
            _ => "ui-confirm"
        };
        button.Click += (_, _) =>
        {
            audio.Play(cue, .24f);
            click();
        };
        layer.Children.Add(button.Visual);
        if (layer == main)
            menuControls.Add(button);
        else if (layer == tools)
            toolControls.Add(button);
        else if (layer == replayBrowser)
            browserControls.Add(button);
        else if (layer == settings)
            settingsControls.Add(button);
        else if (layer == levelPicker)
            levelControls.Add(button);
        else if (layer == quit)
            quitControls.Add(button);
        else if (layer == udp)
            udpControls.Add(button);
        else if (layer == steamPanel)
            steamControls.Add(button);
        return button;
    }

    private NineSliceRuntime OverlayFrame(ContainerRuntime layer, int x, int y, int width, int height)
    {
        var frame = theme.Frame(x, y, width, height, new Color(70, 62, 97, 240));
        layer.Children.Add(frame);
        return frame;
    }

    private static void OverlayTitle(TextRuntime title)
    {
        PixelUiTheme.Font(title, "Silkscreen");
        title.FontScale = .75f;
    }

    private static void ButtonTint(Button button, Color color)
    {
        if (button.Visual is ButtonVisual visual && visual.BackgroundColor != color)
            visual.BackgroundColor = color;
    }

    private static string Safe(string text, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";
        return string.Create(Math.Min(max, text.Length), text, (span, source) =>
        {
            for (int i = 0; i < span.Length; i++)
                span[i] = source[i] is >= ' ' and <= '~' ? source[i] : '?';
        });
    }
}
