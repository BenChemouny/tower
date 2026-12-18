using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Tower.App;
using Tower.Presentation;
using Tower.Session.Netcode;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private int relaySoundTick = -1, relayRailLift;
    private readonly ArcherLoadout[] relaySlots = new ArcherLoadout[CoopWorld.PlayerCapacity];

    private void RefreshRelay(CoopLobby flow, CoopWorld world)
    {
        if (announcedRun != world.RunStartTick)
        {
            announcedRun = world.RunStartTick;
            relaySoundTick = -1;
            relayRailLift = 0;
            var roster = flow.Party;
            for (int peer = 0; peer < roster.Peers; peer++)
                for (int pad = 0; pad < CoopWorld.PlayerCapacity; pad++)
                {
                    int slot = roster.Actor(peer, pad);
                    if (slot >= 0) relaySlots[slot] = roster.Choice(peer, pad);
                }
        }

        bool crowded = false;
        foreach (var actor in world.Actors[..world.PlayerCount])
            if (actor.Respawn == 0 && actor.Y < 49 * CoopWorld.Scale) crowded = true;
        relayRailLift = Math.Clamp(relayRailLift + (crowded ? 10 : -10), 0, 60);

        // An unconfirmed knockout can still turn into a trade during resimulation.
        if (world.RunEnded && !flow.Session.InPractice && !flow.Session.Match.ResultConfirmed) return;
        int cue = world.RunEnded ? world.RunEndTick : world.RunStartTick + world.RoundIntroTicks;
        if (relaySoundTick == cue || world.Tick < cue + (world.RunEnded ? 26 : 0)) return;
        relaySoundTick = cue;
        audio.Play(world.Phase == CoopWorld.RunPhase.Victory ? "ui-final-wave" :
            !world.RunEnded ? "ui-confirm" : world.RoundWinner < 0 ? "ui-back" : "ui-ready", .26f);
    }

    private void Portrait(int character, int x, int y, int tick, int scale, bool head = false, bool dim = false)
    {
        var frames = portraitFrames[character];
        double elapsed = tick * 1000.0 / 60 % frames.Sum(f => f.Duration.TotalMilliseconds);
        int frame = 0;
        while (frame < frames.Length - 1 && elapsed >= frames[frame].Duration.TotalMilliseconds)
            elapsed -= frames[frame++].Duration.TotalMilliseconds;
        var source = frames[frame].Source;
        if (head)
        {
            // Keep the crop fixed across each idle cycle, including Smith's nod.
            int left = character switch { 0 => 11, 1 => 14, 2 => 13, _ => 12 };
            source = new Rectangle(source.X + left, source.Y + 1, 14, 14);
        }
        glass.Image(archerPortraits[character], source, x, y, dim ? Color.SlateGray : Color.White, scale);
    }

    private string RelayName(int slot) => PlayerAppearance.Characters[relaySlots[slot].Character].Name.ToUpperInvariant();

    private void Crown(int x, int y, int scale)
    {
        // Three stepped points and an inset jewel, on the same grid as the score rail.
        for (int i = -8; i <= 8; i++)
        {
            int h = Math.Abs(Math.Abs(i) - 4) + 2;
            glass.Box(x + i * scale, y - h * scale, scale, (h + 2) * scale, stageGold);
        }
        glass.Box(x - 8 * scale, y + 3 * scale, 17 * scale, scale, stageCream);
        Jewel(x, y, Mint, scale / 2);
    }

    private void Rail(int x, int y, int width)
    {
        glass.Box(x - width, y - 3, width * 2, 6, CrownCanvas.Dark);
        glass.Box(x - width, y - 1, width * 2, 2, stageGold);
        Jewel(x - width, y, stageGold);
        Jewel(x + width, y, stageGold);
    }

    private void RelayArches(CoopWorld w, int t, bool final)
    {
        glass.Box(0, 0, CanvasWidth, Height, CrownCanvas.Dark * (float)(.78 * Quart(t)));
        int cy = final ? 252 : 196;
        int spacing = w.PlayerCount == 2 ? 164 : 103;
        Rail(432, cy - 78, spacing * (w.PlayerCount - 1) + 66);
        if (final)
        {
            Crown(432, 42 - Settle(t, 24), 4);
            glass.Text(RelayName(w.RoundWinner) + " WINS", 432, 90 - Settle(t, 32), stageGold, 2, outline: true);
            glass.Text($"{w.Round} {(w.Round == 1 ? "ROUND" : "ROUNDS")}", 432, 128, stageCream, outline: true);
        }
        else
        {
            glass.Text(w.RunStartTick == 0 ? "LAST ARCHER" : "REMATCH", 432, 52 - Settle(t, 32), stageCream, 2, outline: true);
            glass.Text($"{w.RoundLimit} {(w.RoundLimit == 1 ? "ROUND" : "ROUNDS")}", 432, 354 + Settle(t, 32), Mint, outline: true);
            if (w.PlayerCount == 2)
            {
                glass.Art(new Rectangle(0, 0, 48, 48), 432, cy, Color.White);
                glass.Text("VS", 432, cy, stageGold, 2, outline: true);
            }
        }
        for (int i = 0; i < w.PlayerCount; i++)
        {
            int age = t - i * 2;
            if (age < 0) continue;
            int x = 432 + (2 * i + 1 - w.PlayerCount) * spacing;
            int y = cy + Settle(age, 32);
            var color = ArenaView.ActorColor(i);
            glass.Art(new Rectangle(0, 48, 96, 94), x, y, Color.White);
            glass.Art(new Rectangle(96, 48, 96, 94), x, y, color);
            if (final && w.RoundWinner == i)
            {
                Crown(x, y - 88, 2);
                Spark(x - 62, y - 34, stageGold);
                Spark(x + 62, y - 34, stageGold);
            }
            else Jewel(x, y - 88, color);
            Portrait(relaySlots[i].Character, x, y - 34, t, 2);
            glass.Text($"P{i + 1}  {RelayName(i)}", x, y + 12, color);
            if (final) CountBadge(x, y + 50, w.Points[i], color);
            else glass.Text(PlayerAppearance.Weapons[relaySlots[i].Weapon], x, y + 44, stageCream, small: true);
        }
    }

    private void RoundTally(CoopWorld w, int t)
    {
        int winner = w.RoundWinner;
        glass.Box(0, 0, CanvasWidth, Height, CrownCanvas.Dark * (float)(.84 * Quart(t, 16)));
        glass.Text(winner < 0 ? "DRAW" : RelayName(winner) + " WINS", 432,
            54 - Settle(t, 34), stageCream, 2, outline: true);
        string reward = winner < 0 ? "NO POINT" : $"P{winner + 1} +1";
        glass.Text($"ROUND {w.Round}    /    {reward}", 432, 96, Mint, outline: true);
        if (w.PlayerCount == 2)
        {
            int a = w.Points[0] - (winner == 0 && t < 26 ? 1 : 0);
            int b = w.Points[1] - (winner == 1 && t < 26 ? 1 : 0);
            glass.Text(a == b ? "TIED" : "SCORE", 432, 162, Muted, outline: true);
            glass.Text($"{a} - {b}", 432, 202, Ink, 2, outline: true);
        }
        for (int i = 0; i < w.PlayerCount; i++)
        {
            int x = 432 + (2 * i + 1 - w.PlayerCount) * (w.PlayerCount == 2 ? 164 : 103);
            int y = 178 + Settle(t - i * 2, 32);
            int n = w.Points[i] - (i == winner && t < 26 ? 1 : 0);
            Portrait(relaySlots[i].Character, x, y, t, 3);
            glass.Text($"P{i + 1}  {RelayName(i)}", x, y + 64, ArenaView.ActorColor(i), outline: true);
            Rail(x, y + 112, 84);
            CountBadge(x, y + 112, n, ArenaView.ActorColor(i));
            if (i != winner) continue;
            Spark(x - 66, y, stageGold);
            Spark(x + 66, y, stageGold);
            int dest = x;
            if (t is >= 10 and < 26)
                Jewel(dest, y + 112 - Snap(64 * (1 - Quart(t - 10, 16))), ArenaView.ActorColor(i), 2);
            if (t is >= 26 and < 44) Spark(dest + 16, y + 96, Ink, 2);
        }
    }

    private void DrawRelay(CoopLobby flow, CoopWorld w)
    {
        if (w.WatchingRound)
        {
            glass.Box(0, 0, CanvasWidth, 4, stageGold);
            glass.Box(0, Height - 4, CanvasWidth, 4, stageGold);
            glass.Box(246, 412, 372, 44, CrownCanvas.Dark);
            glass.Text($"REPLAY   /   ROUND {w.Round}   /   1/2", 432, 432, stageCream);
            int frame = w.ReplayTick - w.ReplayFirstTick;
            glass.Box(246, 452, 372 * (1 + frame) / (1 + w.ReplayLastTick - w.ReplayFirstTick), 2, Mint);
            DrawGateLeaves(2 * frame, 8);
            return;
        }
        if (w.RunEnded && (flow.Session.InPractice || flow.Session.Match.ResultConfirmed))
        {
            int elapsed = w.Tick - w.RunEndTick;
            if (w.Phase == CoopWorld.RunPhase.Victory)
            {
                RelayArches(w, elapsed, true);
                DrawGateLeaves(elapsed);
            }
            else RoundTally(w, elapsed);
            return;
        }
        int until = w.RoundIntroTicks - w.RunTicks;
        if (until > CoopWorld.ReadyTicks)
        {
            RelayArches(w, w.RunTicks, false);
            DrawGateLeaves(until - CoopWorld.ReadyTicks);
            if (w.RunStartTick > 0) DrawGateLeaves(w.RunTicks);
            return;
        }

        int y = 36 - (until > 0 ? 0 : relayRailLift);
        int seats = 0;
        for (int i = 0; i < w.PlayerCount; i++)
            if (w.PlaysRound(i)) seats++;
        ReadOnlySpan<int> centers = seats switch
        {
            2 => [136, 728],
            3 => [100, 270, 760],
            _ => [104, 280, 584, 760]
        };
        int badge = 0;
        for (int i = 0; i < w.PlayerCount; i++)
        {
            if (!w.PlaysRound(i)) continue;
            int x = centers[badge++];
            int n = w.Points[i] - (w.RunEnded && w.RoundWinner == i ? 1 : 0);
            PlayerBadge(i, relaySlots[i].Character, w.Tick, x, y, n, true);
        }
        glass.Box(364, y - 18, 136, 36, CrownCanvas.Dark);
        glass.Text(w.Round < 100 ? $"ROUND {w.Round}" : $"R{w.Round}", 432, y, stageCream);
        if (until > 0)
        {
            int t = CoopWorld.ReadyTicks - until;
            int cy = 208 - Settle(t, 34) - Snap(90 * (1 - Quart(until, 10)));
            glass.Box(0, 0, CanvasWidth, Height, CrownCanvas.Dark * (float)(.24 * Quart(until)));
            Rail(432, cy, 196);
            glass.Art(new Rectangle(0, 0, 48, 48), 432, cy, Color.White);
            glass.Text(w.Round.ToString(), 432, cy, Ink, w.Round < 10 ? 2 : 1);
            glass.Text(w.Round > w.RoundLimit ? "OVERTIME" : w.Round == w.RoundLimit ? "FINAL ROUND" : "READY", 432, cy + 84, stageCream, 2, outline: true);
        }
        else if (until > -20)
            glass.Text("FIGHT", 432, 276 + Settle(-until, 24), stageGold, 2, outline: true);
        DrawGateLeaves(CoopWorld.ReadyTicks - until);
    }
}
