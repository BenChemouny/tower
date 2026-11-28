using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Presentation;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class TowerUi
{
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
                ArenaPieceKind.BellEye => ArenaView.ActorColor(CoopWorld.BellEye, ArenaPieceKind.BellEye),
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
