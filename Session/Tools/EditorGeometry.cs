using Tower.Simulation;

namespace Tower.Session.Tools;

internal static class EditorGeometry
{
    // A lantern stores a one-pixel anchor. Picking and highlighting use its visible footprint.
    public static ArenaRect SelectionBounds(ArenaPiece piece) => piece.Kind == ArenaPieceKind.GateLantern
        ? new ArenaRect(piece.Bounds.X - 4, piece.Bounds.Y - 12, 9, 18)
        : piece.StartBounds;
}
