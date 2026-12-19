using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Presentation;
using Tower.Session.Configuration;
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
        var replay = replayBrowser.Visible ? replayBrowserPanel.Preview : null;
        if (replay == null && !editing && (!levelPicker.Visible || !DebugPicker)) return;
        int frame = (int)(elapsed.Ticks / (100 * TimeSpan.TicksPerMillisecond) % ArenaView.PickupFrames);
        bool advanced = workbench.PickupFrame != frame;
        workbench.PickupFrame = frame;
        if (!previewDirty && previewWasEditor == editing && !(editing && advanced && workbench.HasAnimatedPreview))
            return;
        if (editing) workbench.PrepareArt(view);
        var level = editing ? editor.File : worldLevels.Length > 0 ? worldLevels[worldLevelIndex] : null;
        var device = levelPreview.GraphicsDevice;
        device.SetRenderTarget(levelPreview);
        if (replay != null)
        {
            // Practice recordings contain geometry and equipment but no cosmetic loadout.
            var previous = view.PlayerLooks[0];
            view.PlayerLooks[0] = new PlayerAppearance(0, replay.UsesChakram(0) ? 2 : replay.UsesPeltast(0) ? 1 : 0);
            try
            {
                view.Render(replay, 0, false, null, Matrix.Identity, ArenaDisplay.Sprites, null,
                    replayBrowserPanel.Effects, null, ArenaBackdrop.CumulusBlue);
            }
            finally { view.PlayerLooks[0] = previous; }
        }
        else if (editing)
            workbench.DrawScene(view);
        else
            view.DrawLevelPreview(level?.Arena?.Pieces.ToArray() ?? Array.Empty<ArenaPiece>(),
                level?.Arena == null ? null : level.Background, false, null, level?.Lighting, hands: level?.Arena?.BossSettings?.Colossus);
        device.SetRenderTarget(null);
        previewWasEditor = editing;
        previewDirty = false;
    }
}
