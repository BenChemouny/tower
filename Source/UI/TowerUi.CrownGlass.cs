using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.App;
using Tower.Input;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private readonly CrownCanvas glass;
    private Texture2D worldCrests;
    private CoopWorld runWorld;
    private int announcedRun, announcedWave, promptRun, promptWave, promptY;
    private static readonly Color Coral = new(255, 145, 134);

    // Quantize the motion clock, never input or the simulation. One art pixel is two canvas units.
    private static int Snap(double units) => 2 * (int)Math.Round(units / 2);
    private static double Quart(int ticks, int duration = 12) =>
        1 - Math.Pow(1 - Math.Clamp((ticks & ~1) / (double)duration, 0, 1), 4);

    private static int Settle(int ticks, int distance)
    {
        double v = Math.Clamp((ticks & ~1) / 16.0, 0, 1) - 1;
        return Snap(-distance * v * v * (2.52 * v + 1.52));
    }

    private static bool BossTitle(CoopWorld world)
    {
        foreach (ref readonly var b in world.Bosses)
            if (b.Stage == EncounterStage.Introduction && b.Mode is BossMode.Colossus or BossMode.Collector or BossMode.Bell &&
                world.Tick >= world.Actors[b.ActorSlot].SpawnStart) return true;
        return false;
    }

    private void RefreshCrown(CoopLobby flow)
    {
        var session = flow.Session;
        var world = session.World;
        if (LevelScreenActive || session.InPlayground || !session.InPractice && !session.Playing || session.InReplay || world is not { InRun: true })
        {
            runWorld = null;
            return;
        }
        if (runWorld != world)
        {
            runWorld = world;
            announcedRun = promptRun = -1;
        }

        if (world.InRelay)
        {
            RefreshRelay(flow, world);
            return;
        }
        int wave = world.Stats.Wave;
        if (world.WaveIntroRemaining <= 0 || world.RunEnded || wave <= 0) return;
        if (promptRun != world.RunStartTick || promptWave != wave)
        {
            promptRun = world.RunStartTick;
            promptWave = wave;
            // Lock the less crowded lane on entry. If players move under it, dim in place.
            promptY = Crowd(world, 280) <= Crowd(world, 114) ? 280 : 114;
        }

        int start = world.Tick + world.WaveIntroRemaining - CoopWorld.WaveIntroTicks;
        if (!session.InPractice && session.Match.Stats.ConfirmedFrame + 1 < start) return;
        if (announcedRun == world.RunStartTick && announcedWave >= wave) return;
        announcedRun = world.RunStartTick;
        announcedWave = wave;
        if (BossTitle(world)) return;
        if (wave == world.Arena.WaveCount) audio.Play("ui-final-wave", .29f);
        else if (wave > 1 || world.RunStartTick == 0) audio.Play("ui-confirm", .14f, wave == 1 ? -.08f : .08f);
    }

    private static int Crowd(CoopWorld world, int y)
    {
        int score = 0;
        for (int i = 0; i < world.Actors.Length; i++)
        {
            var actor = world.Actors[i];
            if (actor.Respawn != 0 || i >= world.PlayerCount && i < CoopWorld.PlayerCapacity) continue;
            int x = actor.X * 2 / CoopWorld.Scale + 12, center = actor.Y * 2 / CoopWorld.Scale - 18;
            if (Math.Abs(x - 432) < 162 && center > y - 76 && center < y + 140)
                score += i < world.PlayerCount ? 4 : 1;
        }
        return score;
    }

    private void Jewel(int x, int y, Color color, int size = 1) =>
        glass.Art(new Rectangle(194, 1, 15, 15), x, y, color, size);

    private void Spark(int x, int y, Color color, int size = 1) =>
        glass.Art(new Rectangle(211, 1, 15, 15), x, y, color, size);

    // A sliding window also accommodates user-authored levels with long wave sequences.
    private void WaveGlass(int ticks, int y, int wave, int total, bool failed = false, bool crest = false, bool compact = false)
    {
        int count = Math.Min(5, total);
        int first = Math.Clamp(wave - count / 2, 1, total - count + 1);
        int line = Snap((compact ? 32 + count * 21 : 64 + count * 40) * Quart(ticks, 16));
        int cy = y + Settle(ticks, 32);
        if (line > 0)
        {
            glass.Box(432 - line, cy - 3, line * 2, 6, CrownCanvas.Dark);
            glass.Box(432 - line, cy - 1, line * 2, 2, stageGold);
            Jewel(432 - line, cy, stageGold);
            Jewel(432 + line, cy, stageGold);
        }
        for (int i = 0; i < count; i++)
        {
            int age = ticks - i * 2;
            if (age < 0) break;
            int number = first + i;
            bool active = number == wave;
            int x = 432 + (2 * i - count + 1) * (compact ? 21 : 41);
            int v = y + Settle(age, active ? 44 : 30);
            int tile = active ? failed ? 1 : 0 : number < wave ? 2 : 3;
            glass.Art(new Rectangle(tile * 48, 0, 48, 48), x, v, Color.White, compact ? 1 : 2);
            if (active && crest)
                glass.Image(worldCrests, new Rectangle(48 * RoomArt(loadoutFlow.Session.SelectedLevel).Crest, 0, 48, 48), x, v, Color.White);
            else if (number < wave) Spark(x, v, stageGold, compact ? 1 : 2);
            else glass.Text(number.ToString(), x, v, active ? Ink : Muted, !compact && active && number < 10 ? 2 : 1);
            if (active && age is >= 14 and < 30) Spark(x + (compact ? 16 : 32), v - (compact ? 14 : 26), Ink);
        }
    }

    internal void DrawRunEntrance(SpriteBatch batch, Rectangle layout, LevelFile level, float progress)
    {
        var arena = level.Arena;
        if (arena.PvP || !arena.WavesEnabled || arena.WaveCount == 0 ||
            loadoutFlow.LocalParty != null && loadoutFlow.UnlimitedPractice) return;
        int t = (int)(progress * 84) & ~1;
        if (t < 4 || t >= 82) return;
        glass.Bind(batch, layout);
        glass.Opacity = Math.Min(1, (82 - t) / 8f);
        int y = 150 - Snap(320 * Math.Pow(Math.Max(0, t - 70) / 12.0, 2));
        WaveGlass(t - 4, y, 1, arena.WaveCount, crest: true);
        string name = RoomArt(level).Title;
        if (t >= 8) glass.Text(Safe(name, 38), 432, y + 72 + Settle(t - 8, 24), stageCream,
            name.Length <= 18 ? 2 : 1, outline: true);
        if (t >= 12) glass.Text($"PVE   /   {arena.WaveCount} {(arena.WaveCount == 1 ? "WAVE" : "WAVES")}",
            432, y + 106 + Settle(t - 12, 16), Mint, outline: true);
    }

    private void DrawGateLeaves(int t, int duration = 12)
    {
        if (t >= duration) return;
        int width = Snap(432 * (1 - Quart(t, duration)));
        if (width <= 0) return;
        glass.Box(0, 0, width, Height, CrownCanvas.Dark);
        glass.Box(CanvasWidth - width, 0, width, Height, CrownCanvas.Dark);
    }

    internal void DrawRun(SpriteBatch batch, Rectangle layout, CoopLobby flow)
    {
        if (runWorld == null || UsesToolDock || runWorld != flow.Session.World) return;
        glass.Bind(batch, layout);
        var world = runWorld;
        if (world.InRelay)
        {
            DrawRelay(flow, world);
            return;
        }
        int total = world.Arena.WaveCount;
        int wave = Math.Clamp(world.Stats.Wave, 1, total);
        if (world.RunEnded && (flow.Session.InPractice || flow.Session.Match.ResultConfirmed))
        {
            DrawOutcome(flow, world, wave, total);
            return;
        }
        if (world.RunStartTick > 0) DrawGateLeaves(world.RunTicks, 10);
        DrawRunHud(flow, world, wave, total);
        if (BossTitle(world)) return;
        int t = ((CoopWorld.WaveIntroTicks - world.WaveIntroRemaining) & ~1) - 4;
        if (t < 0 || t >= 84 || world.RunEnded) return;
        int y = promptY + (promptY == 280 ? 1 : -1) * Snap(260 * Math.Pow(Math.Max(0, t - 74) / 10.0, 2));
        glass.Opacity = (Crowd(world, promptY) >= 4 ? .34f : .72f) * Math.Min(1, (84 - t) / 10f);
        WaveGlass(t, y, wave, total, compact: true);
        if (t >= 4) glass.Text($"WAVE {wave} / {total}", 432, y + 40 + Settle(t - 4, 24), stageCream, 1, outline: true);
        string sub = wave == 1 && world.RunStartTick > 0 ? "RETRY" : wave == total ? "FINAL WAVE" : "INCOMING";
        if (t >= 8) glass.Text(sub, 432, y + 62 + Settle(t - 8, 16), Mint, small: true, outline: true);
    }

    internal void DrawGivePrompts(SpriteBatch batch, Rectangle layout, Rectangle arena, CoopLobby flow)
    {
        var roster = flow.Party;
        var world = flow.Session.World;
        if (!world.CanGive || roster == null && flow.Session.Drill == null || ControlMenuOpen) return;
        glass.Bind(batch, layout);
        float scale = Height / (float)layout.Height;
        int left = Snap((arena.X - layout.X) * scale), top = Snap((arena.Y - layout.Y) * scale);
        int width = Snap(arena.Width * scale), height = Snap(arena.Height * scale);
        foreach (var body in world.Corpses)
        {
            if (body.Phase != CoopWorld.CorpsePhase.Resting || !world.IsReturnBody(body) ||
                !world.Downed(body.Target) || world.GiveProgress(body.Target) > 0) continue;
            int x = left + Math.Clamp(body.X * width / (CoopWorld.Width * CoopWorld.Scale), 100, Math.Max(100, width - 100));
            int y = top + (body.Y / CoopWorld.Scale - 19) * height / CoopWorld.Height;
            int dy = y - top < 75 ? 20 : -20;
            y += dy > 0 ? 42 : -28;
            for (int seat = 0; seat < (roster == null ? 1 : CoopWorld.PlayerCapacity); seat++)
            {
                int actor = roster == null ? 0 : roster.Actor(roster.Peer, seat);
                if (actor < 0 || !world.CanReach(actor, body)) continue;
                glass.Text($"P{actor + 1}  Hold {Devices.Prompt(seat, Binding.Give)}   -1 spare",
                    x, y, ArenaView.ActorColor(actor), small: true, outline: true);
                y += dy;
            }
        }
    }

    private void DrawRunHud(CoopLobby flow, CoopWorld world, int wave, int total)
    {
        bool intro = world.WaveIntroRemaining > 0;
        var roster = flow.Party;
        for (int peer = 0; peer < roster.Peers; peer++)
        for (int pad = 0; pad < CoopWorld.PlayerCapacity; pad++)
        {
            int i = roster.Actor(peer, pad);
            if (i < 0) continue;
            var choice = roster.Choice(peer, pad);
            int x = 52 + i * 76, y = 44;
            bool giving = world.Donor(i) >= 0;
            for (int target = 0; target < world.PlayerCount; target++)
                giving |= world.Donor(target) == i;
            bool down = world.Downed(i);
            glass.Opacity = intro || giving || world.ProtectionLeft(i) > 0 ? 1 : down ? .46f : .61f;
            PlayerBadge(i, choice.Character, world.Tick, x, y, world.RespawnsLeft(i), false, down && !giving);
            Disc(x + 19, y + 13, 11, CrownCanvas.Dark);
            DrawIcon((Symbol)choice.Weapon, x + 19, y + 13);
        }
        glass.Opacity = 1;
        if (!intro) return;

        glass.Box(22, 428, 146, 40, CrownCanvas.Dark);
        glass.Text($"WAVE {wave}/{total}", 95, 448, stageCream, small: total > 9);
        Span<int> counts = stackalloc int[4];
        counts.Clear();
        foreach (var enemy in world.Actors[CoopWorld.PlayerCapacity..])
        {
            if (enemy.Respawn != 0 || enemy.SpawnWave == 0) continue;
            int index = enemy.Kind switch
            {
                ArenaPieceKind.Archer => 0, ArenaPieceKind.ArmorArcher => 1,
                ArenaPieceKind.FlyingEye => 2, ArenaPieceKind.BellEye => 3, _ => -1
            };
            if (index >= 0) counts[index]++;
        }
        int cx = 190;
        for (int i = 0; i < counts.Length; i++)
        {
            if (counts[i] == 0) continue;
            glass.Box(cx - 18, 428, 64, 40, CrownCanvas.Dark);
            DrawIcon(Symbol.Archer + i, cx, 448, 2);
            CountBadge(cx + 26, 450, counts[i], stageCream);
            cx += 68;
        }
    }
}
