using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Session.Configuration;
using Tower.Session.Playback;
using Tower.Session.Tools;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private ArenaPiece[] previewSolids;

    public void DrawLevelPreview(ArenaPiece[] pieces, ArenaBackdrop? backdrop, bool editing, ArenaPiece? selected,
        LightingScene scene, LightingView lightView = LightingView.Final, int pickupFrame = 0, ColossusSettings hands = null)
    {
        var solids = pieces.Where(p => p.Kind == ArenaPieceKind.SolidBlock).ToArray();
        if (solidTerrainArena != null || previewSolids == null || !solids.AsSpan().SequenceEqual(previewSolids))
        {
            BakeGround(solids);
            solidTerrainArena = null;
            previewSolids = solids;
        }

        if (scene != null)
            lightingRenderer.Prepare(scene, solids.Select(p => p.Bounds).ToArray(), previewBlockers: pieces.Where(p => ArenaDefinition.IsDynamic(p.Kind))
                .Select(p => p.StartBounds).ToArray());
        pixel.GraphicsDevice.Clear(new Color(19, 16, 32));
        batch.Begin(samplerState: SamplerState.PointClamp);
        if (backdrop is { } background)
            batch.Draw(backgrounds[(int)background], Vector2.Zero, Color.White);
        if (scene != null && backdrop.HasValue && lightView == LightingView.Final) lightingRenderer.Ground.DrawShadows(batch);
        batch.Draw(solidTerrain, Vector2.Zero, Color.White);
        foreach (var piece in pieces)
        {
            var r = piece.StartBounds;
            if (editing && selected == piece && piece.Travel > 0)
            {
                var path = piece.Bounds;
                Box(path.X, path.Y, path.Width + (piece.Kind == ArenaPieceKind.HorizontalPlatform ? piece.Travel : 0),
                    path.Height + (ArenaDefinition.HasVerticalTravel(piece.Kind) ? piece.Travel : 0), Color.LightSkyBlue * .3f);
            }
            switch (piece.Kind)
            {
                case ArenaPieceKind.OneWayPlatform: DrawOneWay(r); break;
                case ArenaPieceKind.Glass: DrawGlass(r); break;
                case ArenaPieceKind.JumpPad: DrawJumpPad(r, 0); break;
                case ArenaPieceKind.Barrier:
                case ArenaPieceKind.Feather:
                    DrawPickup(PickupArt(piece.Kind), r, pickupFrame);
                    break;
                default:
                    if (ArenaDefinition.IsDynamic(piece.Kind))
                        DrawTiled(r, DynamicArt(piece.Kind));
                    break;
            }
        }

        if (scene != null)
            lightingRenderer.Draw(batch, lightView);
        if (lightView != LightingView.LightingOnly)
            foreach (var p in pieces)
                if (p.Kind == ArenaPieceKind.GateLantern) DrawLantern(p.Bounds.X, p.Bounds.Y);
        if (editing)
        {
            var grid = new Color(140, 154, 163) * .18f;
            for (int x = 0; x < CoopWorld.Width; x += CoopWorld.TileSize)
                Box(x, 0, 1, CoopWorld.Height, grid);
            for (int y = 0; y < CoopWorld.Height; y += CoopWorld.TileSize)
                Box(0, y, CoopWorld.Width, 1, grid);
        }
        foreach (var piece in pieces)
            if (ArenaDefinition.IsSpawn(piece.Kind))
                DrawSpawnPreview(piece, scene != null && lightView == LightingView.Final ? lightingRenderer : null,
                    hands, pickupFrame);
        if (selected is { } selection)
        {
            var r = EditorGeometry.SelectionBounds(selection);
            if (ArenaDefinition.IsSpawn(selection.Kind))
            {
                var (width, height) = ArenaDefinition.IsEnemySpawn(selection.Kind)
                    ? ArenaDefinition.EnemySpawnSize(selection.Kind) : (13, 8);
                r = new ArenaRect(r.X - width / 2, r.Y - height, width, height);
            }
            Box(r.X, r.Y, r.Width, 1, Color.White);
            Box(r.X, r.Bottom - 1, r.Width, 1, Color.White);
            Box(r.X, r.Y, 1, r.Height, Color.White);
            Box(r.Right - 1, r.Y, 1, r.Height, Color.White);
        }
        batch.End();
    }

    private static readonly int[][] SpawnDigits =
    [
        [2, 6, 2, 2, 7], [7, 1, 7, 4, 7], [7, 1, 7, 1, 7], [5, 5, 7, 1, 1]
    ];

    private void DrawSpawnTag(int x, int y, int slot)
    {
        Box(x - 6, y - 8, 13, 8, new Color(29, 36, 42));
        Box(x - 5, y - 1, 11, 1, new Color(153, 193, 186));
        ReadOnlySpan<int> letter = [6, 5, 6, 4, 4];
        for (int row = 0; row < 5; row++)
            for (int col = 0; col < 3; col++)
            {
                int bit = 4 >> col;
                if ((letter[row] & bit) != 0) Box(x - 3 + col, y - 7 + row, 1, 1, Color.White);
                if ((SpawnDigits[slot][row] & bit) != 0) Box(x + 1 + col, y - 7 + row, 1, 1, Color.White);
            }
    }

    public Texture2D BackdropThumbnail(ArenaBackdrop backdrop) => backgrounds[(int)backdrop];

    public const int BrushCell = 44;

    // Frame the neutral pose around the same foot pivot used by DrawSpawnPreview.
    public static Rectangle BrushFrame(ArenaPieceKind kind)
    {
        var frame = kind switch
        {
            ArenaPieceKind.GateLantern => new Rectangle(17, 12, 11, 20),
            ArenaPieceKind.Collector => new Rectangle(1, 1, 42, 42),
            ArenaPieceKind.Colossus => new Rectangle(2, 2, 40, 40),
            ArenaPieceKind.BellEye => new Rectangle(0, 0, 44, 42),
            ArenaPieceKind.FlyingEye => new Rectangle(7, 12, 28, 17),
            ArenaPieceKind.Archer or ArenaPieceKind.ArmorArcher => new Rectangle(12, 13, 21, 20),
            ArenaPieceKind.Barrier or ArenaPieceKind.Feather => new Rectangle(15, 14, 15, 17),
            _ => new Rectangle(11, 16, 22, 12)
        };
        frame.X += (int)kind * BrushCell;
        return frame;
    }

    public static readonly int BrushCount = Enum.GetValues<ArenaPieceKind>().Length + SolidTerrainArt.StyleCount - 1;

    public static Rectangle GroundFrame(GroundStyle style)
    {
        int cell = style == GroundStyle.Kilnwall ? (int)ArenaPieceKind.SolidBlock : BrushCount - SolidTerrainArt.StyleCount + (int)style;
        return new Rectangle(cell * BrushCell + 12, 14, 20, 16);
    }

    public void DrawBrushAtlas(RenderTarget2D atlas)
    {
        var device = pixel.GraphicsDevice;
        device.SetRenderTarget(atlas);
        device.Clear(Color.Transparent);
        using var ground = new Texture2D(device, SolidTerrainArt.AtlasWidth, SolidTerrainArt.AtlasHeight);
        ground.SetData(groundArt);
        batch.Begin(samplerState: SamplerState.PointClamp);
        foreach (var style in Enum.GetValues<GroundStyle>())
        {
            var frame = GroundFrame(style);
            batch.Draw(ground, new Vector2(frame.X, frame.Y - 2), SolidTerrainArt.Cell(style, 2, 0), Color.White);
            batch.Draw(ground, new Vector2(frame.X + 10, frame.Y - 2), SolidTerrainArt.Cell(style, 8, 1), Color.White);
        }
        foreach (var kind in Enum.GetValues<ArenaPieceKind>())
        {
            int x = (int)kind * BrushCell + BrushCell / 2, y = BrushCell / 2;
            var r = new ArenaRect(x - 10, y - 5, 20, 10);
            // The full chain assembly would spill into adjacent brush cells.
            if (kind == ArenaPieceKind.Colossus) DrawSeal(x, y, Color.White);
            else if (ArenaDefinition.IsSpawn(kind))
            {
                int height = ArenaDefinition.IsEnemySpawn(kind) ? ArenaDefinition.EnemySpawnSize(kind).Height : 8;
                DrawSpawnPreview(new ArenaPiece(kind, x, y + height / 2, 1, 1));
            }
            else if (kind == ArenaPieceKind.GateLantern) batch.Draw(gateLantern, new Vector2(x - 4, y - 9), Color.White);
            else if (ArenaDefinition.IsDynamic(kind)) DrawTiled(r, DynamicArt(kind));
            else if (kind == ArenaPieceKind.OneWayPlatform) DrawOneWay(r);
            else if (kind == ArenaPieceKind.Glass) DrawGlass(r);
            else if (kind == ArenaPieceKind.JumpPad) DrawJumpPad(new ArenaRect(r.X, y - 3, 20, 6), 0);
            else if (PickupArt(kind) is { } pickup) DrawPickup(pickup, r, 0);
        }
        batch.End();
        device.SetRenderTarget(null);
    }

    private void DrawSpawnPreview(ArenaPiece piece, ArenaLightingRenderer lights = null, ColossusSettings hands = null,
        int frame = 0)
    {
        var feet = new Vector2(piece.Bounds.X, piece.Bounds.Y);
        var tint = lights?.EntityTint(feet, SampleHeight(piece.Kind)) ?? Color.White;
        int facing = piece.SpawnFacing;
        switch (piece.Kind)
        {
            case ArenaPieceKind.FlyingEye:
                DrawFlyerFrame(feet, 0, facing, tint);
                break;
            case ArenaPieceKind.Collector:
                batch.Draw(oculus, new Vector2(feet.X - 24, feet.Y - 42),
                    new Rectangle(0, 0, 48, 48), tint);
                break;
            case ArenaPieceKind.Colossus:
                batch.Draw(colossus, new Vector2(feet.X - 120, feet.Y - CoopWorld.HeadRadius - 46),
                    new Rectangle(0, 0, 240, 132), tint * .83f);
                int cx = (int)feet.X, cy = (int)feet.Y - CoopWorld.HeadRadius;
                if (hands != null)
                    for (int side = 0; side < 2; side++)
                    {
                        bool right = side == 1;
                        var bounds = new Rectangle(right ? hands.RightX : hands.LeftX, hands.HomeY, hands.Width, hands.Height);
                        DrawHandChain(cx, cy, bounds.Center.ToVector2(), right, 1);
                        DrawFist(bounds, DawnFist.IdleFrame(frame, right), right, tint);
                    }
                DrawSeal(cx, cy, tint);
                break;
            case ArenaPieceKind.BellEye:
                DrawBellEyeFrame(feet, 0, tint, Color.White);
                break;
            case ArenaPieceKind.Archer:
            case ArenaPieceKind.ArmorArcher:
                DrawEnemyArcherFrame(piece.Kind == ArenaPieceKind.ArmorArcher, (0, facing, 1, 0),
                    feet, Vector2.One, tint);
                break;
            default:
                int slot = ArenaDefinition.PlayerSpawnSlot(piece.Kind);
                DrawSpawnTag((int)feet.X, (int)feet.Y, slot);
                break;
        }
    }
}
