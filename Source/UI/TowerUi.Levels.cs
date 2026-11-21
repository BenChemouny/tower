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
    private const int GridWidth = 400, GridHeight = 300;
    private const int GridX = (CanvasWidth - GridWidth) / 2, GridY = 117;
    private const int RightColumn = CanvasWidth - 180;
    private ContainerRuntime levelPicker, levelEditorPage;
    private Rectangle editorArena;
    private readonly List<FrameworkElement> levelControls = new(), editorControls = new();
    private Action<LevelFile> levelChosen;
    private LevelFile[] availableLevels = Array.Empty<LevelFile>();
    private LevelFile[] worldLevels = Array.Empty<LevelFile>();
    private string[] levelWorlds = Array.Empty<string>();
    private int levelWorldIndex, worldLevelIndex;
    private Button steamLevel, udpLevel;
    private TextRuntime pickerWorld, pickerLevel, pickerStatus, editorName, editorStatus, travelLabel, editorHelp;
    private Button pickerSelect, worldBack, worldNext, levelBack, levelNext, undoLevel, travelBack, travelNext;
    private Button[] brushes;
    private Texture2D pickerTexture, editorTexture;
    private readonly Color[] previewPixels = new Color[CoopWorld.Width * CoopWorld.Height];
    private LevelEditor editor;
    private ArenaPieceKind brush = ArenaPieceKind.Solid;
    private int travel = 40;
    private Point? strokeStart, strokeEnd;
    private MouseState priorEditorMouse;
    private bool discardArmed;
    private const string EditorHint = "Drag to size.\nRight-click\nto erase.";
    private static readonly string[] BrushNames =
    {
        "SOLID", "ONE-WAY", "FALLING", "BREAKABLE", "MOVE X", "MOVE Y", "JUMP PAD", "WINGS", "P1 SPAWN", "P2 SPAWN"
    };

    public bool LevelScreenActive => levelChosen != null || editor != null;
    public bool EditingLevel => editor != null && levelChosen == null;
    public Texture2D EditorPreview => editorTexture;

    private void CreateLevelScreens(Game1 game, CoopLobby flow)
    {
        levelPicker = Page(CanvasWidth);
        levelEditorPage = Layer();
        levelEditorPage.Width = CanvasWidth;
        pickerTexture = new Texture2D(game.GraphicsDevice, CoopWorld.Width, CoopWorld.Height);
        editorTexture = new Texture2D(game.GraphicsDevice, CoopWorld.Width, CoopWorld.Height);

        Header(levelPicker, "SELECT LEVEL", "Choose a world and arena");
        AddGrid(levelPicker, pickerTexture);
        pickerWorld = Label(levelPicker, "", 36, 132, Mint);
        pickerLevel = Label(levelPicker, "", RightColumn, 132, Mint);
        worldBack = Action(levelPicker, "< WORLD", 36, 158, 144, () => MoveWorld(-1), height: 34);
        worldNext = Action(levelPicker, "WORLD >", 36, 203, 144, () => MoveWorld(1), height: 34);
        levelBack = Action(levelPicker, "< LEVEL", RightColumn, 158, 144, () => MoveLevel(-1), height: 34);
        levelNext = Action(levelPicker, "LEVEL >", RightColumn, 203, 144, () => MoveLevel(1), height: 34);
        pickerStatus = LevelStatus(levelPicker, 426);
        pickerSelect = Action(levelPicker, "SELECT", RightColumn, 314, 144, ConfirmLevel);
        Action(levelPicker, "BACK", 36, 422, 144, CancelLevelPicker);

        OverlayFrame(levelEditorPage, 0, 0, SideWidth, Height);
        OverlayFrame(levelEditorPage, RightPanel, 0, SideWidth, Height);
        const int inset = 8, buttonWidth = SideWidth - inset * 2;
        const int fileX = RightPanel + inset;
        Label(levelEditorPage, "TERRAIN", inset, 12, Mint);
        Label(levelEditorPage, "LEVEL FILE", fileX, 12, Mint);
        editorName = Label(levelEditorPage, "", fileX, 40, Mint);
        editorName.Width = buttonWidth;
        editorName.WidthUnits = DimensionUnitType.Absolute;
        editorName.MaxNumberOfLines = 2;
        editorName.IsTruncatingWithEllipsisOnLastLine = true;

        brushes = new Button[BrushNames.Length];
        for (int i = 0; i < brushes.Length; i++)
        {
            var kind = (ArenaPieceKind)i;
            brushes[i] = Action(levelEditorPage, BrushNames[i], inset, 42 + i * 30, buttonWidth,
                () => SelectBrush(kind), height: 27);
        }
        travelBack = Action(levelEditorPage, "-", inset, 351, 22, () => SetTravel(-10), height: 25);
        travelLabel = Label(levelEditorPage, "", 33, 353, Muted);
        travelNext = Action(levelEditorPage, "+", SideWidth - inset - 22, 351, 22,
            () => SetTravel(10), height: 25);
        editorHelp = Label(levelEditorPage, EditorHint, inset, 393, Muted);
        editorHelp.Width = buttonWidth;
        editorHelp.WidthUnits = DimensionUnitType.Absolute;

        Action(levelEditorPage, "SAVE", fileX, 103, buttonWidth, SaveEditor, height: 30);
        undoLevel = Action(levelEditorPage, "UNDO", fileX, 143, buttonWidth, UndoEditor, height: 30);
        Action(levelEditorPage, "OPEN", fileX, 183, buttonWidth, () => LeaveEditor(OpenEditor), height: 30);
        Action(levelEditorPage, "NEW LEVEL", fileX, 223, buttonWidth, () => NewEditorFile(false), height: 30);
        Action(levelEditorPage, "NEW WORLD", fileX, 263, buttonWidth, () => NewEditorFile(true), height: 30);
        editorStatus = Label(levelEditorPage, "", fileX, 309, Amber);
        editorStatus.Width = buttonWidth;
        editorStatus.WidthUnits = DimensionUnitType.Absolute;
        editorStatus.MaxNumberOfLines = 6;
        editorStatus.IsTruncatingWithEllipsisOnLastLine = true;
        Action(levelEditorPage, "BACK", fileX, 438, buttonWidth,
            () => LeaveEditor(() => flow.OpenSubmenu(MainSubmenu.Tools)), height: 30);
    }

    private TextRuntime LevelStatus(ContainerRuntime page, int y)
    {
        var status = ConnectionLabel(page, y);
        status.X = GridX;
        status.Width = GridWidth;
        return status;
    }

    private static SpriteRuntime AddGrid(ContainerRuntime page, Texture2D texture)
    {
        var grid = new SpriteRuntime { X = GridX, Y = GridY, Width = GridWidth,
            Height = GridHeight, Texture = texture, WidthUnits = DimensionUnitType.Absolute,
            HeightUnits = DimensionUnitType.Absolute };
        page.Children.Add(grid);
        return grid;
    }

    private static void PlaceButton(Button button, int x, int y, int width)
    {
        button.X = x;
        button.Y = y;
        button.Width = width;
    }

    public void OpenLevelPicker(Action<LevelFile> choose)
    {
        levelChosen = choose;
        showDiagnostics = showSpawn = false;
        try
        {
            availableLevels = LevelFiles.List();
            levelWorlds = availableLevels.Select(f => f.World).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            levelWorldIndex = 0;
            MoveWorld(0);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            worldLevels = availableLevels = Array.Empty<LevelFile>();
            levelWorlds = Array.Empty<string>();
            pickerWorld.Text = pickerLevel.Text = "";
            pickerSelect.IsEnabled = worldBack.IsEnabled = worldNext.IsEnabled = levelBack.IsEnabled = levelNext.IsEnabled = false;
            pickerStatus.Text = "Could not read level folders.";
            PaintPreview(pickerTexture, Array.Empty<ArenaPiece>(), false);
            Console.Error.WriteLine(failure.Message);
        }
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
        worldLevels = availableLevels.Where(f => f.World == world).ToArray();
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
        PaintPreview(pickerTexture, level.Arena == null ? Array.Empty<ArenaPiece>() : level.Arena.Pieces.ToArray(), false);
    }

    private void ConfirmLevel()
    {
        var choose = levelChosen;
        if (choose == null || worldLevels.Length == 0 || worldLevels[worldLevelIndex].Arena == null)
            return;
        CancelLevelPicker();
        choose(worldLevels[worldLevelIndex]);
    }

    private void OpenEditor() => OpenLevelPicker(EditLevel);

    private void EditLevel(LevelFile file)
    {
        editor = new LevelEditor(file);
        priorEditorMouse = Mouse.GetState();
        strokeStart = strokeEnd = null;
        discardArmed = false;
        editorStatus.Text = "";
        SelectBrush(brush);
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
        if (!CanLeaveEditor())
            return;
        try
        {
            var levels = LevelFiles.List();
            string world = editor.File.World;
            if (newWorld)
            {
                int nextWorld = 1;
                while (levels.Any(f => f.World == $"world{nextWorld}"))
                    nextWorld++;
                world = $"world{nextWorld}";
            }
            int next = 1;
            while (levels.Any(f => f.World == world && f.Name == $"{world}-{next}"))
                next++;
            var arena = new ArenaDefinition(new ArenaPiece[]
            {
                new(ArenaPieceKind.Player1, 55, 100, 1, 1),
                new(ArenaPieceKind.Player2, 265, 100, 1, 1)
            });
            EditLevel(new LevelFile(world, $"{world}-{next}", arena));
            editorStatus.Text = "New arena. Save to add it.";
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            editorStatus.Text = "Could not read level folders.";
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

    private void SelectBrush(ArenaPieceKind kind)
    {
        brush = kind;
        discardArmed = false;
        for (int i = 0; i < brushes.Length; i++)
            ButtonTint(brushes[i], i == (int)brush ? PixelUiTheme.Primary : PixelUiTheme.Button);
        editorHelp.Text = kind == ArenaPieceKind.JumpPad ? "Click a platform top." :
            kind is ArenaPieceKind.Player1 or ArenaPieceKind.Player2 ? "Click for feet position." :
            EditorHint;
        SetTravel(0);
    }

    private void SetTravel(int delta)
    {
        travel = Math.Clamp(travel + delta, 10, 160);
        bool moving = brush is ArenaPieceKind.MovingX or ArenaPieceKind.MovingY;
        travelBack.IsVisible = travelNext.IsVisible = travelLabel.Visible = moving;
        travelBack.IsEnabled = travel > 10;
        travelNext.IsEnabled = travel < 160;
        travelLabel.Text = $"{travel} px";
    }

    private void RefreshEditor()
    {
        editorName.Text = $"{editor.File.World}\n{editor.File.Name}{(editor.Dirty ? " *" : "")}";
        undoLevel.IsEnabled = editor.CanUndo;
        PaintPreview(editorTexture, editor.Pieces, true);
    }

    private void UpdateEditorPointer(bool active)
    {
        var mouse = Mouse.GetState();
        if (editor == null || levelChosen != null || !active)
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
            strokeStart = strokeEnd = cell;
            RefreshEditor();
        }
        else if (strokeStart is { } start)
        {
            if (mouse.LeftButton == ButtonState.Released)
            {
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
                ArenaPieceKind.JumpPad => new Color(114, 210, 122),
                ArenaPieceKind.Wings => Color.PaleGoldenrod,
                ArenaPieceKind.Player1 => Mint,
                _ => Amber
            };
            bool marker = piece.Kind is ArenaPieceKind.Player1 or ArenaPieceKind.Player2;
            if (piece.Travel != 0)
                Fill(r.X, r.Y, r.Width + (piece.Kind == ArenaPieceKind.MovingX ? piece.Travel : 0),
                    r.Height + (piece.Kind == ArenaPieceKind.MovingY ? piece.Travel : 0), color * .45f);
            Fill(marker ? r.X - 3 : r.X, marker ? r.Y - 17 : r.Y, marker ? 7 : r.Width, marker ? 17 : r.Height, color);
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
            if (strokeStart is { } start && strokeEnd is { } end)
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
