using System;
using System.Collections.Generic;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Tower.App;
using Tower.Input;
using Tower.Presentation;
using Tower.Session.Configuration;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private static readonly Color ToolSteel = new(35, 40, 46), ToolLine = new(63, 75, 82), ToolFace = new(65, 74, 86);
    private readonly List<FrameworkElement> playgroundActions = [], labActions = [];
    private CoopLobby trainingFlow;
    private bool navigatingTools;
    public bool TrainingDock => movementLab.Visible || practice.Visible;

    public Rectangle TrainingBounds(Rectangle layout)
    {
        float scale = layout.Height / (float)Height;
        var available = new Rectangle(layout.X, layout.Y + (int)(40 * scale), (int)(632 * scale), (int)((movementLab.Visible ? 304 : 338) * scale));
        return ArenaLayout.FitEditorArena(available, TrainingDock ? available.Center : layout.Center);
    }

    private TextRuntime ToolText(ContainerRuntime layer, string text, int x, int y, int width, Color color, float size = .9f)
    {
        var label = Label(layer, text, x, y, color);
        label.WidthUnits = DimensionUnitType.Absolute;
        label.Width = width;
        label.FontScale = size;
        label.HasEvents = false;
        return label;
    }

    private Button ToolButton(ContainerRuntime layer, string text, int x, int y, int width, Action click, int height = 26)
    {
        var b = Action(layer, text, x, y, width, click, height);
        ButtonTint(b, ToolFace);
        if (b.Visual is ButtonVisual v) v.TextInstance.FontScale = .8f;
        (layer == movementLab ? labActions : playgroundActions).Add(b);
        return b;
    }

    private TextRuntime ToolShell(ContainerRuntime layer, string title, CoopLobby flow)
    {
        trainingFlow = flow;
        Rect(layer, 0, 0, CanvasWidth, 39, ToolSteel);
        Rect(layer, 0, 38, CanvasWidth, 1, ToolLine);
        Rect(layer, 632, 39, 232, 390, ToolSteel);
        Rect(layer, 632, 39, 1, 390, ToolLine);
        Rect(layer, 0, 429, CanvasWidth, 51, ToolSteel);
        Rect(layer, 0, 429, CanvasWidth, 1, ToolLine);
        Rect(layer, 10, 11, 3, 16, Mint);
        var name = ToolText(layer, title, 20, 9, 225, Ink);
        PixelUiTheme.Font(name, "Silkscreen");
        name.FontScale = .64f;
        name.MaxNumberOfLines = 1;
        ToolButton(layer, layer == practice ? "BACK" : "TOOLS MENU", 10, 441, 94, LeaveTraining);
        ToolButton(layer, "FOCUS / F5", 108, 441, 98, TogglePractice);
        return ToolText(layer, "", 245, 12, 607, Muted);
    }

    private void LeaveTraining()
    {
        var level = trainingFlow.Session.SelectedLevel;
        bool archive = trainingFlow.Session.InPlayground && !editorPlaytest;
        navigatingTools = false;
        showPractice = true;
        trainingFlow.ExitArena();
        if (!archive) return;
        OpenLevelPicker(file => trainingFlow.OpenPractice(true, file), PickerUse.Playground);
        if (level == null) return;
        SetPickerGroup(LevelFiles.IsStudyWorld(level.World)
            ? PickerGroup.Studies : level.PvP ? PickerGroup.PvP : PickerGroup.PvE);
        ChooseWorld(Array.IndexOf(levelWorlds, level.World));
        ChooseLevel(Array.FindIndex(worldLevels, file => file.Name == level.Name));
    }

    private bool ToolNavigation(HostInput input)
    {
        if (trainingFlow.Session.Tutorial != null) return false;
        var previous = input.PreviousPad;
        bool training = !LevelScreenActive && (trainingFlow.Session.InPlayground || trainingFlow.Session.Lab != null);
        if (!training) { navigatingTools = false; return false; }
        if (input.Pressed(Keys.F1)) { LeaveTraining(); return true; }
        bool start = input.GamePad.IsButtonDown(Buttons.Start) && previous.IsButtonUp(Buttons.Start);
        if (!TrainingDock)
        {
            navigatingTools = false;
            if (!start || showDiagnostics) return false;
            showPractice = navigatingTools = true;
            return true;
        }
        if (input.Pressed(Keys.F8) || start)
        {
            navigatingTools = !navigatingTools;
            return true;
        }
        if (!navigatingTools) return false;
        menus.Handle(input, audio);
        // Keep the drill clock still while a controller is busy navigating.
        if (trainingFlow.Session.Drill != null && !trainingFlow.Session.PracticePaused) return true;
        if (trainingFlow.Session.InPlayground || trainingFlow.Session.Lab != null)
            trainingFlow.Update(default);
        return true;
    }
}
