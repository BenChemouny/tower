using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Tower.Input;
using Tower.Presentation;
using Tower.Session.Configuration;
using DirectionalLight = Tower.Session.Configuration.DirectionalLight;
using Tower.Session.Tools;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class BrushWorkbench : IDisposable
{
    private enum Section { Objects, Environment }
    private enum Tool { Select, Erase, Brush }
    private enum Subject { Background, Ambient, Sun, Point, Area, Local, Ground }
    private enum Gesture { None, Paint, Move, Resize, Travel, LightMove, Radius, LightSize, Sun, Scrub, Timeline, Hand, Track }
    [Flags] private enum Layers { Terrain = 1, Entities = 2, Lighting = 4, All = 7 }
    private sealed record Control(Rectangle Bounds, string Help, Action Click, Action<int> Scrub = null);

    private readonly GraphicsDevice device;
    private readonly LocalControls devices;
    private readonly GameAudio audio;
    private readonly WorkbenchCanvas ui;
    private readonly Action invalidate, save, play, open, back, fullscreen;
    private readonly List<Control> controls = new();
    private ArenaView art;
    private RenderTarget2D thumbnails;
    private LevelEditor model;
    private Section section;
    private Tool tool;
    private Subject subject;
    private ArenaPieceKind brush;
    private GroundStyle groundStyle;
    private Layers layers;
    private Layers? beforeSolo;
    private bool waveSolo, grid, focus, advanced, colorOpen, mapTools, waveTools;
    private LightingView lightView;
    private int localIndex, lightPage, wavePage, defaultDelay, defaultTravel, width, height;
    private int hoverTime, lastScrub, paintDelay;
    private string hover = "", status = "";
    private bool warning;
    private Gesture gesture;
    private Action<int> scrub;
    private MouseState previous;
    private Point pointer, pressed;
    private ArenaPoint at, start, end;
    private ArenaPiece? original;
    private LocalLight initialLight;
    private DirectionalLight initialSun;
    private Rectangle deviceViewport;
    public Rectangle Arena { get; private set; }
    private const int Left = 200, RightWidth = 240, Header = 48, Footer = 26;
    private int Right => width - RightWidth;
    private int Strip => height - 126;
    private int LocalCount => model.Lighting?.Lights?.Length ?? 0;
    private LocalLight Local => localIndex >= 0 && localIndex < LocalCount ? model.Lighting.Lights[localIndex] : null;
    private static readonly LightingScene EmptyScene = new("#101020");
    private static readonly DirectionalLight DefaultSun = new("#99BBDD", -36, -60);
    private static readonly ArenaPieceKind[] Kinds = Enum.GetValues<ArenaPieceKind>();
    private static readonly Color Panel = new(35, 40, 46), PanelDeep = new(26, 30, 35),
        Card = new(48, 54, 61), Edge = new(69, 77, 84), Text = new(231, 234, 237), Muted = new(173, 183, 191),
        Dim = new(129, 144, 153), Accent = new(125, 220, 194), Active = new(48, 80, 76), Warning = new(255, 178, 126);

    public BrushWorkbench(GraphicsDevice device, LocalControls devices, GameAudio audio, Action invalidate, Action save, Action play, Action open, Action back, Action fullscreen)
    {
        this.device = device;
        this.devices = devices;
        this.audio = audio;
        this.invalidate = invalidate;
        this.save = save;
        this.play = play;
        this.open = open;
        this.back = back;
        this.fullscreen = fullscreen;
        ui = new WorkbenchCanvas(device);
    }

    public void Open(LevelEditor editor)
    {
        model = editor;
        section = Section.Objects;
        tool = Tool.Select;
        brush = ArenaPieceKind.SolidBlock;
        groundStyle = default;
        subject = Subject.Background;
        layers = Layers.All;
        beforeSolo = null;
        lightView = LightingView.Final;
        waveSolo = grid = true;
        focus = advanced = colorOpen = mapTools = waveTools = false;
        defaultDelay = lightPage = wavePage = 0;
        defaultTravel = 40;
        localIndex = -1;
        status = "";
        ResetBossWorkspace();
        Resume();
    }

    public void Resume()
    {
        gesture = Gesture.None;
        previous = Mouse.GetState();
        controls.Clear();
        hover = "";
    }

    public void DeviceReset()
    {
        thumbnails?.Dispose();
        thumbnails = null;
    }

    public void Message(string value, bool isWarning = false)
    {
        status = value;
        warning = isWarning;
    }

    public void Layout(int w, int h)
    {
        deviceViewport = new Rectangle(0, 0, w, h);
        ui.Scale = Math.Min(w / 1280f, h / 720f);
        width = (int)MathF.Round(w / ui.Scale);
        height = (int)MathF.Round(h / ui.Scale);
        var available = ui.Pixels(new Rectangle(Left, Header + 37, Right - Left, Strip - Header - 45));
        Arena = ArenaLayout.FitEditorArena(available, focus ? deviceViewport.Center : available.Center);
    }

    public void PrepareArt(ArenaView view)
    {
        art = view;
        if (thumbnails != null) return;
        thumbnails = new RenderTarget2D(device, ArenaView.BrushCell * ArenaView.BrushCount, ArenaView.BrushCell);
        view.DrawBrushAtlas(thumbnails);
    }

    private bool Visible(ArenaPiece p) =>
        (layers & (ArenaDefinition.IsTerrain(p.Kind) ? Layers.Terrain : Layers.Entities)) != 0 &&
        (!waveSolo || model.IsVisible(p));

    public int PickupFrame { get; set; }
    public bool HasAnimatedPreview { get; private set; }

    public void DrawScene(ArenaView view)
    {
        if (bossOpen && preview != null)
        {
            DrawBossScene(view);
            return;
        }
        var pieces = model.Pieces.Where(Visible).ToList();
        ArenaPiece? selected = !focus && section == Section.Objects && model.Selected is { } s && Visible(s) ? s : null;
        if (gesture == Gesture.Paint)
        {
            var placed = model.PreviewPlacement(brush, start, end, defaultTravel, groundStyle);
            if (ArenaDefinition.PlayerSpawnSlot(brush) >= 0) pieces.RemoveAll(p => p.Kind == brush);
            pieces.Add(placed);
            selected = placed;
        }
        bool lit = layers.HasFlag(Layers.Lighting) && lightView != LightingView.Original;
        var lighting = lit ? model.Lighting : null;
        if (waveSolo && lighting?.Lights is { } lights && lights.Any(l => l.OwnerPiece is int i && !model.IsVisible(model.Pieces[i])))
            lighting = lighting with { Lights = lights.Where(l => l.OwnerPiece is not int i || model.IsVisible(model.Pieces[i])).ToArray() };
        HasAnimatedPreview = pieces.Exists(p => p.Kind == ArenaPieceKind.Colossus || view.PickupArt(p.Kind) != null);
        view.DrawLevelPreview(pieces.ToArray(), model.Background, !focus && grid, selected, lighting, lightView,
            PickupFrame, model.BossSettings?.Colossus);
    }

    private void Changed()
    {
        status = "";
        invalidate();
    }

    private void ChangeSection(Section next)
    {
        CancelGesture();
        section = next;
        advanced = colorOpen = false;
        model.Deselect();
        localIndex = -1;
        subject = Subject.Background;
        tool = Tool.Select;
        invalidate();
    }

    private void SetTool(Tool next)
    {
        tool = next;
        advanced = colorOpen = false;
        if (next != Tool.Select) model.Deselect();
        if (section == Section.Environment && next != Tool.Brush && subject is Subject.Point or Subject.Area)
            subject = Subject.Local;
        invalidate();
    }

    private void SelectBrush(ArenaPieceKind kind)
    {
        brush = kind;
        SetTool(Tool.Brush);
        layers |= ArenaDefinition.IsTerrain(kind) ? Layers.Terrain : Layers.Entities;
        beforeSolo = null;
    }

    private void SetWave(int wave)
    {
        model.BrowseWave(wave - model.Wave);
        wavePage = model.Wave / 8;
        invalidate();
    }

    private void SetLayer(Layers layer)
    {
        if (Shift())
        {
            if (beforeSolo.HasValue && layers == layer) { layers = beforeSolo.Value; beforeSolo = null; }
            else { beforeSolo ??= layers; layers = layer; }
        }
        else { beforeSolo = null; layers ^= layer; }
        if (model.Selected is { } piece && !Visible(piece)) model.Deselect();
        invalidate();
    }

    private void History(bool redo)
    {
        CancelGesture();
        if (redo) model.Redo(); else model.Undo();
        if (localIndex >= LocalCount) localIndex = -1;
        wavePage = model.Wave / 8;
        Message(redo ? "Redone" : "Undone");
        if (bossOpen)
        {
            if (model.IsBossLevel) RestartBossPreview();
            else CloseBoss();
        }
        invalidate();
    }

    private void FocusView()
    {
        CancelGesture();
        focus = !focus;
        controls.Clear();
        Layout(deviceViewport.Width, deviceViewport.Height);
        invalidate();
    }

    public bool KeyboardInput(HostInput input)
    {
        bool ctrl = input.Keyboard.IsKeyDown(Keys.LeftControl) || input.Keyboard.IsKeyDown(Keys.RightControl);
        if (input.Pressed(Keys.Escape))
        {
            if (gesture != Gesture.None) CancelGesture();
            else if (focus) FocusView();
            else if (bossOpen && preview?.FullTest == true) RestartBossPreview();
            else if (bossOpen) CloseBoss();
            else if (colorOpen || mapTools || waveTools) colorOpen = mapTools = waveTools = false;
            else back();
        }
        else if (input.Pressed(Keys.Tab)) FocusView();
        else if (input.Pressed(Keys.F11)) fullscreen();
        else if (ctrl && input.Pressed(Keys.Z)) History(Shift());
        else if (ctrl && input.Pressed(Keys.Y)) History(true);
        else if (ctrl && input.Pressed(Keys.S)) { FinishGesture(); save(); }
        else if (bossOpen)
        {
            if (input.Pressed(Keys.P) && !devices.Bound(Keys.P)) ToggleBossPause();
            if (input.Pressed(Keys.OemPeriod) && !devices.Bound(Keys.OemPeriod)) StepBossPreview();
        }
        else if (input.Pressed(Keys.G)) { grid = !grid; invalidate(); }
        else if (input.Pressed(Keys.V)) SetTool(Tool.Select);
        else if (input.Pressed(Keys.E)) SetTool(Tool.Erase);
        else if (input.Pressed(Keys.B) && section == Section.Objects) SelectBrush(brush);
        return true;
    }

    private static bool Shift() => Keyboard.GetState().IsKeyDown(Keys.LeftShift) || Keyboard.GetState().IsKeyDown(Keys.RightShift);
    private static string Name(ArenaPieceKind kind) => (int)kind < TowerUi.BrushNames.Length ? TowerUi.BrushNames[(int)kind] : kind.ToString();
    private static string BackdropName(ArenaBackdrop bg) => bg switch
    {
        ArenaBackdrop.CumulusBlue => "Cumulus Blue", ArenaBackdrop.CrescentDrift => "Crescent Drift",
        ArenaBackdrop.LancetChapel => "Lancet Chapel", _ => bg.ToString()
    };
    public void Dispose()
    {
        DeviceReset();
        ui.Dispose();
    }
}
