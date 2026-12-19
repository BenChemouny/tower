using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class BrushWorkbench
{
    private static readonly (string Name, ArenaPieceKind[] Kinds)[] Shelves =
    [
        ("Terrain", [ArenaPieceKind.SolidBlock, ArenaPieceKind.OneWayPlatform, ArenaPieceKind.Glass, ArenaPieceKind.BreakableBlock,
            ArenaPieceKind.FallingPlatform, ArenaPieceKind.HorizontalPlatform, ArenaPieceKind.VerticalPlatform, ArenaPieceKind.Crusher]),
        ("Interactives", [ArenaPieceKind.JumpPad, ArenaPieceKind.Feather, ArenaPieceKind.Barrier]),
        ("Player starts", [ArenaPieceKind.Player1Spawn, ArenaPieceKind.Player2Spawn, ArenaPieceKind.Player3Spawn, ArenaPieceKind.Player4Spawn]),
        ("Enemies", [ArenaPieceKind.Archer, ArenaPieceKind.ArmorArcher, ArenaPieceKind.FlyingEye]),
        ("Bosses", [ArenaPieceKind.BellEye]),
        ("Props", [ArenaPieceKind.GateLantern])
    ];

    public void Draw()
    {
        controls.Clear();
        if (focus) return;
        Fill(0, 0, width, Header, PanelDeep);
        Fill(0, Header, Left, height - Header - Footer, Panel);
        Fill(Right, Header, RightWidth, height - Header - Footer, Panel);
        Fill(0, height - Footer, width, Footer, PanelDeep);
        Fill(Left, Strip, Right - Left, height - Strip - Footer, PanelDeep);
        Fill(Left - 1, Header, 1, height - Header, Edge);
        Fill(Right, Header, 1, height - Header, Edge);
        Fill(0, Header - 1, width, 1, Edge);
        Fill(0, height - Footer, width, 1, Edge);
        Fill(Left, Strip, Right - Left, 1, Edge);

        // A small crenellated tower marks the app bar without competing with the arena artwork.
        Fill(16, 16, 19, 15, Muted);
        Fill(16, 12, 4, 6, Muted); Fill(24, 12, 4, 6, Muted); Fill(31, 12, 4, 6, Muted);
        Fill(23, 23, 5, 9, PanelDeep);
        Label("Tower", 44, 9, 20, Text, true);
        Label("LEVEL EDITOR", 116, 18, 10, Muted, true);
        Label(model.File.Group + "   /   " + model.File.Name, Left + 14, 14, 15, Text, true);
        int tx = Right - 159;
        Button(tx, 10, 32, 28, "↶", "Undo  ·  Ctrl+Z", () => History(false), enabled: model.CanUndo, icon: "undo");
        Button(tx + 36, 10, 32, 28, "↷", "Redo  ·  Ctrl+Shift+Z", () => History(true), enabled: model.CanRedo, icon: "redo");
        Button(tx + 76, 10, 73, 28, "Open", "Open level picker", open);
        Button(Right + 13, 9, 69, 30, "Save", "Validate and save  ·  Ctrl+S", save);
        bool testing = bossOpen && preview?.FullTest == true;
        Button(Right + 88, 9, 85, 30, testing ? "End test" : "Playtest",
            testing ? "Return to the isolated boss preview" : "Validate and play this draft",
            testing ? () => RestartBossPreview() : play, testing);
        Button(Right + 179, 9, 48, 30, "Exit", "Return to Tools", back);

        DrawBossTabs();
        if (bossOpen)
        {
            DrawBossWorkspace();
            DrawFooter();
            return;
        }

        Button(12, 59, 84, 27, "Brushes", "Object brush library", () => ChangeSection(Section.Objects), section == Section.Objects);
        Button(100, 59, 88, 27, "Environment", "Backdrops and lights", () => ChangeSection(Section.Environment), section == Section.Environment);
        Label(section == Section.Objects ? "Brush library" : "Environment", 14, 96, 20, Text, true);
        Button(13, 126, 84, 28, "Select", "Select and move  ·  V", () => SetTool(Tool.Select), tool == Tool.Select, icon: "select");
        Button(102, 126, 85, 28, "Erase", "Erase  ·  E  ·  Right-click also deletes", () => SetTool(Tool.Erase), tool == Tool.Erase, icon: "erase");
        if (section == Section.Objects) DrawShelves(); else DrawEnvironmentLibrary();
        if (section == Section.Objects && tool == Tool.Brush)
        {
            Label("Active", 141, 561, 12, Muted);
            Sprite(brush, new Rectangle(141, 588, 34, 32));
            ui.Border(new Rectangle(137, 584, 42, 43), Accent);
        }
        DrawMapTools();
        Label("ARENA", Left + 13, Header + 12, 10, Muted, true);
        Label($"420 × 240   ·   {Arena.Width / 420}×", Left + 68, Header + 8, 14, Text);
        Button(Right - 299, Header + 6, 102, 23, lightView switch
        {
            LightingView.Final => "Light · Final", LightingView.Original => "Light · Original", _ => "Light · Map"
        }, "Cycle final, unlit and lighting-only previews", () =>
        {
            lightView = lightView switch { LightingView.Final => LightingView.Original, LightingView.Original => LightingView.LightingOnly, _ => LightingView.Final };
            invalidate();
        });
        Button(Right - 191, Header + 6, 47, 23, "Grid", "Toggle the tile grid  ·  G", () => { grid = !grid; invalidate(); }, grid);
        Button(Right - 138, Header + 6, 62, 23, "Focus", "Hide all panels  ·  Tab", FocusView);
        Button(Right - 70, Header + 6, 59, 23, "Screen", "Toggle fullscreen  ·  F11", fullscreen);
        DrawGizmos();
        DrawInspector();
        DrawLayers();
        DrawWaves();
        DrawFooter();
    }

    private void DrawFooter()
    {
        string state = model.Dirty ? "Modified" : "Saved";
        Label(state, 13, height - 20, 12, model.Dirty ? Accent : Muted, true);
        string hint = status.Length > 0 ? status : bossOpen ? BossHint() : CanvasHint();
        Label(hint, Left + 13, height - 21, 13, warning && status.Length > 0 ? Warning : Text);
        Label("Tab   Focus view", Right + 16, height - 20, 12, Muted);
        if (mapTools) DrawMapMenu();
        if (waveTools && model.WavesEnabled) DrawWaveMenu();
        DrawTooltip();
        ui.End();
    }

    private void DrawShelves()
    {
        int y = 169;
        foreach (var shelf in Shelves)
        {
            bool beside = shelf.Name == "Props";
            if (beside) y -= 86;
            int startX = beside ? 75 : 13;
            Label(shelf.Name, startX + 1, y, 13, Muted, true);
            int row = y + 23;
            for (int i = 0; i < shelf.Kinds.Length; i++)
            {
                var kind = shelf.Kinds[i];
                if (model.HasCollector && kind == ArenaPieceKind.BellEye) kind = ArenaPieceKind.Collector;
                if (model.HasColossus && kind == ArenaPieceKind.BellEye) kind = ArenaPieceKind.Colossus;
                var r = new Rectangle(startX + i % 4 * 45, row + i / 4 * 48, 40, 43);
                Tile(r, tool == Tool.Brush && brush == kind, Name(kind), () => SelectBrush(kind));
                Sprite(kind, r);
                if (kind is ArenaPieceKind.HorizontalPlatform or ArenaPieceKind.VerticalPlatform)
                    Label(kind == ArenaPieceKind.HorizontalPlatform ? "→" : "↓", r.Right - 13, r.Bottom - 14, 11, Text, true);
            }
            y = row + ((shelf.Kinds.Length + 3) / 4) * 48 + 15;
        }
    }

    private void Sprite(ArenaPieceKind kind, Rectangle bounds, GroundStyle? style = null)
    {
        if (thumbnails == null) return;
        int slot = ArenaDefinition.PlayerSpawnSlot(kind);
        if (slot >= 0)
        {
            Center("P" + (slot + 1), bounds, 15, Text, true);
            return;
        }
        var pickup = art.PickupArt(kind);
        var frame = pickup != null ? ArenaView.PickupSource(PickupFrame) :
            kind == ArenaPieceKind.SolidBlock ? ArenaView.GroundFrame(style ?? groundStyle) : ArenaView.BrushFrame(kind);
        float fit = Math.Min((bounds.Width - 6) / (float)frame.Width, (bounds.Height - 8) / (float)frame.Height);
        float scale = Math.Max(1, MathF.Floor(fit * ui.Scale)) / ui.Scale;
        scale = Math.Min(scale, fit);
        int w = Math.Max(1, (int)MathF.Round(frame.Width * scale)), h = Math.Max(1, (int)MathF.Round(frame.Height * scale));
        ui.Art(pickup ?? thumbnails, new Rectangle(bounds.Center.X - w / 2, bounds.Center.Y - h / 2, w, h), frame);
    }

    private void DrawMapTools()
    {
        Button(13, height - Footer - 40, 174, 27, "Map actions  ···", "Mirror terrain, clear pieces, or toggle PvP waves",
            () => { mapTools = !mapTools; waveTools = false; }, mapTools);
    }

    private void DrawMapMenu()
    {
        int y = height - Footer - 156;
        Fill(8, y - 6, 184, 114, PanelDeep);
        ui.Border(new Rectangle(8, y - 6, 184, 114), Edge);
        controls.Add(new Control(new Rectangle(8, y - 6, 184, 114), "", () => mapTools = false));
        Button(14, y, 172, 23, "Mirror left to right", "Mirror left terrain to the right half", () => MapAction(() => model.MirrorTerrain(false)));
        Button(14, y + 27, 172, 23, "Mirror right to left", "Mirror right terrain to the left half", () => MapAction(() => model.MirrorTerrain(true)));
        Button(14, y + 54, 172, 23, "Clear all pieces", "Remove all placed pieces  ·  Undo available", () => MapAction(model.ClearAll));
        Button(14, y + 81, 172, 23, model.WavesEnabled ? "Waves enabled" : "Waves disabled", "Toggle waves for this PvP arena",
            () => MapAction(model.ToggleWaves), enabled: model.File.PvP);
    }

    private void MapAction(Action change)
    {
        mapTools = waveTools = false;
        try { change(); Changed(); }
        catch (ArgumentException e) { Message(e.Message, true); }
    }

    private void DrawWaves()
    {
        int y = Strip + 12;
        Label("Wave timeline", Left + 14, y - 1, 17, Text, true);
        if (!model.WavesEnabled)
        {
            Label("Waves are disabled for this arena", Left + 14, y + 34, 14, Muted);
            return;
        }
        Button(Right - 183, y, 98, 24, waveSolo ? "Solo wave" : "All waves", "Show only this wave or show all waves",
            () => { waveSolo = !waveSolo; if (model.Selected is { } p && !Visible(p)) model.Deselect(); invalidate(); }, waveSolo);
        Button(Right - 80, y, 66, 24, "Reorder", "Move the active wave earlier or later", () => { waveTools = !waveTools; mapTools = false; });
        int x = Left + 14, row = y + 32;
        Button(x, row, 26, 35, "‹", "Previous eight waves", () => wavePage = 0, enabled: wavePage > 0);
        int step = (Right - Left - 92) / 8;
        for (int i = 0; i < 8; i++)
        {
            int wave = wavePage * 8 + i;
            var bounds = new Rectangle(x + 31 + i * step, row, step - 5, 35);
            int count = model.Pieces.Count(p => ArenaDefinition.IsEnemySpawn(p.Kind) && p.Wave == wave);
            Tile(bounds, wave == model.Wave, $"Wave {wave + 1}  ·  {count} enemies", () => SetWave(wave));
            Label($"Wave {wave + 1}", bounds.X + 7, row + 2, 12, wave == model.Wave ? Accent : Text, true);
            Label(count + (count == 1 ? " enemy" : " enemies"), bounds.X + 7, row + 18, 10, Muted);
        }
        Button(Right - 40, row, 26, 35, "›", "Next eight waves", () => wavePage = 1, enabled: wavePage == 0);
    }

    private void DrawWaveMenu()
    {
        int y = Strip - 55;
        Fill(Right - 202, y, 191, 51, PanelDeep);
        ui.Border(new Rectangle(Right - 202, y, 191, 51), Edge);
        Label("Move wave " + (model.Wave + 1), Right - 194, y + 3, 12, Muted);
        void Move(int delta) { model.ReorderWave(delta); wavePage = model.Wave / 8; waveTools = false; Changed(); }
        Button(Right - 195, y + 22, 84, 22, "Earlier", "Swap with the previous wave", () => Move(-1), enabled: model.Wave > 0);
        Button(Right - 105, y + 22, 86, 22, "Later", "Swap with the next wave", () => Move(1), enabled: model.Wave < ArenaDefinition.MaxWaves - 1);
    }

    private void DrawLayers()
    {
        int y = Strip - 50;
        Fill(Right + 1, y, RightWidth - 1, 1, Edge);
        Label("Layers", Right + 14, y + 10, 16, Text, true);
        Label("Shift+click to solo", Right + 112, y + 14, 12, Muted);
        int row = y + 38;
        foreach (var layer in new[] { Layers.Terrain, Layers.Entities, Layers.Lighting })
        {
            bool on = layers.HasFlag(layer);
            var r = new Rectangle(Right + 14, row, RightWidth - 28, 24);
            Tile(r, false, $"{layer} visibility  ·  Shift+click to solo or restore", () => SetLayer(layer));
            Icon("eye", r.X + 7, row + 5, on ? Accent : Dim);
            Label(layer.ToString(), r.X + 31, row + 3, 13, on ? Text : Muted);
            Label(on ? "On" : "Off", r.Right - 28, row + 4, 12, on ? Accent : Dim);
            row += 28;
        }
    }

    private string CanvasHint()
    {
        if (section == Section.Environment)
            return subject is Subject.Point or Subject.Area && tool == Tool.Brush ? "Click to place a light  ·  Right-click to delete" :
                "Drag a light or its handles  ·  Right-click to delete";
        if (tool == Tool.Erase) return "Click to erase  ·  Ctrl+Z to undo";
        if (tool == Tool.Brush && ArenaDefinition.IsEnemySpawn(brush))
            return "Click to place  ·  Drag right for spawn delay  ·  Right-click to delete";
        return tool == Tool.Brush ? "Drag to paint  ·  Right-click to delete" : "Click to select  ·  Drag to move  ·  Right-click to delete";
    }

    private void Label(string value, int x, int y, int size, Color color, bool strong = false) => ui.Text(value, x, y, size, color, strong);
    private void Fill(int x, int y, int w, int h, Color color) => ui.Fill(new Rectangle(x, y, w, h), color);
    private void Center(string value, Rectangle r, int size, Color color, bool strong = false) =>
        ui.Text(value, r.Center.X - ui.Width(value, size, strong) / 2, r.Center.Y - size * .58f, size, color, strong);

    private void Tile(Rectangle r, bool active, string hint, Action click, bool enabled = true, Action<int> drag = null)
    {
        bool hot = enabled && r.Contains(pointer);
        ui.Fill(r, active ? Active : hot ? Edge : enabled ? Card : PanelDeep);
        ui.Border(r, active ? Accent : hot ? Muted : Card);
        if (enabled) controls.Add(new Control(r, hint, click, drag));
    }

    private void Button(int x, int y, int w, int h, string title, string hint, Action click,
        bool active = false, bool enabled = true, string icon = null)
    {
        var r = new Rectangle(x, y, w, h);
        Tile(r, active, hint, click, enabled);
        var ink = active ? Accent : enabled ? Text : Dim;
        if (icon != null)
        {
            Icon(icon, x + (w < 40 ? 8 : 9), y + (h - 16) / 2, ink);
            if (w >= 40) Label(title, x + 31, y + (h - 16) / 2, 13, ink, true);
        }
        else Center(title, r, 13, ink, active);
    }

    private void Icon(string icon, int x, int y, Color color)
    {
        void L(int a, int b, int c, int d) => ui.Line(new Vector2(x + a, y + b), new Vector2(x + c, y + d), color, 1.6f);
        if (icon is "undo" or "redo")
        {
            bool flip = icon == "redo";
            int X(int a) => flip ? 16 - a : a;
            L(X(2), 6, X(7), 1); L(X(2), 6, X(7), 10); L(X(3), 6, X(11), 6);
            L(X(11), 6, X(14), 9); L(X(14), 9, X(14), 14);
        }
        else if (icon == "select") { L(3, 1, 4, 14); L(3, 1, 14, 9); L(14, 9, 8, 9); L(8, 9, 4, 14); }
        else if (icon == "erase") { L(1, 10, 10, 1); L(10, 1, 15, 6); L(15, 6, 7, 14); L(7, 14, 1, 10); L(4, 7, 10, 12); }
        else { L(0, 7, 5, 3); L(5, 3, 10, 3); L(10, 3, 15, 7); L(15, 7, 10, 11); L(10, 11, 5, 11); L(5, 11, 0, 7); Fill(x + 6, y + 5, 4, 4, color); }
    }

    private void DrawTooltip()
    {
        var hot = controls.LastOrDefault(c => c.Bounds.Contains(pointer));
        string hint = hot?.Help ?? "";
        if (!bossOpen && hot == null && Arena.Contains(previous.X, previous.Y))
        {
            hint = FindHandle() switch
            {
                Gesture.Move or Gesture.LightMove => "Drag to move",
                Gesture.Resize or Gesture.LightSize => "Drag to resize",
                Gesture.Travel => "Drag to change travel",
                Gesture.Radius => "Drag to change light radius",
                Gesture.Sun => "Drag to aim the directional light",
                _ => ""
            };
            if (hint.Length == 0 && tool != Tool.Brush)
            {
                if (section == Section.Objects && model.HitTest(at, Visible) is >= 0 and var index)
                {
                    var p = model.Pieces[index];
                    hint = Name(p.Kind) + (ArenaDefinition.IsWavePiece(p.Kind) ? $"  ·  Wave {p.Wave + 1}" : "");
                }
                else if (section == Section.Environment && layers.HasFlag(Layers.Lighting) && LightAt() is >= 0 and var light)
                    hint = $"{LightType(model.Lighting.Lights[light])} {light + 1}";
            }
        }
        if (gesture != Gesture.None) hint = "";
        if (hint != hover) { hover = hint; hoverTime = Environment.TickCount; }
        if (hover.Length == 0 || Environment.TickCount - hoverTime < 330) return;
        int w = (int)Math.Ceiling(ui.Width(hover, 13)) + 18;
        int x = Math.Clamp(pointer.X + 11, 0, Math.Max(0, width - w));
        int y = pointer.Y + 34 < height ? pointer.Y + 15 : pointer.Y - 33;
        Fill(x, y, w, 24, PanelDeep);
        ui.Border(new Rectangle(x, y, w, 24), Muted);
        Label(hover, x + 8, y + 4, 13, Text);
    }
}
