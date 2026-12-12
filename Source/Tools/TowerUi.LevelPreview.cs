using System;
using Microsoft.Xna.Framework.Graphics;
using Tower.Presentation;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    public void ResetLevelPreview()
    {
        workbench.DeviceReset();
        InvalidateLevelPreview();
    }

    public void InvalidateLevelPreview() => previewDirty = true;

    public void PrepareLevelPreview(ArenaView view, TimeSpan elapsed)
    {
        bool editing = EditingLevel;
        if (!editing && (!levelPicker.Visible || !DebugPicker)) return;
        int frame = (int)(elapsed.Ticks / (100 * TimeSpan.TicksPerMillisecond) % ArenaView.PearlFrames);
        bool advanced = workbench.PearlFrame != frame;
        workbench.PearlFrame = frame;
        if (!previewDirty && previewWasEditor == editing && !(editing && advanced && workbench.HasAnimatedPreview))
            return;
        if (editing) workbench.PrepareArt(view);
        var level = editing ? editor.File : worldLevels.Length > 0 ? worldLevels[worldLevelIndex] : null;
        var device = levelPreview.GraphicsDevice;
        device.SetRenderTarget(levelPreview);
        if (editing)
            workbench.DrawScene(view);
        else
            view.DrawLevelPreview(level?.Arena?.Pieces.ToArray() ?? Array.Empty<ArenaPiece>(),
                level?.Arena == null ? null : level.Background, false, null, level?.Lighting);
        device.SetRenderTarget(null);
        previewWasEditor = editing;
        previewDirty = false;
    }
}
