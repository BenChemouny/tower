using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.App;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Session.Tools;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private ContainerRuntime levelPicker;
    private readonly List<FrameworkElement> levelControls = new();
    private Action<LevelFile> levelChosen;
    private LevelFile[] availableLevels = [], worldLevels = [];
    private string[] levelWorlds = [];
    private int levelWorldIndex, worldLevelIndex;
    private bool pickerPvP, editorPlaytest, discardArmed;

    private RenderTarget2D levelPreview;
    private bool previewDirty, previewWasEditor;
    private LevelEditor editor;
    private BrushWorkbench workbench;
    internal static readonly string[] BrushNames =
    {
        "Solid Block", "One-Way Platform", "Falling Platform", "Breakable Block",
        "Horizontal Platform", "Vertical Platform", "Jump Pad", "Feather", "Player 1 Spawn", "Player 2 Spawn",
        "Archer", "Flying Eye", "Bell Eye", "Player 3 Spawn", "Player 4 Spawn", "Glass", "Crusher", "Armor Archer", "Gate Lantern", "Barrier", "Colossus", "Collector"
    };

    public Rectangle EditorBounds => workbench.Arena;
    public bool EditorPlaytest => editorPlaytest;
    public bool LevelScreenActive => ShowingLoadout || levelChosen != null || EditingLevel;
    public bool EditingLevel => editor != null && levelChosen == null && !editorPlaytest;
    public Texture2D LevelPreview => levelPreview;

    private void CreateLevelScreens(Game1 game, CoopLobby flow)
    {
        CreateLoadoutScreen(game.GraphicsDevice, flow);
        levelPicker = Layer();
        levelPicker.Width = CanvasWidth;
        workbench = new BrushWorkbench(game.GraphicsDevice, flow.Controls, audio, () => { discardArmed = false; InvalidateLevelPreview(); }, SaveEditor, () => PlaytestDraft(flow),
            () => LeaveEditor(OpenEditor), () => LeaveEditor(() => flow.OpenSubmenu(MainSubmenu.Tools)), game.ToggleEditorFullscreen);
        levelPreview = new RenderTarget2D(game.GraphicsDevice, CoopWorld.Width, CoopWorld.Height);

        CreatePickerView(game.GraphicsDevice);
    }

    private void OpenEditor() => OpenLevelPicker(file => EditLevel(file), use: PickerUse.Editor);

    private void EditLevel(LevelFile file, bool isNew = false)
    {
        editor = new LevelEditor(file, isNew);
        discardArmed = false;
        workbench.Open(editor);
        InvalidateLevelPreview();
    }

    private bool CanLeaveEditor()
    {
        if (editor.Dirty && !discardArmed)
        {
            discardArmed = true;
            workbench.Message("Unsaved changes. Repeat this action to discard.", true);
            return false;
        }
        return true;
    }

    private void LeaveEditor(Action next)
    {
        if (!CanLeaveEditor())
            return;
        next();
        // Keep the document open behind the picker so Back returns here.
        if (levelChosen == null)
            editor = null;
    }

    private void NewEditorFile(bool newWorld, bool boss = false, BossMode type = BossMode.Bell)
    {
        if (!DebugPicker || boss && (pickerUse != PickerUse.Editor || pickerGroup != PickerGroup.PvE))
            return;
        try
        {
            var levels = LevelFiles.List(includeStudies: true);
            string world = levelWorlds.Length > 0 ? levelWorlds[levelWorldIndex] : pickerGroup == PickerGroup.Studies ? "visuals_1" : "world1";
            if (newWorld)
            {
                string prefix = pickerGroup == PickerGroup.Studies ? "visuals_" : "world";
                int nextWorld = 1;
                while (levels.Any(f => f.PvP == pickerPvP && f.World == $"{prefix}{nextWorld}"))
                    nextWorld++;
                world = $"{prefix}{nextWorld}";
            }
            int next = 1;
            while (levels.Any(f => f.PvP == pickerPvP && f.World == world && f.Name == $"{world}-{next}"))
                next++;
            string name = pickerGroup == PickerGroup.Studies && !levels.Any(f => f.World == world) ? world : $"{world}-{next}";
            var file = boss ? LevelEditor.NewBossLevel(world, name, type) : new LevelFile(world, name, new ArenaDefinition([
                new(ArenaPieceKind.Player1Spawn, 55, 100, 1, 1),
                new(ArenaPieceKind.Player2Spawn, 265, 100, 1, 1)
            ], pickerPvP));
            CancelLevelPicker();
            EditLevel(file, isNew: true);
            workbench.Message(boss ? "New boss level. Use Arena to edit the room, or run the preview here." :
                "New arena. Save to add it to the picker.");
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            pickerStatus.Text = "Could not read level folders.";
            Console.Error.WriteLine(failure.Message);
        }
    }

    private void SaveEditor()
    {
        try
        {
            editor.Save();
            discardArmed = false;
            workbench.Message("Level saved.");
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException)
        {
            workbench.Message(failure.Message, true);
        }
    }

    private void PlaytestDraft(CoopLobby flow)
    {
        if (editor.IsBossLevel)
        {
            workbench.TestBossLevel();
            return;
        }
        try
        {
            var draft = editor.Draft();
            flow.OpenPractice(playground: true, level: draft);
            editorPlaytest = true;
            workbench.CancelGesture();
        }
        catch (ArgumentException failure)
        {
            workbench.Message(failure.Message, true);
        }
    }

}
