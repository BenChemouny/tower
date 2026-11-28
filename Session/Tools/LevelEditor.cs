using System;
using System.Collections.Generic;
using System.Linq;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.Session.Tools;

internal sealed class LevelEditor(LevelFile file)
{
    private readonly List<ArenaPiece> pieces = new(file.Arena.Pieces.ToArray());
    private readonly Stack<(ArenaPiece[] Pieces, int Selection, bool Waves)> undo = new(), redo = new();
    public LevelFile File { get; private set; } = file;
    public IReadOnlyList<ArenaPiece> Pieces => pieces;
    public bool WavesEnabled { get; private set; } = file.Arena.WavesEnabled;
    public int Wave { get; private set; }
    public bool Dirty => WavesEnabled != File.Arena.WavesEnabled || !pieces.SequenceEqual(File.Arena.Pieces.ToArray());
    public int Selection { get; private set; } = -1;
    public ArenaPiece? Selected => Selection >= 0 ? pieces[Selection] : null;
    public bool IsVisible(ArenaPiece piece) => !ArenaDefinition.IsWavePiece(piece.Kind) || piece.Wave == Wave;

    public void BrowseWave(int delta)
    {
        Wave = Math.Clamp(Wave + delta, 0, WavesEnabled ? ArenaDefinition.MaxWaves - 1 : 0);
        if (Selected is { } selected && !IsVisible(selected))
            Selection = -1;
    }

    public void ToggleWaves()
    {
        if (!File.PvP)
            return;
        Remember();
        WavesEnabled = !WavesEnabled;
        BrowseWave(0);
    }

    public void Place(ArenaPieceKind kind, ArenaPoint start, ArenaPoint end, int travel)
    {
        int x = Math.Min(start.X, end.X), y = Math.Min(start.Y, end.Y);
        int width = Math.Abs(start.X - end.X) + CoopWorld.TileSize;
        int height = Math.Abs(start.Y - end.Y) + CoopWorld.TileSize;
        if (ArenaDefinition.IsEnemySpawn(kind))
        {
            x = start.X;
            y = start.Y;
        }
        switch (kind)
        {
            case ArenaPieceKind.OneWay: height = CoopWorld.TileSize; break;
            case ArenaPieceKind.JumpPad: width = 20; height = 3; y -= height; break;
            case ArenaPieceKind.Wings: width = 15; height = 14; break;
            case ArenaPieceKind.Player1:
            case ArenaPieceKind.Player2:
            case ArenaPieceKind.Player3:
            case ArenaPieceKind.Player4:
            case ArenaPieceKind.Archer:
            case ArenaPieceKind.Flyer:
            case ArenaPieceKind.BellEye: x += 5; width = height = 1; break;
        }

        bool horizontal = kind == ArenaPieceKind.MovingX;
        bool vertical = ArenaDefinition.HasVerticalTravel(kind);
        bool moving = horizontal || vertical;
        int range = moving ? travel : 0;
        width = Math.Min(width, CoopWorld.Width - (horizontal ? range : 0));
        height = Math.Min(height, CoopWorld.Height - (vertical ? range : 0));
        x = Math.Clamp(x, 0, CoopWorld.Width - width - (horizontal ? range : 0));
        y = Math.Clamp(y, 0, CoopWorld.Height - height - (vertical ? range : 0));
        Remember();
        if (ArenaDefinition.PlayerSpawnSlot(kind) >= 0)
            pieces.RemoveAll(p => p.Kind == kind);
        pieces.Add(new ArenaPiece(kind, x, y, width, height, range, ArenaDefinition.IsWavePiece(kind) ? Wave : 0));
        Selection = pieces.Count - 1;
    }

    private int HitTest(ArenaPoint point)
    {
        for (int i = pieces.Count - 1; i >= 0; i--)
        {
            var p = pieces[i];
            if (!IsVisible(p))
                continue;
            var r = p.StartBounds;
            bool enemy = ArenaDefinition.IsEnemySpawn(p.Kind);
            bool marker = ArenaDefinition.PlayerSpawnSlot(p.Kind) >= 0 || enemy;
            var (width, height) = enemy ? ArenaDefinition.EnemySpawnSize(p.Kind) : (10, 18);
            if (marker ? Math.Abs(point.X - r.X) > width / 2 || point.Y < r.Y - height || point.Y > r.Y + 3
                : point.X < r.Left || point.X >= r.Right || point.Y < r.Top || point.Y >= r.Bottom)
                continue;
            return i;
        }
        return -1;
    }

    public void Select(ArenaPoint point) => Selection = HitTest(point);

    public void Erase(ArenaPoint point)
    {
        int index = HitTest(point);
        if (index < 0)
            return;
        Remember();
        pieces.RemoveAt(index);
        if (Selection == index)
            Selection = -1;
        else if (Selection > index)
            Selection--;
    }

    public void MoveSelected(ArenaPoint delta)
    {
        if (PreviewSelection(delta) is { } piece)
            ReplaceSelected(piece);
    }

    public ArenaPiece? PreviewSelection(ArenaPoint delta)
    {
        if (Selected is not { } p)
            return null;
        var r = p.Bounds;
        int maxX = CoopWorld.Width - (p.Kind == ArenaPieceKind.MovingX ? p.Travel : 0);
        int maxY = CoopWorld.Height - (ArenaDefinition.HasVerticalTravel(p.Kind) ? p.Travel : 0);
        return new ArenaPiece(p.Kind, Math.Clamp(r.X + delta.X, 0, maxX - r.Width),
            Math.Clamp(r.Y + delta.Y, 0, maxY - r.Height), r.Width, r.Height, p.Travel, p.Wave, p.Flipped, p.Trigger);
    }

    public void AdjustWave(int delta)
    {
        if (!WavesEnabled || Selected is not { } p || !ArenaDefinition.IsWavePiece(p.Kind))
            return;
        var r = p.Bounds;
        int destination = Math.Clamp(p.Wave + delta, 0, ArenaDefinition.MaxWaves - 1);
        ReplaceSelected(new ArenaPiece(p.Kind, r.X, r.Y, r.Width, r.Height, p.Travel, destination, p.Flipped));
        Wave = destination;
    }

    public void AdjustTravel(int delta)
    {
        if (Selected is not { } p || !ArenaDefinition.HasTravel(p.Kind))
            return;
        var r = p.Bounds;
        int available = p.Kind == ArenaPieceKind.MovingX ? CoopWorld.Width - r.Right : CoopWorld.Height - r.Bottom;
        ReplaceSelected(new ArenaPiece(p.Kind, r.X, r.Y, r.Width, r.Height,
            Math.Clamp(p.Travel + delta, 1, available), p.Wave, p.Flipped, p.Trigger));
    }

    public void CycleCrusherTrigger()
    {
        if (Selected is not { Kind: ArenaPieceKind.Crusher } crusher)
            return;
        var r = crusher.Bounds;
        var trigger = crusher.Trigger switch
        {
            CrusherTrigger.Both => CrusherTrigger.Bodies,
            CrusherTrigger.Bodies => CrusherTrigger.Arrows,
            _ => CrusherTrigger.Both
        };
        ReplaceSelected(new ArenaPiece(crusher.Kind, r.X, r.Y, r.Width, r.Height, crusher.Travel, trigger: trigger));
    }

    public void ClearAll()
    {
        if (pieces.Count == 0)
            return;
        Remember();
        pieces.Clear();
        Selection = -1;
    }

    public void FlipSelected()
    {
        if (Selected is not { } p || !ArenaDefinition.CanFlip(p.Kind))
            return;
        var r = p.Bounds;
        ReplaceSelected(new ArenaPiece(p.Kind, r.X, r.Y, r.Width, r.Height, p.Travel, p.Wave, !p.Flipped));
    }

    public void MirrorTerrain(bool fromRight)
    {
        int mid = CoopWorld.Width / 2;
        int sourceLeft = fromRight ? mid : 0, sourceRight = sourceLeft + mid;
        var mirrored = new List<ArenaPiece>();
        foreach (var p in pieces)
        {
            if (!ArenaDefinition.IsTerrain(p.Kind))
            {
                mirrored.Add(p);
                continue;
            }

            var r = p.Bounds;
            bool horizontal = p.Kind == ArenaPieceKind.MovingX;
            int left = Math.Max(r.Left, sourceLeft);
            int right = Math.Min(r.Right + (horizontal ? p.Travel : 0), sourceRight);
            int span = right - left;
            if (span <= (horizontal ? 1 : 0))
                continue;

            // Clip at the center seam. For horizontal movers the span includes the whole travel path.
            int width = horizontal ? Math.Min(r.Width, span - 1) : span;
            int travel = horizontal ? span - width : p.Travel;
            mirrored.Add(new ArenaPiece(p.Kind, left, r.Y, width, r.Height, travel, flipped: p.Flipped, trigger: p.Trigger));
            mirrored.Add(new ArenaPiece(p.Kind, CoopWorld.Width - right, r.Y, width, r.Height, travel,
                flipped: horizontal ? !p.Flipped : p.Flipped, trigger: p.Trigger));
        }
        if (pieces.SequenceEqual(mirrored))
            return;
        if (mirrored.Count > ArenaDefinition.PieceCapacity ||
            mirrored.Count(p => ArenaDefinition.IsDynamic(p.Kind)) >
                ArenaDefinition.DynamicCapacity)
            throw new ArgumentException("Mirroring would exceed the arena’s platform limit.");
        Remember();
        pieces.Clear();
        pieces.AddRange(mirrored);
        Selection = -1;
    }

    private void ReplaceSelected(ArenaPiece piece)
    {
        if (pieces[Selection].Equals(piece))
            return;
        Remember();
        pieces[Selection] = piece;
    }

    public bool CanUndo => undo.Count != 0;
    public bool CanRedo => redo.Count != 0;

    public void Undo() => Restore(undo, redo);
    public void Redo() => Restore(redo, undo);

    private void Restore(Stack<(ArenaPiece[] Pieces, int Selection, bool Waves)> from, Stack<(ArenaPiece[] Pieces, int Selection, bool Waves)> to)
    {
        if (!from.TryPop(out var previous))
            return;
        to.Push((pieces.ToArray(), Selection, WavesEnabled));
        pieces.Clear();
        pieces.AddRange(previous.Pieces);
        Selection = previous.Selection;
        WavesEnabled = previous.Waves;
        if (WavesEnabled && Selected is { } selected && ArenaDefinition.IsWavePiece(selected.Kind))
            Wave = selected.Wave;
        BrowseWave(0);
    }

    public ArenaDefinition Validate() => new(pieces, File.PvP, WavesEnabled);

    public string Save()
    {
        var updated = File with { Arena = Validate(), Problem = null };
        string path = LevelFiles.Save(updated);
        File = updated;
        return path;
    }

    private void Remember()
    {
        undo.Push((pieces.ToArray(), Selection, WavesEnabled));
        redo.Clear();
    }
}
