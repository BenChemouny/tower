using System;
using Microsoft.Xna.Framework;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class BrushWorkbench
{
    private int handGrip;
    private bool EditingPaths => !directing && model.HasColossus && bossPage == 3 && preview?.FullTest != true;

    // The first two handles set origins. The other two resize the shared solid and
    // set the common landing plane. Hit testing uses the same device-pixel fit as terrain.
    private static ArenaPoint Grip(ColossusSettings c, int grip) => grip switch
    {
        0 => new(c.LeftX, c.HomeY),
        1 => new(c.RightX, c.HomeY),
        2 => new(c.LeftX + c.Width, c.HomeY + c.Height),
        _ => new(c.RightX + c.Width / 2, c.FloorY)
    };

    private void DrawHandPaths()
    {
        var c = model.BossSettings.Colossus;
        foreach (int x in new[] { c.LeftX, c.RightX })
        {
            var a = OnScreen(new ArenaPoint(x, c.HomeY));
            var b = OnScreen(new ArenaPoint(x + c.Width, c.HomeY + c.Height));
            var foot = OnScreen(new ArenaPoint(x, c.FloorY));
            ui.Border(new Rectangle((int)a.X, (int)a.Y, (int)(b.X - a.X), (int)(b.Y - a.Y)), Accent);
            ArenaLine(new ArenaPoint(x + c.Width / 2, c.HomeY + c.Height), new ArenaPoint(x + c.Width / 2, c.FloorY));
            Fill((int)foot.X, (int)foot.Y - 1, (int)(b.X - a.X), 2, Gold);
        }
        for (int i = 0; i < 4; i++)
        {
            var g = OnScreen(Grip(c, i));
            var r = new Rectangle((int)g.X - 6, (int)g.Y - 6, 13, 13);
            ui.Fill(r, PanelDeep);
            ui.Border(r, i == 3 ? Gold : Accent);
            Fill(r.X + 4, r.Y + 4, 5, 5, i == 3 ? Gold : Accent);
        }
    }

    private void BeginHandDrag()
    {
        for (int i = 3; i >= 0; i--)
        {
            var g = OnScreen(Grip(model.BossSettings.Colossus, i));
            if (Math.Abs(g.X - pointer.X) > 9 || Math.Abs(g.Y - pointer.Y) > 9) continue;
            handGrip = i;
            start = at;
            beforeBossScrub = BossValues;
            if (preview != null) preview.Paused = true;
            model.BeginGesture();
            gesture = Gesture.Hand;
            return;
        }
    }

    private void DragHand(ArenaPoint delta)
    {
        var c = beforeBossScrub.Settings.Colossus;
        var next = handGrip switch
        {
            0 => c with { LeftX = c.LeftX + delta.X, HomeY = c.HomeY + delta.Y },
            1 => c with { RightX = c.RightX + delta.X, HomeY = c.HomeY + delta.Y },
            2 => c with { Width = Math.Clamp(c.Width + delta.X, 24, 96), Height = Math.Clamp(c.Height + delta.Y, 10, 48) },
            _ => c with { FloorY = c.FloorY + delta.Y }
        };
        ChangeBossField(beforeBossScrub.WithGuardian(next));
    }
}
