using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class BrushWorkbench
{
    private readonly record struct Handle(Gesture Mode, ArenaPoint Position);
    private static ArenaPoint Cell(ArenaPoint p) => new(Math.Clamp(p.X, 0, 419) / 10 * 10, Math.Clamp(p.Y, 0, 239) / 10 * 10);
    private ArenaPoint At(MouseState m) => new((int)Math.Floor((m.X - Arena.X) * 420d / Arena.Width),
        (int)Math.Floor((m.Y - Arena.Y) * 240d / Arena.Height));
    private Vector2 OnScreen(ArenaPoint p) => new((Arena.X + p.X * Arena.Width / 420f) / ui.Scale,
        (Arena.Y + p.Y * Arena.Height / 240f) / ui.Scale);

    public void Update(bool active) => Update(active, Mouse.GetState());

    internal void Update(bool active, MouseState m)
    {
        if (!active || Arena.Width <= 0)
        {
            CancelGesture();
            previous = m;
            return;
        }
        pointer = new Point((int)(m.X / ui.Scale), (int)(m.Y / ui.Scale));
        at = At(m);
        bool inside = Arena.Contains(m.X, m.Y);
        bool left = m.LeftButton == ButtonState.Pressed;
        bool down = left && previous.LeftButton == ButtonState.Released;
        bool right = m.RightButton == ButtonState.Pressed && previous.RightButton == ButtonState.Released;
        previous = m;
        if (bossOpen && gesture == Gesture.None) UpdateBossPreview();
        if (focus) return;
        if (gesture != Gesture.None)
        {
            if (right) { CancelGesture(); return; }
            UpdateGesture();
            if (!left) FinishGesture();
            return;
        }
        if (!bossOpen && right && inside)
        {
            EraseAt();
            return;
        }
        if (!down) return;
        pressed = pointer;
        var control = controls.LastOrDefault(c => c.Bounds.Contains(pointer));
        if (control != null)
        {
            if (control.Scrub != null)
            {
                gesture = Gesture.Scrub;
                if (bossOpen) beforeBossScrub = BossValues;
                model.BeginGesture();
                lastScrub = 0;
                scrub = control.Scrub;
            }
            else control.Click?.Invoke();
            return;
        }
        if (bossOpen)
        {
            if (EditingPaths) BeginHandDrag();
            return;
        }
        if (mapTools || waveTools) { mapTools = waveTools = false; return; }
        if (!inside) return;
        if (tool == Tool.Erase) { EraseAt(); return; }
        var handle = FindHandle();
        if (handle != Gesture.None)
        {
            BeginDrag(handle);
            return;
        }
        if (section == Section.Environment)
        {
            if (!layers.HasFlag(Layers.Lighting)) return;
            if (tool == Tool.Brush && subject is Subject.Point or Subject.Area)
            {
                PlaceLight(at);
                return;
            }
            int index = LightAt();
            if (index >= 0) { PickLocal(index); BeginDrag(Gesture.LightMove); }
            return;
        }
        if (tool == Tool.Select)
        {
            int prev = model.Selection;
            model.Select(at, Visible);
            if (prev != model.Selection) advanced = false;
            if (model.Selected.HasValue) BeginDrag(Gesture.Move);
            invalidate();
        }
        else if (layers.HasFlag(ArenaDefinition.IsTerrain(brush) ? Layers.Terrain : Layers.Entities))
        {
            start = end = Cell(at);
            paintDelay = defaultDelay;
            gesture = Gesture.Paint;
            invalidate();
        }
    }

    private void EraseAt()
    {
        if (EditingAttachment && layers.HasFlag(Layers.Lighting) && LightAt() == localIndex)
        {
            RemoveLocal(localIndex);
        }
        else if (section == Section.Environment)
        {
            if (layers.HasFlag(Layers.Lighting)) RemoveLocal(LightAt());
        }
        else { model.Erase(at, Visible); Changed(); }
    }

    private int LightAt()
    {
        for (int i = LocalCount - 1; i >= 0; i--)
        {
            var l = model.Lighting.Lights[i];
            if (EditingAttachment ? i != localIndex : l.OwnerPiece.HasValue) continue;
            if (Math.Abs(l.X - at.X) <= Math.Max(4, l.Width / 2) && Math.Abs(l.Y - at.Y) <= Math.Max(4, l.Height / 2)) return i;
        }
        return -1;
    }

    private void BeginDrag(Gesture next)
    {
        gesture = next;
        start = at;
        original = model.Selected;
        initialLight = Local;
        initialSun = model.Lighting?.Directional;
        model.BeginGesture();
    }

    private void UpdateGesture()
    {
        var delta = at - start;
        switch (gesture)
        {
            case Gesture.Paint:
                var cell = Cell(at);
                int delay = ArenaDefinition.IsEnemySpawn(brush)
                    ? Math.Clamp(defaultDelay + (pointer.X - pressed.X) / 2, 0, ArenaDefinition.MaxSpawnDelayTicks) : 0;
                if (end != cell || delay != paintDelay) { end = cell; paintDelay = delay; invalidate(); }
                break;
            case Gesture.Hand:
                DragHand(delta);
                break;
            case Gesture.Timeline:
                SeekBossAtPointer();
                break;
            case Gesture.Track:
                scrub((pointer.X - pressed.X) / (Shift() ? 4 : 1));
                break;
            case Gesture.Scrub:
                int steps = (pointer.X - pressed.X) / (Shift() ? 8 : 2);
                if (steps != lastScrub) { scrub(steps); lastScrub = steps; }
                break;
            case Gesture.Move:
                var shift = Shift() ? delta : Cell(at) - Cell(start);
                if (original is { } from && model.Selected is { } now)
                    model.MoveSelected(new ArenaPoint(from.Bounds.X + shift.X - now.Bounds.X, from.Bounds.Y + shift.Y - now.Bounds.Y));
                break;
            case Gesture.Resize:
                if (original is { } resize) model.ResizeSelected(resize.Bounds.Width + delta.X, resize.Bounds.Height + delta.Y);
                break;
            case Gesture.Travel:
                if (original is { } mover && model.Selected is { } current)
                    model.AdjustTravel(mover.Travel + (mover.Kind == ArenaPieceKind.HorizontalPlatform ? delta.X : delta.Y) - current.Travel);
                break;
            case Gesture.LightMove:
                SetLocal(l => l with { X = Math.Clamp(initialLight.X + delta.X, 0, 419), Y = Math.Clamp(initialLight.Y + delta.Y, 0, 239) });
                break;
            case Gesture.Radius:
                int change = initialLight.X + initialLight.Radius < CoopWorld.Width ? delta.X : -delta.X;
                SetLocal(l => l with { Radius = Math.Clamp(initialLight.Radius + change, 1, 120) });
                break;
            case Gesture.LightSize:
                int dx = initialLight.X + initialLight.Width / 2 < 419 ? delta.X : -delta.X;
                int dy = initialLight.Y + initialLight.Height / 2 < 239 ? delta.Y : -delta.Y;
                SetLocal(l => l with { Width = Math.Clamp(initialLight.Width + dx * 2, 2, 420),
                    Height = Math.Clamp(initialLight.Height + dy * 2, 1, 240) });
                break;
            case Gesture.Sun:
                SetSun(s => s with { TowardX = Math.Clamp(initialSun.TowardX + delta.X, -420, 420),
                    TowardY = Math.Clamp(initialSun.TowardY + delta.Y, -240, 240) });
                break;
        }
        if (gesture is Gesture.Move or Gesture.Resize or Gesture.Travel && delta != end) invalidate();
        if (gesture != Gesture.Paint) end = delta;
    }

    public void CancelGesture()
    {
        if (gesture == Gesture.None) return;
        if (gesture == Gesture.Timeline)
        {
            strokeDrag = null;
            SeekBossPreview(timelineStart - preview.Position);
        }
        else if (gesture != Gesture.Paint) model.EndGesture(cancel: true);
        if (bossOpen && gesture is Gesture.Scrub or Gesture.Hand) previewOptions = beforeBossScrub;
        gesture = Gesture.None;
        scrub = null;
        invalidate();
    }

    private void FinishGesture()
    {
        if (gesture == Gesture.None) return;
        if (gesture == Gesture.Timeline)
        {
            strokeDrag = null;
            gesture = Gesture.None;
            return;
        }
        if (gesture == Gesture.Paint)
        {
            model.Place(brush, start, end, defaultTravel, ArenaDefinition.IsEnemySpawn(brush) ? paintDelay : 0, groundStyle);
            // Stay in brush settings so the next swatch never repaints the last stroke.
            if (brush == ArenaPieceKind.SolidBlock) model.Deselect();
        }
        else model.EndGesture();
        gesture = Gesture.None;
        scrub = null;
        Changed();
        if (bossOpen && !directing && beforeBossScrub != BossValues) RestartBossPreview();
    }

    private IEnumerable<Handle> Handles()
    {
        if (tool == Tool.Erase) yield break;
        if (section == Section.Environment || EditingAttachment)
        {
            if (!layers.HasFlag(Layers.Lighting)) yield break;
            if (subject == Subject.Sun && model.Lighting?.Directional is { } sun)
                yield return new Handle(Gesture.Sun, new ArenaPoint(Math.Clamp(210 + sun.TowardX, 2, 417), Math.Clamp(120 + sun.TowardY, 2, 237)));
            if (Local is not { } l) yield break;
            yield return new Handle(Gesture.LightMove, new ArenaPoint(l.X, l.Y));
            int radiusX = l.X + l.Radius < 420 ? l.X + l.Radius : l.X - l.Radius;
            yield return new Handle(Gesture.Radius, new ArenaPoint(radiusX, l.Y));
            if (l.Width > 1 || l.Height > 1)
                yield return new Handle(Gesture.LightSize, new ArenaPoint(Math.Clamp(l.X + (l.X + l.Width / 2 < 419 ? 1 : -1) * l.Width / 2, 0, 419),
                    Math.Clamp(l.Y + (l.Y + l.Height / 2 < 239 ? 1 : -1) * l.Height / 2, 0, 239)));
            yield break;
        }
        if (model.Selected is not { } p || !Visible(p)) yield break;
        var r = p.StartBounds;
        if (ArenaDefinition.HasTravel(p.Kind))
        {
            // The range handle always marks the positive extent, including on a flipped mover.
            var b = p.Bounds;
            yield return new Handle(Gesture.Travel, new ArenaPoint(b.Center.X + (p.Kind == ArenaPieceKind.HorizontalPlatform ? p.Travel : 0),
                b.Center.Y + (ArenaDefinition.HasVerticalTravel(p.Kind) ? p.Travel : 0)));
        }
        if (ArenaDefinition.IsTerrain(p.Kind))
            yield return new Handle(Gesture.Resize, new ArenaPoint(Math.Min(419, r.Right - 1), Math.Min(239, r.Bottom - 1)));
        var move = ArenaDefinition.IsSpawn(p.Kind) ? new ArenaPoint(r.X, Math.Min(239, r.Y + 1)) : r.Center;
        if (p.Flipped && ArenaDefinition.IsMoving(p.Kind)) move = new ArenaPoint(r.Left, r.Top);
        yield return new Handle(Gesture.Move, move);
    }

    private Gesture FindHandle()
    {
        foreach (var h in Handles())
            if (Math.Abs(at.X - h.Position.X) <= 3 && Math.Abs(at.Y - h.Position.Y) <= 3)
                return h.Mode;
        return Gesture.None;
    }

    private void DrawGizmos()
    {
        if ((section == Section.Environment || EditingAttachment) && layers.HasFlag(Layers.Lighting))
        {
            for (int i = 0; i < LocalCount; i++)
            {
                var light = model.Lighting.Lights[i];
                if (EditingAttachment ? i != localIndex : light.OwnerPiece.HasValue) continue;
                var p = OnScreen(new ArenaPoint(light.X, light.Y));
                var r = new Rectangle((int)p.X - 5, (int)p.Y - 5, 11, 11);
                ui.Fill(r, PanelDeep);
                ui.Border(r, i == localIndex ? Accent : Muted);
                Fill(r.X + 3, r.Y + 3, 5, 5, ColorOf(light.Color));
            }
            if (Local is { } l)
            {
                var c = new ArenaPoint(l.X, l.Y);
                for (int i = 0; i < 64; i += 2)
                {
                    ArenaPoint Ring(int n) => new(c.X + (int)MathF.Round(l.Radius * MathF.Cos(n * MathF.Tau / 64)),
                        c.Y + (int)MathF.Round(l.Radius * MathF.Sin(n * MathF.Tau / 64)));
                    ArenaLine(Ring(i), Ring(i + 1));
                }
                if (l.Width > 1 || l.Height > 1)
                {
                    int x = l.X - l.Width / 2, y = l.Y - l.Height / 2;
                    var a = new ArenaPoint(x, y); var b = new ArenaPoint(x + l.Width, y);
                    var c1 = new ArenaPoint(x + l.Width, y + l.Height); var d = new ArenaPoint(x, y + l.Height);
                    ArenaLine(a, b); ArenaLine(b, c1); ArenaLine(c1, d); ArenaLine(d, a);
                }
            }
        }
        foreach (var h in Handles())
        {
            if (h.Mode == Gesture.Travel && model.Selected is { } p) ArenaLine(p.Bounds.Center, h.Position);
            if (h.Mode == Gesture.Sun) ArenaLine(new ArenaPoint(210, 120), h.Position);
            var center = OnScreen(h.Position);
            int x = (int)center.X, y = (int)center.Y;
            Fill(x - 4, y - 4, 9, 9, PanelDeep);
            ui.Border(new Rectangle(x - 4, y - 4, 9, 9), Accent);
            if (h.Mode is Gesture.Move or Gesture.LightMove) { Fill(x - 2, y, 5, 1, Accent); Fill(x, y - 2, 1, 5, Accent); }
            else Fill(x - 1, y - 1, 3, 3, Accent);
        }
        if (gesture == Gesture.Paint && ArenaDefinition.IsEnemySpawn(brush))
        {
            int x = Math.Clamp(pointer.X + 12, Left, Right - 105), y = Math.Clamp(pointer.Y + 10, Header + 37, Strip - 30);
            Fill(x, y, 99, 24, PanelDeep);
            Label("Delay   " + Seconds(paintDelay), x + 7, y + 3, 13, Accent, true);
        }
    }

    private void ArenaLine(ArenaPoint a, ArenaPoint b)
    {
        // Clip before drawing so an edge light's radius never extends over the workbench.
        var from = OnScreen(a); var to = OnScreen(b);
        var min = OnScreen(new ArenaPoint(0, 0)); var max = OnScreen(new ArenaPoint(419, 239));
        var delta = to - from;
        float t0 = 0, t1 = 1;
        bool Clip(float p, float q)
        {
            if (p == 0) return q >= 0;
            float t = q / p;
            if (p < 0) t0 = Math.Max(t0, t); else t1 = Math.Min(t1, t);
            return t0 <= t1;
        }
        if (Clip(-delta.X, from.X - min.X) && Clip(delta.X, max.X - from.X) &&
            Clip(-delta.Y, from.Y - min.Y) && Clip(delta.Y, max.Y - from.Y))
            ui.Line(from + delta * t0, from + delta * t1, Accent);
    }
}
