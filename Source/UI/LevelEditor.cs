using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Tower;

internal sealed class LevelEditor(LevelFile file)
{
    private readonly List<ArenaPiece> pieces = new(file.Arena.Pieces.ToArray());
    private readonly Stack<ArenaPiece[]> undo = new();
    public LevelFile File { get; private set; } = file;
    public IReadOnlyList<ArenaPiece> Pieces => pieces;
    public bool Dirty { get; private set; }

    public void Place(ArenaPieceKind kind, Point start, Point end, int travel)
    {
        int x = Math.Min(start.X, end.X), y = Math.Min(start.Y, end.Y);
        int width = Math.Abs(start.X - end.X) + CoopWorld.TileSize;
        int height = Math.Abs(start.Y - end.Y) + CoopWorld.TileSize;
        if (ArenaDefinition.IsEnemySpawn(kind))
        {
            if (File.PvP)
                return;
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
            case ArenaPieceKind.Archer:
            case ArenaPieceKind.Flyer:
            case ArenaPieceKind.Flying5: x += 5; width = height = 1; break;
        }

        bool horizontal = kind == ArenaPieceKind.MovingX;
        bool moving = horizontal || kind == ArenaPieceKind.MovingY;
        int range = moving ? travel : 0;
        width = Math.Min(width, CoopWorld.Width - (horizontal ? range : 0));
        height = Math.Min(height, CoopWorld.Height - (kind == ArenaPieceKind.MovingY ? range : 0));
        x = Math.Clamp(x, 0, CoopWorld.Width - width - (horizontal ? range : 0));
        y = Math.Clamp(y, 0, CoopWorld.Height - height - (kind == ArenaPieceKind.MovingY ? range : 0));
        Remember();
        if (kind is ArenaPieceKind.Player1 or ArenaPieceKind.Player2)
            pieces.RemoveAll(p => p.Kind == kind);
        pieces.Add(new ArenaPiece(kind, x, y, width, height, range));
    }

    public void Erase(Point point)
    {
        for (int i = pieces.Count - 1; i >= 0; i--)
        {
            var p = pieces[i];
            var r = p.Bounds;
            bool enemy = ArenaDefinition.IsEnemySpawn(p.Kind);
            bool marker = p.Kind is ArenaPieceKind.Player1 or ArenaPieceKind.Player2 || enemy;
            var (width, height) = enemy ? ArenaDefinition.EnemySpawnSize(p.Kind) : (10, 18);
            if (marker ? Math.Abs(point.X - r.X) > width / 2 || point.Y < r.Y - height || point.Y > r.Y + 3
                : point.X < r.Left || point.X >= r.Right || point.Y < r.Top || point.Y >= r.Bottom)
                continue;
            Remember();
            pieces.RemoveAt(i);
            return;
        }
    }

    public bool CanUndo => undo.Count != 0;

    public void Undo()
    {
        if (!undo.TryPop(out var previous))
            return;
        pieces.Clear();
        pieces.AddRange(previous);
        Dirty = true;
    }

    public ArenaDefinition Validate() => new(pieces, File.PvP);

    public string Save()
    {
        var updated = File with { Arena = Validate(), Problem = null };
        string path = LevelFiles.Save(updated);
        File = updated;
        Dirty = false;
        return path;
    }

    private void Remember()
    {
        undo.Push(pieces.ToArray());
        Dirty = true;
    }
}
