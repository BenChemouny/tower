using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Tower.Presentation;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class BrushWorkbench
{
    private bool inspectingAttachment;
    private int attachmentPage;
    private bool EditingAttachment => section == Section.Objects && inspectingAttachment && model.Selection >= 0 && Local?.OwnerPiece == model.Selection;
    private void EditAttachment(int index)
    {
        localIndex = index;
        attachmentPage = model.Lighting.Lights.Take(index).Count(l => l.OwnerPiece == model.Selection);
        tool = Tool.Select;
        layers |= Layers.Lighting;
        subject = Subject.Local;
        inspectingAttachment = true;
        colorOpen = advanced = false;
        invalidate();
    }

    private void DrawInspector()
    {
        int x = Right + 15, y = 64;
        Label("INSPECTOR", x, y, 10, Muted, true);
        bool env = section == Section.Environment;
        var selected = model.Selected;
        var kind = selected?.Kind ?? brush;
        bool attachment = EditingAttachment;
        if (!attachment) inspectingAttachment = false;
        string title = env || attachment ? subject switch
        {
            Subject.Ground => "Ground lighting", Subject.Background => "Background", Subject.Ambient => "Ambient light", Subject.Sun => "Directional light",
            Subject.Point => "Place point light", Subject.Area => "Place area light",
            _ => Local == null ? "Local lights" : LightType(Local) + " " + (localIndex + 1)
        } : selected.HasValue || tool == Tool.Brush ? Name(kind) : "No selection";
        Label(title, x, y + 24, 20, Text, true);
        string subtitle = attachment ? "Attached to " + Name(kind) : env ? "Environment" : selected.HasValue ? "Selected object" : tool == Tool.Brush ? "Brush settings" : "Selection tool";
        Label(subtitle, x, y + 51, 13, Muted);
        y += 81;
        Fill(x, y - 6, RightWidth - 30, 1, Edge);
        if (attachment)
        {
            InspectorButton(ref y, "Back to object", () => { inspectingAttachment = false; advanced = true; colorOpen = false; });
            DrawLightInspector(ref y);
            return;
        }
        if (env) { DrawLightInspector(ref y); return; }
        if (!selected.HasValue && tool != Tool.Brush)
        {
            Label("Choose a brush or select an", x, y + 5, 14, Muted);
            Label("object in the arena.", x, y + 25, 14, Muted);
            return;
        }
        bool placed = selected.HasValue;
        var p = selected.GetValueOrDefault();
        var sample = new Rectangle(x, y + 1, 60, 47);
        ui.Fill(sample, PanelDeep);
        Sprite(kind, sample, selected?.GroundStyle);
        if (placed)
        {
            Label("Position", x + 72, y + 2, 12, Muted);
            Label($"X  {p.StartBounds.X}     Y  {p.StartBounds.Y}", x + 72, y + 22, 14, Text);
        }
        else Label("Ready to place", x + 72, y + 15, 14, Text);
        y += 62;
        if (kind == ArenaPieceKind.SolidBlock)
            DrawGroundStyles(ref y, selected?.GroundStyle);
        if (ArenaDefinition.IsWavePiece(kind) && model.WavesEnabled)
            Field(ref y, "Wave", (placed ? p.Wave : model.Wave) + 1, "", v =>
            {
                if (placed && model.Selected is { } sel) { model.AdjustWave(v - 1 - sel.Wave); wavePage = model.Wave / 8; }
                else SetWave(v - 1);
                Changed();
            }, 1, ArenaDefinition.MaxWaves);
        if (ArenaDefinition.IsEnemySpawn(kind))
            Field(ref y, "Spawn delay", placed ? p.SpawnDelayTicks : defaultDelay, "ticks", v =>
            {
                if (placed) model.SetSpawnDelay(v); else defaultDelay = v;
                Changed();
            }, 0, ArenaDefinition.MaxSpawnDelayTicks, display: Seconds(placed ? p.SpawnDelayTicks : defaultDelay), help: "Delay after the wave intro");
        if (ArenaDefinition.HasTravel(kind))
            Field(ref y, "Travel", placed ? p.Travel : defaultTravel, "px", v =>
            {
                if (placed && model.Selected is { } sel) model.AdjustTravel(v - sel.Travel); else defaultTravel = v;
                Changed();
            }, 1, placed ? 420 : 160);
        if (placed && kind == ArenaPieceKind.BellEye && (model.IsBossLevel || model.HasPrototype) &&
            (p.Boss != BossMode.Bell || model.Pieces.Count(b => b.Boss != BossMode.Classic) > 1))
            InspectorButton(ref y, "Encounter    " + (p.Boss == BossMode.Bell ? "Boss" : p.Boss.ToString()), () => { model.CycleBoss(); Changed(); });
        if (placed && model.HasPrototype && (p.Boss is BossMode.Trial or BossMode.Hand || kind is ArenaPieceKind.VerticalPlatform or ArenaPieceKind.FallingPlatform))
            Field(ref y, "Boss link", p.BossLink, "", v => { model.SetBossLink(v); Changed(); },
                0, ArenaDefinition.MaxBossLink, display: p.BossLink == 0 ? "None" : p.BossLink.ToString(),
                help: "Match a boss, vertical hand and falling bridge by number");
        if (placed && model.CanToggleBossPart)
        {
            string role = kind == ArenaPieceKind.VerticalPlatform ? "hand" : "bridge";
            InspectorButton(ref y, p.BossLink == 0 ? "Link as boss " + role : "Detach boss " + role,
                () => MapAction(model.ToggleBossPart));
        }
        if (placed && ArenaDefinition.CanFlip(kind))
        {
            string facing = ArenaDefinition.IsSpawn(kind) ? (p.SpawnFacing < 0 ? "Left" : "Right") : (p.Flipped ? "Far" : "Near");
            InspectorButton(ref y, (ArenaDefinition.IsSpawn(kind) ? "Facing" : "Start end") + "    " + facing,
                () => { model.FlipSelected(); Changed(); });
        }
        if (placed)
        {
            Disclosure(ref y, "Advanced");
            if (advanced)
            {
                Button(x, y, 101, 24, "+ Point light", "Attach a point light", () => EditAttachment(model.AttachLight(false)));
                Button(x + 106, y, 103, 24, "+ Area light", "Attach an area light", () => EditAttachment(model.AttachLight(true)));
                y += 29;
                var attached = Enumerable.Range(0, LocalCount).Where(i => model.Lighting.Lights[i].OwnerPiece == model.Selection).ToArray();
                if (attached.Length > 0)
                {
                    attachmentPage = Math.Clamp(attachmentPage, 0, attached.Length - 1);
                    int index = attached[attachmentPage];
                    Button(x, y, 24, 24, "‹", "Previous attachment", () => attachmentPage--, enabled: attachmentPage > 0);
                    Button(x + 28, y, 153, 24, $"{LightType(model.Lighting.Lights[index])}  {attachmentPage + 1}/{attached.Length}",
                        "Edit attached light", () => EditAttachment(index));
                    Button(x + 185, y, 24, 24, "›", "Next attachment", () => attachmentPage++, enabled: attachmentPage + 1 < attached.Length);
                    y += 29;
                }
                Field(ref y, "Position X", p.Bounds.X, "px", v => MoveAxis(v, true), 0, 419);
                Field(ref y, "Position Y", p.Bounds.Y, "px", v => MoveAxis(v, false), 0, 239);
                if (ArenaDefinition.IsTerrain(kind))
                {
                    Field(ref y, "Width", p.Bounds.Width, "px", v => { model.ResizeSelected(v, p.Bounds.Height); Changed(); }, 1, 420);
                    if (kind != ArenaPieceKind.OneWayPlatform)
                        Field(ref y, "Height", p.Bounds.Height, "px", v => { model.ResizeSelected(p.Bounds.Width, v); Changed(); }, 1, 240);
                }
                if (kind == ArenaPieceKind.GateLantern)
                    Field(ref y, "Mount platform", (p.MountSlot ?? -1) + 1, "", v => { model.SetLanternMount(v == 0 ? null : v - 1); Changed(); },
                        0, model.Pieces.Count(item => ArenaDefinition.IsDynamic(item.Kind)), display: p.MountSlot is int slot ? (slot + 1).ToString() : "None");
                if (kind == ArenaPieceKind.Crusher) InspectorButton(ref y, "Trigger   " + p.Trigger, () => { model.CycleCrusherTrigger(); Changed(); });
            }
        }
    }

    private static readonly GroundStyle[] GroundStyles = Enum.GetValues<GroundStyle>();

    private void DrawGroundStyles(ref int y, GroundStyle? selected)
    {
        int x = Right + 15;
        bool compact = advanced && selected.HasValue;
        Label("GROUND STYLE", x, y, 10, Muted, true);
        y += 20;
        foreach (var style in GroundStyles)
        {
            string name = style switch
            {
                GroundStyle.BriarKeep => "Briar Keep",
                GroundStyle.RoseWindow => "Rose Window",
                _ => style.ToString()
            };
            bool active = style == (selected ?? groundStyle);
            var row = new Rectangle(x, y, compact ? 39 : 209, 32);
            Tile(row, active, name, () =>
            {
                if (selected.HasValue) model.SetGroundStyle(style);
                else groundStyle = style;
                Changed();
            });
            Sprite(ArenaPieceKind.SolidBlock, new Rectangle(x + 2, y, compact ? 35 : 56, 32), style);
            if (compact) x += 42;
            else
            {
                Label(name, x + 64, y + 7, 14, active ? Accent : Text, active);
                y += 36;
            }
        }
        y += compact ? 39 : 5;
    }

    private void MoveAxis(int v, bool horizontal)
    {
        if (model.Selected is not { } p) return;
        model.MoveSelected(horizontal ? new ArenaPoint(v - p.Bounds.X, 0) : new ArenaPoint(0, v - p.Bounds.Y));
        Changed();
    }

    private static string Seconds(int ticks) => $"{ticks / 60f:0.00} s";

    private void Field(ref int y, string name, int value, string unit, Action<int> set, int min, int max, string display = null, string help = null)
    {
        Label(name, Right + 15, y + 4, 13, Text);
        var r = new Rectangle(Right + 115, y, 109, 25);
        Tile(r, false, $"{help ?? name}  ·  Drag horizontally  ·  Shift for fine steps", null, max > min,
            delta => set(Math.Clamp(value + delta, min, max)));
        Label("‹", r.X + 6, y + 2, 16, Muted);
        Center(display ?? (value + (unit.Length == 0 ? "" : " " + unit)), r, 13, Text);
        Label("›", r.Right - 11, y + 2, 16, Muted);
        y += 31;
    }

    private void Disclosure(ref int y, string name)
    {
        InspectorButton(ref y, (advanced ? "–   " : "+   ") + name, () => { advanced = !advanced; colorOpen = false; });
    }

    private void InspectorButton(ref int y, string name, Action action)
    {
        Button(Right + 15, y, 209, 25, name, name, action);
        y += 31;
    }
}
