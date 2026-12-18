using System;
using Microsoft.Xna.Framework;
using Tower.Simulation;

namespace Tower.Presentation;

internal sealed partial class ArenaView
{
    private void DrawGifts(CoopWorld world)
    {
        // Derive the burst from the restored tick so a rollback never spawns it twice.
        for (int id = 0; id < world.PlayerCount; id++)
        {
            int t = world.GiftAge(id);
            if (t is < 0 or >= 22 || !world.IsTangible(id)) continue;
            int x = world.Actors[id].X / CoopWorld.Scale, y = world.Actors[id].Y / CoopWorld.Scale - 13;
            var tint = Color.Lerp(Color.White, ActorColor(id), t / 21f);
            int spread = 15 - (22 - t) * (22 - t) / 54;
            for (int dy = -CoopWorld.Height; dy <= CoopWorld.Height; dy += CoopWorld.Height)
            for (int dx = -CoopWorld.Width; dx <= CoopWorld.Width; dx += CoopWorld.Width)
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int px = x + dx + sign * spread, py = y + dy - 5 - t / 2;
                if (px < -3 || px > CoopWorld.Width + 3 || py < -12 || py > CoopWorld.Height + 3) continue;
                int size = t < 8 ? 2 : t < 16 ? 1 : 0;
                Box(px - size, py, size * 2 + 1, 1, tint);
                Box(px, py - size, 1, size * 2 + 1, tint);
                Box(px + sign * 3, py + 9, 1, 2, tint);
            }
        }
        foreach (var body in world.Corpses)
        {
            if (body.Phase != CoopWorld.CorpsePhase.Resting || !world.IsReturnBody(body) || !world.Downed(body.Target)) continue;
            int progress = world.GiveProgress(body.Target);
            int x = body.X / CoopWorld.Scale;
            int y = body.Y / CoopWorld.Scale - 19;
            var color = ActorColor(body.Target);
            for (int dy = -CoopWorld.Height; dy <= CoopWorld.Height; dy += CoopWorld.Height)
            for (int dx = -CoopWorld.Width; dx <= CoopWorld.Width; dx += CoopWorld.Width)
            {
                int cx = x + dx, cy = y + dy;
                if (cx < -14 || cy < -6 || cx >= CoopWorld.Width + 14 || cy >= CoopWorld.Height + 20) continue;
                var ink = new Color(24, 18, 39);
                for (int row = -6; row <= 6; row++)
                {
                    int r = 6 - Math.Abs(row);
                    Box(cx - r, cy + row, 2 * r + 1, 1, ink);
                    if (r < 1) continue;
                    Box(cx - r + 1, cy + row, 2 * r - 1, 1, color);
                    if (r >= 2)
                        Box(cx - r + 2, cy + row, 2 * r - 3, 1,
                            progress * 9 > (4 - row) * world.GiveTicks ? Color.White : ink);
                }
                if (progress > 0)
                {
                    int reach = 11 - 4 * progress / world.GiveTicks;
                    var tint = ActorColor(world.Donor(body.Target));
                    Box(cx - reach - 1, cy - 1, 2, 3, tint);
                    Box(cx + reach, cy - 1, 2, 3, tint);
                }
            }
        }
    }
}
