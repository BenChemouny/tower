using System;
using System.Linq;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Tower.App;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private ContainerRuntime resultsPage;
    private TextRuntime resultHint, resultCursor;
    private Button[] resultActions;
    private int resultTicks, resultLeft;
    private Button retry, retryBoss, nextLevel, selectLevel, leaveResults, replayRound, characters;
    private LevelFile nextRoom;

    internal bool ShowingResults => resultsPage.Visible;

    private void CreateResults(CoopLobby flow)
    {
        resultsPage = Layer();
        resultsPage.Width = CanvasWidth;
        resultsPage.Visible = false;

        nextLevel = FooterAction(resultsPage, "Next level", 0, 210, () => ContinueParty(flow, nextRoom), 382);
        retry = FooterAction(resultsPage, "Retry", 0, 146, flow.Session.RetryRun, 382);
        selectLevel = FooterAction(resultsPage, "Choose level", 0, 230, () => ContinueParty(flow, null), 382);
        leaveResults = FooterAction(resultsPage, "Main menu", 0, 214, flow.ReturnToMenu, 382);
        replayRound = FooterAction(resultsPage, "Replay", 0, 176, flow.Session.ReplayRound, 382);
        characters = FooterAction(resultsPage, "Characters", 0, 222, () =>
        {
            var next = flow.LocalParty.ContinueLocal();
            next.BackToParty();
            flow.Session.Leave();
            flow.LocalParty = next;
            BindParty(next);
        }, 382);
        retryBoss = FooterAction(resultsPage, "Retry boss", 0, 184, flow.Session.RetryBoss, 382);
        resultActions = [nextLevel, replayRound, retryBoss, retry, selectLevel, characters, leaveResults];
        resultCursor = FooterHint(resultsPage, ">", 0, 386);
        resultCursor.Color = Mint;

        resultHint = FooterHint(resultsPage, "", 344, 432);

        menus.Register(resultsPage, [.. resultActions], flow.ReturnToMenu, horizontal: true);
    }

    private void ContinueParty(CoopLobby flow, LevelFile destination)
    {
        var previous = flow.LocalParty.Level;
        var next = flow.LocalParty.ContinueLocal();
        flow.Session.Leave();
        flow.LocalParty = next;
        BindParty(next);
        if (previous.PvP) SetPickerGroup(PickerGroup.PvP);
        OpenWorld(Array.IndexOf(levelWorlds, previous.World));
        ChooseLevel(Array.FindIndex(worldLevels, level => level.Name == (destination ?? previous).Name));
        if (destination != null && worldLevels.Length > 0 &&
            worldLevels[worldLevelIndex] is { Arena: { WavesEnabled: true, WaveCount: > 0 } } selected &&
            selected.World == destination.World && selected.Name == destination.Name)
            ConfirmLevel();
    }

    private void RefreshResults(CoopLobby flow)
    {
        bool entering = !resultsPage.Visible && flow.Session.ResultsReady;
        resultsPage.Visible = flow.Session.ResultsReady;
        if (!ShowingResults)
            return;

        if (entering)
        {
            var world = flow.Session.World;
            bool victory = world.Phase == CoopWorld.RunPhase.Victory;
            var level = flow.Session.SelectedLevel;
            resultTicks = 0;
            if (!world.InRelay) audio.Play(victory ? "power-up" : "ui-back", .45f);
            bool round = world.Phase == CoopWorld.RunPhase.RoundOver;
            var roster = flow.Party;
            bool local = flow.LocalParty != null;
            nextRoom = local && victory && !world.InRelay ? availableLevels.SkipWhile(l => l != level).Skip(1)
                .FirstOrDefault(l => l.World == level.World &&
                    l.Arena is { PvP: false, WavesEnabled: true, WaveCount: > 0 } arena &&
                    arena.PlayerSpawnCapacity >= roster.Count) : null;
            retry.IsVisible = roster.Host;
            retryBoss.IsVisible = roster.Host && world.BossCheckpoint > 0;
            bool compact = retryBoss.IsVisible && nextRoom != null;
            nextLevel.Width = compact ? 152 : 210;
            leaveResults.Width = compact ? 156 : 214;
            nextLevel.IsVisible = nextRoom != null;
            replayRound.IsVisible = round && roster.Host;
            retry.Text = round ? "Continue" : world.InRelay ? "Rematch" : retryBoss.IsVisible ? "Restart" : "Retry";
            retry.Width = world.InRelay ? 192 : 146;
            selectLevel.IsVisible = local && !round;
            selectLevel.Text = world.InRelay ? "Arena" : compact ? "Levels" : "Choose level";
            selectLevel.Width = world.InRelay || compact ? 142 : 230;
            characters.IsVisible = local && world.InRelay && victory;

            leaveResults.Text = local ? "Main menu" : "Leave match";
            resultLeft = (CanvasWidth - resultActions.Where(b => b.IsVisible).Sum(b => (int)b.Width + 12) + 12) / 2;
            showDiagnostics = false;
            menus.Show(resultsPage);
            menus.Focus(nextRoom != null ? nextLevel : retryBoss.IsVisible ? retryBoss : roster.Host ? retry : leaveResults);
        }
        else resultTicks++;
        resultHint.Text = flow.Session.RetryPending ? "Please wait..." :
            !flow.Party.Host ? "Waiting for host" : Devices.Device(0) == 0 ? "Enter   Select" : "A   Select";
        int x = resultLeft;
        int delay = 0;
        foreach (var button in resultActions)
        {
            if (!button.IsVisible) continue;
            button.X = x;
            button.Y = 382 + Snap(16 * (1 - Quart(resultTicks - delay)));
            bool focused = menus.Selected == button;
            ButtonTint(button, focused ? PixelUiTheme.Primary : PixelUiTheme.Button);
            if (focused)
            {
                resultCursor.X = x + 4 - menus.FocusInset;
                resultCursor.Y = button.Y + 4;
            }
            x += (int)button.Width + 12;
            delay += 2;
        }
    }

    private void DrawOutcome(CoopLobby flow, CoopWorld world, int wave, int total)
    {
        int t = ShowingResults ? 60 + resultTicks : Math.Min(59, world.Tick - world.RunEndTick);
        t &= ~1;
        if (t < 8) return;
        bool lost = world.Phase == CoopWorld.RunPhase.Defeat;
        var color = lost ? Coral : stageGold;
        glass.Box(0, 0, CanvasWidth, Height, CrownCanvas.Dark * (float)(.4 * Quart(t - 8, 16) + .38 * Quart(t - 56, 14)));
        if (!lost)
        {
            for (int i = 0; i < 24; i++)
            {
                int age = (t + i * 17) % 120;
                if (age < 8 || age > 98) continue;
                int x = 62 + i * 107 % 744 + Snap(12 * Math.Sin(age * .05 + i));
                if (Math.Abs(x - 432) > 116 && (age + i * 72) % 326 > 102)
                    Spark(x, 30 + (i * 72 + age) % 326, i % 2 == 0 ? stageGold : Mint);
            }
        }
        double travel = 1 - Quart(t - 54, 14);
        if (t >= 10 && !ShowingResults)
        {
            glass.Opacity = Math.Min(1, (60 - t) / 6f);
            WaveGlass(t - 10, 34 + Snap(168 * travel), wave, total, lost, !lost);
            if (t >= 18)
                glass.Text(lost ? $"WAVE {wave} OF {total}" : $"{total} {(total == 1 ? "WAVE" : "WAVES")} CLEARED",
                    432, 122 + Snap(190 * travel) + Settle(t - 18, 16), lost ? Ink : Mint, outline: true);
            glass.Opacity = 1;
        }
        if (t >= 14)
            glass.Text(lost ? "DEFEAT" : "VICTORY", 432, 82 + Snap(192 * travel) + Settle(t - 14, 26), color, 2, outline: true);
        if (!ShowingResults) return;

        int count = Math.Min(total, 5);
        int first = Math.Clamp(wave - count / 2, 1, total - count + 1);
        for (int j = 0; j < count; j++)
            Jewel(432 + (2 * j - count + 1) * 16, 38 + Settle(resultTicks, 22),
                first + j <= wave ? color : PixelUiTheme.Button, first + j == wave ? 2 : 1);
        string name = Safe(RoomArt(flow.Session.SelectedLevel).Title, 25);
        glass.Text(lost ? $"{name}    /    WAVE {wave} OF {total}" : name, 432, 122 + Snap(190 * travel), Ink);
        var roster = flow.Party;
        for (int peer = 0; peer < roster.Peers; peer++)
            for (int pad = 0; pad < CoopWorld.PlayerCapacity; pad++)
            {
                int slot = roster.Actor(peer, pad);
                if (slot >= 0) DrawResultArch(world, slot, roster.Choice(peer, pad).Character);
            }

        int ticks = world.RunTicks;
        glass.Text($"{ticks / 3600:00}:{ticks / 60 % 60:00}.{ticks % 60 * 100 / 60:00}",
            432, 354 + Settle(resultTicks, 12), Mint);
    }

    private void DrawResultArch(CoopWorld world, int slot, int character)
    {
        int x = 432 + (2 * slot + 1 - world.PlayerCount) * 102;
        int v = Settle(resultTicks - 2 * slot, 32);
        var tint = ArenaView.ActorColor(slot);
        glass.Art(new Rectangle(0, 48, 96, 94), x, 238 + v, Color.White);
        glass.Art(new Rectangle(96, 48, 96, 94), x, 238 + v, tint);
        Jewel(x, 150 + v, stageGold);
        Portrait(character, x, 210 + v, resultTicks, 2);
        glass.Text($"P{slot + 1}  {PlayerAppearance.Characters[character].Name.ToUpperInvariant()}", x, 258 + v, tint);
        glass.Box(x - 72, 276 + v, 144, 2, PixelUiTheme.Button);
        var score = world.Results[slot];
        DrawIcon(Symbol.Eliminations, x - 54, 298 + v, 2);
        CountBadge(x - 26, 303 + v, score.Eliminations, Mint);
        DrawIcon(Symbol.Deaths, x + 24, 298 + v, 2);
        CountBadge(x + 52, 303 + v, score.Deaths, Coral);
        if (world.PlayerCount > 1 && world.Revives(slot) > 0)
        {
            DrawIcon(Symbol.Gem, x - 14, 323 + v);
            CountBadge(x + 10, 323 + v, world.Revives(slot), stageGold);
        }
        Jewel(x, 302 + v, stageGold);
    }
}
