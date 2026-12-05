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
    private bool pickerPvP, editorPlaytest, editorPicker, discardArmed;
    private Button steamLevel, udpLevel, pickerMode, pickerSelect, worldBack, worldNext, levelBack, levelNext, pickerNewLevel, pickerNewWorld;
    private TextRuntime pickerWorld, pickerLevel, pickerStatus, pickerContents;
    private RenderTarget2D levelPreview;
    private bool previewDirty, previewWasEditor;
    private LevelEditor editor;
    private BrushWorkbench workbench;
    internal static readonly string[] BrushNames =
    {
        "Solid Block", "One-Way Platform", "Falling Platform", "Breakable Block",
        "Horizontal Platform", "Vertical Platform", "Jump Pad", "Feather", "Player 1 Spawn", "Player 2 Spawn",
        "Archer", "Flying Eye", "Bell Eye", "Player 3 Spawn", "Player 4 Spawn", "Glass", "Crusher", "Armor Archer", "Gate Lantern"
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
        workbench = new BrushWorkbench(game.GraphicsDevice, () => { discardArmed = false; InvalidateLevelPreview(); }, SaveEditor, () => PlaytestDraft(flow),
            () => LeaveEditor(OpenEditor), () => LeaveEditor(() => flow.OpenSubmenu(MainSubmenu.Tools)), game.ToggleEditorFullscreen);
        levelPreview = new RenderTarget2D(game.GraphicsDevice, CoopWorld.Width, CoopWorld.Height);

        levelPicker.Children.Add(new SpriteRuntime
        {
            X = ArenaLayout.PreviewCanvas.X,
            Y = ArenaLayout.PreviewCanvas.Y,
            Width = ArenaLayout.PreviewCanvas.Width,
            Height = ArenaLayout.PreviewCanvas.Height,
            Texture = levelPreview,
            WidthUnits = DimensionUnitType.Absolute,
            HeightUnits = DimensionUnitType.Absolute
        });

        const int inset = 8, buttonWidth = SideWidth - inset * 2;
        const int arrowWidth = 40, rightArrow = SideWidth - inset - arrowWidth;
        OverlayFrame(levelPicker, 0, 0, SideWidth, Height);
        pickerMode = Action(levelPicker, "PvE", inset, 16, buttonWidth,
            () => SetPickerMode(!pickerPvP), height: 30);
        pickerWorld = SidePanelText(levelPicker, "", inset, 69, Mint);
        pickerWorld.FontScale = .95f;
        worldBack = Action(levelPicker, "<", inset, 92, arrowWidth, () => MoveWorld(-1), height: 26);
        worldNext = Action(levelPicker, ">", rightArrow, 92, arrowWidth, () => MoveWorld(1), height: 26);
        pickerLevel = SidePanelText(levelPicker, "", inset, 140, Mint);
        pickerLevel.FontScale = .95f;
        levelBack = Action(levelPicker, "<", inset, 163, arrowWidth, () => MoveLevel(-1), height: 26);
        levelNext = Action(levelPicker, ">", rightArrow, 163, arrowWidth, () => MoveLevel(1), height: 26);
        pickerSelect = Action(levelPicker, "SELECT", inset, 213, buttonWidth, ConfirmLevel, height: 30);
        pickerStatus = SidePanelText(levelPicker, "", inset, 255, Amber);
        pickerStatus.MaxNumberOfLines = 7;
        pickerStatus.IsTruncatingWithEllipsisOnLastLine = true;
        Action(levelPicker, "BACK", inset, 438, buttonWidth, BackFromLevelPicker, height: 30);

        pickerNewLevel = Action(levelPicker, "NEW LEVEL", inset, 329, buttonWidth, () => NewEditorFile(false), height: 27);
        pickerNewWorld = Action(levelPicker, "NEW WORLD", inset, 362, buttonWidth, () => NewEditorFile(true), height: 27);

        OverlayFrame(levelPicker, RightPanel, 0, SideWidth, Height);
        var contentsTitle = SidePanelText(levelPicker, "LEVEL INFO", RightPanel + inset, 20, Mint);
        contentsTitle.FontScale = .85f;
        pickerContents = SidePanelText(levelPicker, "", RightPanel + inset, 54, Ink);
        pickerContents.FontScale = .8f;

    }

    private static void PlaceButton(Button button, int x, int y, int width)
    {
        button.X = x;
        button.Y = y;
        button.Width = width;
    }

    private void OpenEditor()
    {
        OpenLevelPicker(file => EditLevel(file), includeStudies: true);
        editorPicker = true;
        pickerNewLevel.IsVisible = pickerNewWorld.IsVisible = true;
    }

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

    private void NewEditorFile(bool newWorld)
    {
        if (!editorPicker)
            return;
        try
        {
            var levels = LevelFiles.List(includeStudies: true);
            string world = levelWorlds.Length == 0 ? "world1" : levelWorlds[levelWorldIndex];
            if (newWorld)
            {
                int nextWorld = 1;
                while (levels.Any(f => f.PvP == pickerPvP && f.World == $"world{nextWorld}"))
                    nextWorld++;
                world = $"world{nextWorld}";
            }
            int next = 1;
            while (levels.Any(f => f.PvP == pickerPvP && f.World == world && f.Name == $"{world}-{next}"))
                next++;
            var arena = new ArenaDefinition(new ArenaPiece[]
            {
                new(ArenaPieceKind.Player1Spawn, 55, 100, 1, 1),
                new(ArenaPieceKind.Player2Spawn, 265, 100, 1, 1)
            }, pickerPvP);
            CancelLevelPicker();
            EditLevel(new LevelFile(world, $"{world}-{next}", arena), isNew: true);
            workbench.Message("New arena. Save to add it to the picker.");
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
