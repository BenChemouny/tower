using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Tower;

internal sealed partial class TowerUi
{
    private ContainerRuntime levelPicker, levelEditorPage;
    private Rectangle editorArena;
    private readonly List<FrameworkElement> levelControls = new(), editorControls = new();
    private Action<LevelFile> levelChosen;
    private LevelFile[] availableLevels = Array.Empty<LevelFile>();
    private LevelFile[] worldLevels = Array.Empty<LevelFile>();
    private string[] levelWorlds = Array.Empty<string>();
    private int levelWorldIndex, worldLevelIndex;
    private bool pickerPvP;
    private Button steamLevel, udpLevel;
    private TextRuntime pickerWorld, pickerLevel, pickerStatus, pickerContents, editorName, editorStatus, travelLabel, editorHelp;
    private Button pickerMode, pickerSelect, worldBack, worldNext, levelBack, levelNext, undoLevel, travelBack, travelNext;
    private Button[] brushes, editorGroups;
    private Button editorClear, editorFlip, mirrorLeft, mirrorRight, crusherTrigger;
    private Button redoLevel, selectTool, pickerNewLevel, pickerNewWorld, waveBack, waveNext, editorWaveToggle, itemWaveBack, itemWaveNext;
    private TextRuntime editorProperties, waveLabel, itemWaveLabel, mirrorLabel;
    private int editorGroup;
    private bool selecting, editorPlaytest, editorPicker;
    private const int ToolsGroup = 1, BrushTop = 214;
    private static readonly string[] GroupNames = { "TERRAIN", "TOOLS", "POWER-UPS", "JUMP PADS", "SPAWNS", "ENEMIES" };
    private static int BrushGroup(ArenaPieceKind kind) => kind switch
    {
        ArenaPieceKind.Wings => 2,
        ArenaPieceKind.JumpPad => 3,
        _ when ArenaDefinition.PlayerSpawnSlot(kind) >= 0 => 4,
        _ => ArenaDefinition.IsEnemySpawn(kind) ? 5 : 0
    };
    private Texture2D pickerTexture, editorTexture;
    private readonly Color[] previewPixels = new Color[CoopWorld.Width * CoopWorld.Height];
    private LevelEditor editor;
    private ArenaPieceKind brush = ArenaPieceKind.Solid;
    private int travel = 40;
    private Point? strokeStart, strokeEnd;
    private MouseState priorEditorMouse;
    private bool discardArmed;
    private static readonly string[] BrushNames =
    {
        "SOLID", "ONE-WAY", "FALLING", "BREAKABLE", "MOVE X", "MOVE Y", "JUMP PAD", "WINGS", "P1 SPAWN", "P2 SPAWN", "ARCHER", "FLYER", "FLYING5", "P3 SPAWN", "P4 SPAWN", "MOON GLASS", "CRUSHER"
    };

    public bool EditorPlaytest => editorPlaytest;
    public bool LevelScreenActive => levelChosen != null || EditingLevel;
    public bool EditingLevel => editor != null && levelChosen == null && !editorPlaytest;
    public Texture2D EditorPreview => editorTexture;

    private void CreateLevelScreens(Game1 game, CoopLobby flow)
    {
        levelPicker = Layer();
        levelPicker.Width = CanvasWidth;
        levelEditorPage = Layer();
        levelEditorPage.Width = CanvasWidth;
        pickerTexture = new Texture2D(game.GraphicsDevice, CoopWorld.Width, CoopWorld.Height);
        editorTexture = new Texture2D(game.GraphicsDevice, CoopWorld.Width, CoopWorld.Height);

        levelPicker.Children.Add(new SpriteRuntime
        {
            X = ArenaLayout.PreviewCanvas.X, Y = ArenaLayout.PreviewCanvas.Y,
            Width = ArenaLayout.PreviewCanvas.Width, Height = ArenaLayout.PreviewCanvas.Height, Texture = pickerTexture,
            WidthUnits = DimensionUnitType.Absolute, HeightUnits = DimensionUnitType.Absolute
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
        Action(levelPicker, "BACK", inset, 438, buttonWidth, CancelLevelPicker, height: 30);

        pickerNewLevel = Action(levelPicker, "NEW LEVEL", inset, 329, buttonWidth, () => NewEditorFile(false), height: 27);
        pickerNewWorld = Action(levelPicker, "NEW WORLD", inset, 362, buttonWidth, () => NewEditorFile(true), height: 27);

        OverlayFrame(levelPicker, RightPanel, 0, SideWidth, Height);
        var contentsTitle = SidePanelText(levelPicker, "LEVEL INFO", RightPanel + inset, 20, Mint);
        contentsTitle.FontScale = .85f;
        pickerContents = SidePanelText(levelPicker, "", RightPanel + inset, 54, Ink);
        pickerContents.FontScale = .8f;

        OverlayFrame(levelEditorPage, 0, 0, SideWidth, Height);
        OverlayFrame(levelEditorPage, RightPanel, 0, SideWidth, Height);
        const int fileX = RightPanel + inset;
        selectTool = Action(levelEditorPage, "SELECT", inset, 12, buttonWidth, () =>
        {
            selecting = true;
            RefreshEditor();
        }, height: 25);
        editorGroups = new Button[GroupNames.Length];
        for (int i = 0; i < editorGroups.Length; i++)
        {
            int group = i;
            editorGroups[i] = Action(levelEditorPage, GroupNames[i], inset, 49 + i * 26, buttonWidth,
                () => SelectGroup(group), height: 23);
        }

        brushes = new Button[BrushNames.Length];
        int[] row = new int[GroupNames.Length];
        for (int i = 0; i < brushes.Length; i++)
        {
            var kind = (ArenaPieceKind)i;
            int group = BrushGroup(kind);
            brushes[i] = Action(levelEditorPage, BrushNames[i], inset, BrushTop + row[group]++ * 27,
                buttonWidth, () => SelectBrush(kind), height: 24);
        }
        editorHelp = SidePanelText(levelEditorPage, "", inset, 438, Muted);

        editorName = SidePanelText(levelEditorPage, "", fileX, 12, Mint);
        editorName.FontScale = .55f;
        editorName.MaxNumberOfLines = 2;
        editorName.IsTruncatingWithEllipsisOnLastLine = true;
        editorProperties = SidePanelText(levelEditorPage, "", fileX, 60, Ink);
        crusherTrigger = Action(levelEditorPage, "TRIGGER", fileX, 126, buttonWidth, () =>
        {
            editor.CycleCrusherTrigger();
            EditorChanged();
        }, height: 24);
        travelBack = Action(levelEditorPage, "-", fileX, 227, 22, () => SetTravel(-10), height: 23);
        travelLabel = SidePanelText(levelEditorPage, "", fileX + 27, 230, Muted);
        travelLabel.Width = 44;
        travelNext = Action(levelEditorPage, "+", fileX + 74, 227, 22, () => SetTravel(10), height: 23);

        Action(levelEditorPage, "PLAYTEST", fileX, 257, buttonWidth, () => PlaytestDraft(flow), height: 25);
        undoLevel = Action(levelEditorPage, "<", fileX, 286, 22, UndoEditor, height: 24);
        Action(levelEditorPage, "SAVE", fileX + 26, 286, 44, SaveEditor, height: 24);
        redoLevel = Action(levelEditorPage, ">", fileX + 74, 286, 22, () =>
        {
            editor.Redo();
            EditorChanged();
        }, height: 24);
        editorWaveToggle = Action(levelEditorPage, "", fileX, 156, buttonWidth, () =>
        {
            editor.ToggleWaves();
            EditorChanged();
        }, height: 24);
        waveBack = Action(levelEditorPage, "<", fileX, 189, 20, () =>
        {
            editor.BrowseWave(-1);
            RefreshEditor();
        }, height: 23);
        waveLabel = SidePanelText(levelEditorPage, "", fileX + 23, 192, Mint);
        waveLabel.Width = 50;
        waveLabel.FontScale = .65f;
        waveNext = Action(levelEditorPage, ">", fileX + 76, 189, 20, () =>
        {
            editor.BrowseWave(1);
            RefreshEditor();
        }, height: 23);
        itemWaveLabel = SidePanelText(levelEditorPage, "MOVE TO", fileX + 23, 230, Muted);
        itemWaveLabel.Width = 50;
        itemWaveLabel.FontScale = .58f;
        itemWaveBack = Action(levelEditorPage, "<", fileX, 227, 20, () => MoveEditorPieceToWave(-1), height: 23);
        itemWaveNext = Action(levelEditorPage, ">", fileX + 76, 227, 20, () => MoveEditorPieceToWave(1), height: 23);
        editorClear = Action(levelEditorPage, "CLEAR", fileX, 316, 46, () => ApplyEditorTool(editor.ClearAll), height: 24);
        editorFlip = Action(levelEditorPage, "FLIP", fileX + 50, 316, 46, () => ApplyEditorTool(editor.FlipSelected), height: 24);
        mirrorLeft = Action(levelEditorPage, "<", fileX, 346, 20, () => ApplyEditorTool(() => editor.MirrorTerrain(true)), height: 23);
        mirrorLabel = SidePanelText(levelEditorPage, "MIRROR", fileX + 25, 349, Mint);
        mirrorLabel.Width = 48;
        mirrorRight = Action(levelEditorPage, ">", fileX + 76, 346, 20, () => ApplyEditorTool(() => editor.MirrorTerrain(false)), height: 23);
        editorStatus = SidePanelText(levelEditorPage, "", fileX, 375, Amber);
        editorStatus.MaxNumberOfLines = 4;
        editorStatus.IsTruncatingWithEllipsisOnLastLine = true;
        Action(levelEditorPage, "BACK", fileX, 438, buttonWidth,
            () => LeaveEditor(() => flow.OpenSubmenu(MainSubmenu.Tools)), height: 30);
    }

    private static void PlaceButton(Button button, int x, int y, int width)
    {
        button.X = x;
        button.Y = y;
        button.Width = width;
    }

    public void OpenLevelPicker(Action<LevelFile> choose)
    {
        editorPicker = false;
        pickerNewLevel.IsVisible = pickerNewWorld.IsVisible = false;
        levelChosen = choose;
        showDiagnostics = showSpawn = false;
        try
        {
            availableLevels = LevelFiles.List();
            pickerMode.IsEnabled = true;
            SetPickerMode(false);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            worldLevels = availableLevels = Array.Empty<LevelFile>();
            levelWorlds = Array.Empty<string>();
            pickerWorld.Text = pickerLevel.Text = pickerContents.Text = "";
            pickerSelect.IsEnabled = worldBack.IsEnabled = worldNext.IsEnabled = levelBack.IsEnabled = levelNext.IsEnabled = false;
            pickerStatus.Text = "Could not read level folders.";
            pickerMode.IsEnabled = false;
            PaintPreview(pickerTexture, Array.Empty<ArenaPiece>(), false);
            Console.Error.WriteLine(failure.Message);
        }
    }

    private void SetPickerMode(bool pvp)
    {
        pickerPvP = pvp;
        pickerMode.Text = pvp ? "PvP" : "PvE";
        levelWorlds = availableLevels.Where(f => f.PvP == pvp).Select(f => f.World)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        levelWorldIndex = 0;
        if (levelWorlds.Length != 0)
        {
            MoveWorld(0);
            return;
        }

        worldLevels = Array.Empty<LevelFile>();
        pickerWorld.Text = pickerLevel.Text = pickerContents.Text = "";
        pickerStatus.Text = "No levels";
        PaintPreview(pickerTexture, Array.Empty<ArenaPiece>(), false);
        pickerSelect.IsEnabled = worldBack.IsEnabled = worldNext.IsEnabled = levelBack.IsEnabled = levelNext.IsEnabled = false;
    }

    public void CancelLevelPicker() => levelChosen = null;

    private void MoveWorld(int delta)
    {
        if (levelWorlds.Length == 0)
            return;
        levelWorldIndex = Math.Clamp(levelWorldIndex + delta, 0, levelWorlds.Length - 1);
        string world = levelWorlds[levelWorldIndex];
        pickerWorld.Text = world;
        worldBack.IsEnabled = levelWorldIndex > 0;
        worldNext.IsEnabled = levelWorldIndex + 1 < levelWorlds.Length;
        worldLevels = availableLevels.Where(f => f.PvP == pickerPvP && f.World == world).ToArray();
        worldLevelIndex = 0;
        MoveLevel(0);
    }

    private void MoveLevel(int delta)
    {
        if (worldLevels.Length == 0)
            return;
        worldLevelIndex = Math.Clamp(worldLevelIndex + delta, 0, worldLevels.Length - 1);
        var level = worldLevels[worldLevelIndex];
        pickerLevel.Text = level.Name;
        levelBack.IsEnabled = worldLevelIndex > 0;
        levelNext.IsEnabled = worldLevelIndex + 1 < worldLevels.Length;
        pickerSelect.IsEnabled = level.Arena != null;
        pickerStatus.Text = level.Problem ?? "";
        var pieces = level.Arena == null ? Array.Empty<ArenaPiece>() : level.Arena.Pieces.ToArray();
        pickerContents.Text = string.Join("\n", pieces.GroupBy(piece => piece.Kind).OrderBy(group => group.Key)
            .Select(group => ArenaDefinition.IsEnemySpawn(group.Key)
                ? $"{BrushNames[(int)group.Key]} x{group.Count()}"
                : BrushNames[(int)group.Key]));
        if (level.Arena is { WavesEnabled: true, WaveCount: > 1 } arena)
            pickerContents.Text += $"\n{arena.WaveCount} waves";
        PaintPreview(pickerTexture, pieces, false);
    }

    private void ConfirmLevel()
    {
        var choose = levelChosen;
        if (choose == null || worldLevels.Length == 0 || worldLevels[worldLevelIndex].Arena == null)
            return;
        CancelLevelPicker();
        choose(worldLevels[worldLevelIndex]);
    }

    private void OpenEditor()
    {
        OpenLevelPicker(EditLevel);
        editorPicker = true;
        pickerNewLevel.IsVisible = pickerNewWorld.IsVisible = true;
    }

    private void EditLevel(LevelFile file)
    {
        editor = new LevelEditor(file);
        priorEditorMouse = Mouse.GetState();
        strokeStart = strokeEnd = null;
        discardArmed = false;
        editorStatus.Text = "";
        SelectGroup(0);
        selecting = true;
        RefreshEditor();
    }

    private bool CanLeaveEditor()
    {
        if (editor.Dirty && !discardArmed)
        {
            discardArmed = true;
            editorStatus.Text = "Unsaved. Save or press again to discard.";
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
            var levels = LevelFiles.List();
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
                new(ArenaPieceKind.Player1, 55, 100, 1, 1),
                new(ArenaPieceKind.Player2, 265, 100, 1, 1)
            }, pickerPvP);
            CancelLevelPicker();
            EditLevel(new LevelFile(world, $"{world}-{next}", arena));
            editorStatus.Text = "New arena. Save to add it.";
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
            editorStatus.Text = "Saved.";
            RefreshEditor();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException)
        {
            editorStatus.Text = failure.Message;
        }
    }

    private void UndoEditor()
    {
        editor.Undo();
        EditorChanged();
    }

    private void EditorChanged()
    {
        discardArmed = false;
        editorStatus.Text = "";
        RefreshEditor();
    }

    private void ApplyEditorTool(Action apply)
    {
        try
        {
            apply();
            EditorChanged();
        }
        catch (ArgumentException failure)
        {
            editorStatus.Text = failure.Message;
        }
    }

    private void MoveEditorPieceToWave(int delta)
    {
        editor.AdjustWave(delta);
        EditorChanged();
    }

    private void PlaytestDraft(CoopLobby flow)
    {
        try
        {
            var draft = editor.File with { Arena = editor.Validate(), Problem = null };
            flow.OpenPractice(playground: true, level: draft);
            editorPlaytest = true;
            strokeStart = strokeEnd = null;
        }
        catch (ArgumentException failure)
        {
            editorStatus.Text = failure.Message;
        }
    }

    private void SelectGroup(int group)
    {
        editorGroup = group;
        if (group == ToolsGroup)
        {
            selecting = true;
            RefreshEditor();
            return;
        }
        var kind = Enumerable.Range(0, brushes.Length).Select(i => (ArenaPieceKind)i)
            .First(kind => BrushGroup(kind) == group);
        SelectBrush(kind);
    }

    private void SelectBrush(ArenaPieceKind kind)
    {
        brush = kind;
        selecting = discardArmed = false;
        RefreshEditor();
    }

    private void SetTravel(int delta)
    {
        if (selecting)
            editor.AdjustTravel(delta);
        else
            travel = Math.Clamp(travel + delta, 10, 160);
        EditorChanged();
    }

    private void RefreshEditor()
    {
        editorName.Text = $"{editor.File.Group}\n{editor.File.Name}{(editor.Dirty ? " *" : "")}";
        undoLevel.IsEnabled = editor.CanUndo;
        redoLevel.IsEnabled = editor.CanRedo;
        ButtonTint(selectTool, selecting ? PixelUiTheme.Primary : PixelUiTheme.Button);
        for (int i = 0; i < editorGroups.Length; i++)
            ButtonTint(editorGroups[i], i == editorGroup ? PixelUiTheme.Primary : PixelUiTheme.Button);
        for (int i = 0; i < brushes.Length; i++)
        {
            brushes[i].IsVisible = BrushGroup((ArenaPieceKind)i) == editorGroup;
            ButtonTint(brushes[i], !selecting && i == (int)brush ? PixelUiTheme.Primary : PixelUiTheme.Button);
        }
        editorClear.IsVisible = editorFlip.IsVisible = mirrorLeft.IsVisible = mirrorRight.IsVisible =
            mirrorLabel.Visible = editorGroup == ToolsGroup;
        var selected = editor.Selected;
        editorClear.IsEnabled = editor.Pieces.Count > 0;
        editorFlip.IsEnabled = selected is { } flippable && ArenaDefinition.CanFlip(flippable.Kind);
        mirrorLeft.IsEnabled = mirrorRight.IsEnabled = editor.Pieces.Any(p => ArenaDefinition.IsTerrain(p.Kind));
        editorProperties.Text = selected is { } p
            ? $"{BrushNames[(int)p.Kind]}\nX {p.Bounds.X}  Y {p.Bounds.Y}\nW {p.Bounds.Width}  H {p.Bounds.Height}"
            : "No selection";
        editorWaveToggle.IsVisible = editor.File.PvP;
        editorWaveToggle.Text = editor.WavesEnabled ? "WAVES ON" : "WAVES OFF";
        waveBack.IsVisible = waveNext.IsVisible = waveLabel.Visible = editor.WavesEnabled;
        waveLabel.Text = $"WAVE {editor.Wave + 1}";
        waveBack.IsEnabled = editor.Wave > 0;
        waveNext.IsEnabled = editor.Wave < ArenaDefinition.MaxWaves - 1;
        bool wavePiece = selected is { } item && ArenaDefinition.IsWavePiece(item.Kind);
        if (wavePiece)
            editorProperties.Text += $"\nWave {editor.Wave + 1}";
        if (selected is { } spawn && ArenaDefinition.IsSpawn(spawn.Kind))
            editorProperties.Text += spawn.SpawnFacing < 0 ? "\nFaces left" : "\nFaces right";
        itemWaveBack.IsVisible = itemWaveNext.IsVisible = itemWaveLabel.Visible = selecting && wavePiece && editor.WavesEnabled;
        itemWaveBack.IsEnabled = waveBack.IsEnabled;
        itemWaveNext.IsEnabled = waveNext.IsEnabled;
        crusherTrigger.IsVisible = selected is { Kind: ArenaPieceKind.Crusher };
        if (crusherTrigger.IsVisible)
        {
            editorProperties.Text += "\nTrigger";
            crusherTrigger.Text = selected.Value.Trigger.ToString().ToUpperInvariant();
        }
        bool moving = selecting ? selected is { } piece && ArenaDefinition.HasTravel(piece.Kind) : ArenaDefinition.HasTravel(brush);
        travelBack.IsVisible = travelNext.IsVisible = travelLabel.Visible = moving;
        travelLabel.Text = $"{(selecting ? selected?.Travel ?? 0 : travel)} px";
        editorHelp.Text = selecting ? "Click to select.\nDrag to move." : "";
        PaintPreview(editorTexture, editor.Pieces.Where(editor.IsVisible), true);
    }

    private void UpdateEditorPointer(bool active)
    {
        var mouse = Mouse.GetState();
        if (!EditingLevel || !active)
        {
            strokeStart = strokeEnd = null;
            priorEditorMouse = mouse;
            return;
        }
        bool inside = editorArena.Contains(mouse.X, mouse.Y);
        if (editorArena.Width == 0 || editorArena.Height == 0)
            return;
        var point = new Point(
            (int)Math.Floor((mouse.X - editorArena.X) * (double)CoopWorld.Width / editorArena.Width),
            (int)Math.Floor((mouse.Y - editorArena.Y) * (double)CoopWorld.Height / editorArena.Height));
        var cell = new Point(Math.Clamp(point.X, 0, CoopWorld.Width - 1) / 10 * 10,
            Math.Clamp(point.Y, 0, CoopWorld.Height - 1) / 10 * 10);
        if (inside && priorEditorMouse.LeftButton == ButtonState.Released && mouse.LeftButton == ButtonState.Pressed)
        {
            if (selecting)
                editor.Select(point);
            if (!selecting || editor.Selected != null)
                strokeStart = strokeEnd = cell;
            RefreshEditor();
        }
        else if (strokeStart is { } start)
        {
            if (mouse.LeftButton == ButtonState.Released)
            {
                if (selecting)
                    editor.MoveSelected(cell - start);
                else
                    editor.Place(brush, start, cell, travel);
                strokeStart = strokeEnd = null;
                EditorChanged();
            }
            else if (strokeEnd != cell)
            {
                strokeEnd = cell;
                RefreshEditor();
            }
        }
        if (inside && priorEditorMouse.RightButton == ButtonState.Released && mouse.RightButton == ButtonState.Pressed)
        {
            editor.Erase(point);
            EditorChanged();
        }
        priorEditorMouse = mouse;
    }

    private void PaintPreview(Texture2D texture, IEnumerable<ArenaPiece> pieces, bool grid)
    {
        Array.Fill(previewPixels, new Color(19, 16, 32));
        foreach (var piece in pieces)
        {
            var r = piece.Bounds;
            var color = piece.Kind switch
            {
                ArenaPieceKind.Solid => new Color(89, 76, 109),
                ArenaPieceKind.OneWay => new Color(66, 148, 161),
                ArenaPieceKind.Falling => new Color(190, 121, 70),
                ArenaPieceKind.Breakable => new Color(163, 105, 195),
                ArenaPieceKind.MovingX or ArenaPieceKind.MovingY => new Color(80, 127, 179),
                ArenaPieceKind.MoonGlass => ArenaView.MoonGlassColor,
                ArenaPieceKind.Crusher => ArenaView.CrusherColor,
                ArenaPieceKind.JumpPad => new Color(114, 210, 122),
                ArenaPieceKind.Wings => Color.PaleGoldenrod,
                ArenaPieceKind.Player1 => Mint,
                ArenaPieceKind.Player3 => ArenaView.ActorColor(2),
                ArenaPieceKind.Player4 => ArenaView.ActorColor(3),
                ArenaPieceKind.Archer => ArenaView.ActorColor(CoopWorld.GroundEnemy),
                ArenaPieceKind.Flyer => ArenaView.ActorColor(CoopWorld.FirstFlyer, ArenaPieceKind.Flyer),
                ArenaPieceKind.Flying5 => ArenaView.ActorColor(CoopWorld.Flying5, ArenaPieceKind.Flying5),
                _ => Amber
            };
            if (ArenaDefinition.IsSpawn(piece.Kind))
            {
                var (width, height) = ArenaDefinition.IsEnemySpawn(piece.Kind)
                    ? ArenaDefinition.EnemySpawnSize(piece.Kind) : (7, 17);
                Fill(r.X - width / 2, r.Y - height, width, height, color);
                Fill(r.X + (piece.SpawnFacing < 0 ? -2 : 1), r.Y - height + 2, 2, 2, new Color(35, 24, 49));
                continue;
            }
            if (piece.Travel != 0)
                Fill(r.X, r.Y, r.Width + (piece.Kind == ArenaPieceKind.MovingX ? piece.Travel : 0),
                    r.Height + (ArenaDefinition.HasVerticalTravel(piece.Kind) ? piece.Travel : 0), color * .45f);
            r = piece.StartBounds;
            Fill(r.X, r.Y, r.Width, r.Height, color);
        }
        if (grid)
        {
            for (int y = 0; y < CoopWorld.Height; y++)
                for (int x = 0; x < CoopWorld.Width; x++)
                    if (x % CoopWorld.TileSize == 0 || y % CoopWorld.TileSize == 0)
                    {
                        int index = y * CoopWorld.Width + x;
                        previewPixels[index] = Color.Lerp(previewPixels[index], new Color(121, 106, 147), .35f);
                    }
            var selection = selecting && strokeStart is { } origin && strokeEnd is { } current
                ? editor.PreviewSelection(current - origin) : editor.Selected;
            if (selection is { } selected)
            {
                var r = selected.StartBounds;
                if (ArenaDefinition.IsSpawn(selected.Kind))
                {
                    var (width, height) = ArenaDefinition.IsEnemySpawn(selected.Kind)
                        ? ArenaDefinition.EnemySpawnSize(selected.Kind) : (7, 17);
                    r = new ArenaRect(r.X - width / 2, r.Y - height, width, height);
                }
                Fill(r.X, r.Y, r.Width, 1, Color.White);
                Fill(r.X, r.Bottom - 1, r.Width, 1, Color.White);
                Fill(r.X, r.Y, 1, r.Height, Color.White);
                Fill(r.Right - 1, r.Y, 1, r.Height, Color.White);
            }
            if (!selecting && strokeStart is { } start && strokeEnd is { } end)
            {
                int x = Math.Min(start.X, end.X), y = Math.Min(start.Y, end.Y);
                int w = Math.Abs(start.X - end.X) + 10, h = Math.Abs(start.Y - end.Y) + 10;
                Fill(x, y, w, 1, Color.White);
                Fill(x, y + h - 1, w, 1, Color.White);
                Fill(x, y, 1, h, Color.White);
                Fill(x + w - 1, y, 1, h, Color.White);
            }
        }
        texture.SetData(previewPixels);
    }

    private void Fill(int x, int y, int width, int height, Color color)
    {
        for (int row = Math.Max(0, y); row < Math.Min(CoopWorld.Height, y + height); row++)
        {
            int left = Math.Max(0, x);
            int right = Math.Min(CoopWorld.Width, x + width);
            if (right > left)
                Array.Fill(previewPixels, color, row * CoopWorld.Width + left, right - left);
        }
    }
}
