using System;
using Microsoft.Xna.Framework;
using Tower.Simulation;
using static Tower.Simulation.CoopWorld;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private void DrawOuroboros(CoopWorld w, ArenaDisplay display)
    {
        if (w.Parts.IsEmpty || w.Parts[0].Role != PartRole.Segment) return;
        int beat = (w.ActionTick - w.Parts[0].Start) % 120;
        bool open = beat >= 75;
        if (display != ArenaDisplay.Hitboxes)
        {
            // The eight links on the seal follow the moving charge. A missing
            // link remains dark, including after the head crosses the seam.
            Glow(210, 104, 175, 142, open ? Ice : Violet, .23f, false);
            Detail(194, 88, Crest(BossMode.Classic), Color.White);
            for (int k = 0; k < 64; k++)
            {
                int link = k / 8;
                if (link >= w.Parts.Length || w.Parts[link].Health == 0) continue;
                float a = k * MathF.Tau / 64 - MathF.PI / 2;
                int px = 210 + (int)(MathF.Sin(a) * 29), py = 104 - (int)(MathF.Cos(a) * 29);
                var color = link == beat / 15 ? (open ? Ice : Brass) : Violet * .42f;
                if (k % 8 == 0) Box(px - 1, py - 1, 3, 3, color);
                else Box(px, py, 1, 1, color);
            }
        }
        for (int i = w.Parts.Length - 1; i >= 0; i--)
        {
            var part = w.Parts[i];
            if (part.Health <= 0) continue;
            var r = w.PartRect(i);
            if (i > 0 && w.Parts[i - 1].Health > 0 && display != ArenaDisplay.Hitboxes)
            {
                var other = w.PartRect(i - 1).Center;
                int dx = FixedMath.Difference(r.Center.X * Scale, other.X * Scale, Width) / Scale;
                int dy = FixedMath.Difference(r.Center.Y * Scale, other.Y * Scale, Height) / Scale;
                for (int j = 1; j <= 6; j++)
                {
                    int x = FixedMath.Wrap(r.Center.X + dx * j / 7, Width);
                    int y = FixedMath.Wrap(r.Center.Y + dy * j / 7, Height);
                    Box(x - 2, y - 2, 5, 5, new Color(48, 34, 59));
                    Box(x - 1, y - 2, 3, 3, j % 2 == 0 ? new Color(113, 79, 73) : Brass);
                }
            }
            var stage = HazardStage.Inactive;
            foreach (var h in w.Hazards)
                if (h.Part == i + 1 && w.StageOf(h) != HazardStage.Inactive) stage = w.StageOf(h);
            bool active = stage == HazardStage.Active, charging = stage == HazardStage.Warning;
            bool weak = i == 0 ? open : i is 3 or 6 or 7;
            var light = active ? Violet : charging ? Brass : weak ? Ice : new Color(164, 153, 181);
            int index = i == 0 ? 5 : active ? 2 : charging ? 1 : weak ? 4 : i is 2 or 5 ? 3 : 0;
            Glow(r.Center.X, r.Center.Y, 26, 26, light, active || weak ? .42f : .14f);
            bool left = i == 0 && w.Parts.Length > 1 &&
                FixedMath.Difference(w.PartRect(1).Center.X * Scale, r.Center.X * Scale, Width) < 0;
            for (int y = FixedMath.Wrap(r.Top + 13, Height) - 13 + Height; y > -r.Height - 14; y -= Height)
            for (int x = FixedMath.Wrap(r.Left + 14, Width) - 14 + Width; x > -r.Width - 14; x -= Width)
            {
                if (x >= Width + 14 || y >= Height + 13) continue;
                if (display != ArenaDisplay.Sprites)
                    Outline(new Vector2(x, y), 0, 0, r.Width, r.Height, light);
                if (display == ArenaDisplay.Hitboxes) continue;
                if (i == 0)
                {
                    Detail(x - 7, y - 11, new Rectangle(open ? 32 : 0, 64, 32, 32), Color.White, left);
                    int snout = x + (left ? -4 : 21);
                    if (open)
                        for (int j = 0; j < 3; j++)
                            Box(snout + (left ? -1 : 1) * (j * 3 + beat % 3), y + 8 - j, 2, 1, Ice);
                }
                else
                {
                    if (i == w.Parts.Length - 1)
                        Detail(x - 13, y - 11, new Rectangle(64, 64, 28, 32), Color.White);
                    Detail(x, y, new Rectangle(index * 24, 36, 18, 10), Color.White);
                }
                Box(x + 1, y, 16, 1, light);
                if (part.Health == 1)
                    for (int k = 0; k < 7; k++) Box(x + 6 + k % 3, y + 2 + k, 2, 1, Color.Black);
            }
        }
    }
}
