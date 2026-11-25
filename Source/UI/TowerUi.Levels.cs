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
        "SOLID", "ONE-WAY", "FALLING", "BREAKABLE", "MOVE X", "MOVE Y", "JUMP PAD", "WINGS", "P1 SPAWN", "P2 SPAWN", "ARCHER", "FLYER", "FLYING5"
    };

    public bool LevelScreenActive => levelChosen != null || editor != null;
    public bool EditingLevel => editor != null && levelChosen == null;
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
            X = SideWidth, Y = 0,
            Width = CanvasWidth - 2 * SideWidth, Height = Height, Texture = pickerTexture,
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

        OverlayFrame(levelPicker, RightPanel, 0, SideWidth, Height);
        var contentsTitle = SidePanelText(levelPicker, "LEVEL INFO", RightPanel + inset, 20, Mint);
        contentsTitle.FontScale = .85f;
        pickerContents = SidePanelText(levelPicker, "", RightPanel + inset, 54, Ink);
        pickerContents.FontScale = .8f;

        OverlayFrame(levelEditorPage, 0, 0, SideWidth, Height);
        OverlayFrame(levelEditorPage, RightPanel, 0, SideWidth, Height);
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
            bool enemy = ArenaDefinition.IsEnemySpawn(kind);
            int y = enemy ? 354 + (i - (int)ArenaPieceKind.Archer) * 27 : 42 + i * 30;
            brushes[i] = Action(levelEditorPage, BrushNames[i], enemy ? fileX : inset, y, buttonWidth,
                () => SelectBrush(kind), height: enemy ? 24 : 27);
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
        editorStatus.FontScale = .7f;
        editorStatus.MaxNumberOfLines = 3;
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

    private void OpenEditor() => OpenLevelPicker(EditLevel);

    private void EditLevel(LevelFile file)
    {
        editor = new LevelEditor(file);
        priorEditorMouse = Mouse.GetState();
        strokeStart = strokeEnd = null;
        discardArmed = false;
        editorStatus.Text = "";
        for (int i = (int)ArenaPieceKind.Archer; i < brushes.Length; i++)
            brushes[i].IsVisible = !file.PvP;
        SelectBrush(file.PvP && ArenaDefinition.IsEnemySpawn(brush) ? ArenaPieceKind.Solid : brush);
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
                while (levels.Any(f => f.PvP == editor.File.PvP && f.World == $"world{nextWorld}"))
                    nextWorld++;
                world = $"world{nextWorld}";
            }
            int next = 1;
            while (levels.Any(f => f.PvP == editor.File.PvP && f.World == world && f.Name == $"{world}-{next}"))
                next++;
            var arena = new ArenaDefinition(new ArenaPiece[]
            {
                new(ArenaPieceKind.Player1, 55, 100, 1, 1),
                new(ArenaPieceKind.Player2, 265, 100, 1, 1)
            }, editor.File.PvP);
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
            kind is ArenaPieceKind.Player1 or ArenaPieceKind.Player2 || ArenaDefinition.IsEnemySpawn(kind) ? "Click for feet position." :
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
        editorName.Text = $"{editor.File.Group}\n{editor.File.Name}{(editor.Dirty ? " *" : "")}";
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
                ArenaPieceKind.Archer => ArenaView.ActorColor(CoopWorld.GroundEnemy),
                ArenaPieceKind.Flyer => ArenaView.ActorColor(CoopWorld.FirstFlyer),
                ArenaPieceKind.Flying5 => ArenaView.ActorColor(CoopWorld.Flying5),
                _ => Amber
            };
            bool marker = piece.Kind is ArenaPieceKind.Player1 or ArenaPieceKind.Player2;
            if (ArenaDefinition.IsEnemySpawn(piece.Kind))
            {
                var (width, height) = ArenaDefinition.EnemySpawnSize(piece.Kind);
                Fill(r.X - width / 2, r.Y - height, width, height, color);
                continue;
            }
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
