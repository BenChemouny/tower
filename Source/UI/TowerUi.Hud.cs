using System;
using System.Linq;
using Tower.App;
using Tower.Presentation;
using Tower.Session.Netcode;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    public void TogglePractice() => showPractice = !showPractice;
    public void ToggleDiagnostics()
    {
        showDiagnostics = !showDiagnostics;
        if (showDiagnostics)
            showSpawn = false;
    }

    public void ToggleSpawn()
    {
        if (!spawnToggle.IsVisible)
            return;
        showSpawn = !showSpawn;
        if (showSpawn)
            showDiagnostics = false;
    }

    private void RefreshOverlays(CoopLobby flow, bool normal, bool inSolo)
    {
        hud.Visible = normal && !ShowingResults && (inSolo || flow.Session.Playing);
        rightHudTitle.Text = "";
        rightHudStatus.Text = "";
        tutorialNext.IsVisible = hud.Visible && LessonComplete;
        if (tutorialNext.IsVisible) tutorialNext.Text = NextLesson == null ? "Finish" : "Next lesson";
        spawnToggle.IsVisible = hud.Visible && !InTutorial && !flow.Session.World.InRun && !flow.Session.InReplay &&
            flow.Session.Lab == null && flow.Session.Drill == null;
        if (!spawnToggle.IsVisible)
            showSpawn = false;
        spawn.Visible = showSpawn;
        if (showSpawn)
        {
            spawnArcher.IsEnabled = flow.Session.CanSpawn(CoopInput.SpawnArcher);
            spawnFlyingEye.IsEnabled = flow.Session.CanSpawn(CoopInput.SpawnFlyingEye);
            spawnBellEye.IsEnabled = flow.Session.CanSpawn(CoopInput.SpawnBellEye);
        }
        diagnostics.Visible = normal && !ShowingResults && showDiagnostics;
        practice.Visible = normal && !InTutorial && flow.Session.InPlayground && showPractice && !showDiagnostics;
        movementLab.Visible = normal && flow.Session.Lab != null && showPractice && !showDiagnostics;
        replayControls.Visible = normal && flow.Session.InReplay;
        dockHud.Visible = UsesToolDock && !TrainingDock && !replayControls.Visible;
        arenaExit.IsVisible = !TrainingDock && runWorld?.RunEnded != true;
        liveHud.Visible = !InTutorial && !UsesToolDock && runWorld == null;
        practiceToggle.IsVisible = normal && !InTutorial && (flow.Session.InPlayground || flow.Session.Lab != null) && !TrainingDock;
        practiceToggle.Text = showPractice ? "HIDE TOOLS" : "SHOW TOOLS";
    }

    private void RefreshHud(CoopLobby flow, bool inSolo, SteamLobbyStatus steam)
    {
        var world = flow.Session.World;
        if (flow.Session.InReplay)
            replayTimeline.Refresh(flow);
        else if (inSolo)
            RefreshPracticeHud(flow, world);
        else if (flow.Session.Playing)
            RefreshMatchHud(flow, world);

        if (liveHud.Visible && hud.Visible)
            RefreshLiveHud(flow, world, inSolo);
        if (showDiagnostics)
            RefreshDiagnostics(flow, world, inSolo, steam);
    }

    private void RefreshPracticeHud(CoopLobby flow, CoopWorld world)
    {
        var actor = world.Actors[0];
        if (movementLab.Visible)
        {
            hudTitle.Text = "MOVEMENT\nLAB";
            hudStatus.Text = "";
            movementLabPanel.Refresh(flow, world, actor);
        }
        else
        {
            hudTitle.Text = flow.Session.InPlayground ? "DEBUG\nPLAYGROUND" : world.PlayerCount > 1 ? "LOCAL\nPLAY" : "SOLO\nPRACTICE";
            hudStatus.Text = $"{AmmoStatus(world, 0)}\n{SideStatus(actor)}\nHits {world.Stats.Hits}" + WaveStatus(world);
            rightHudTitle.Text = flow.Session.PracticePaused ? "PAUSED" : "";
            rightHudStatus.Text = flow.Session.Assist switch
            {
                (true, true) => "R Reset",
                (true, false) => "R Reset\nLaunch only",
                (false, true) => "R Reset\nFlight only",
                _ => "R Reset\nAssist off"
            };
            if (flow.Controls.Bound(Microsoft.Xna.Framework.Input.Keys.R)) rightHudStatus.Text = rightHudStatus.Text.Replace("R Reset", "");
            if (practice.Visible)
                playgroundPanel.Refresh(flow, world, actor);
        }
    }

    private void RefreshMatchHud(CoopLobby flow, CoopWorld world)
    {
        var a = world.Actors[flow.Slot];
        hudTitle.Text = $"P{flow.Slot + 1} / YOU";
        hudStatus.Text = $"{AmmoStatus(world, flow.Slot)}\n{SideStatus(a)}" + WaveStatus(world);
        rightHudTitle.Text = world.PlayerCount == 2 ? $"P{2 - flow.Slot}" : "TEAM";
        rightHudStatus.Text = string.Join("\n\n", Enumerable.Range(0, world.PlayerCount)
            .Where(slot => slot != flow.Slot).Select(slot => world.PlayerCount == 2
                ? $"{AmmoStatus(world, slot)}\n{SideStatus(world.Actors[slot])}"
                : $"P{slot + 1}  {AmmoStatus(world, slot)}\n{SideStatus(world.Actors[slot])}"));
        if (!flow.SteamMode)
            rightHudStatus.Text += $"\n\nF6 Smooth\n{(flow.UdpCorrectionSmoothing ? "On" : "Off")}";
    }

    private void RefreshLiveHud(CoopLobby flow, CoopWorld world, bool inSolo)
    {
        string left = hudTitle.Text.Replace('\n', ' ');
        liveStatus.Text = $"{left}   {hudStatus.Text.Trim().Replace("\n", "  /  ")}";
        livePeerFrame.X = inSolo ? 632 : 426;
        livePeerFrame.Width = CanvasWidth - 12 - livePeerFrame.X;
        livePeers.X = livePeerFrame.X + 8;
        if (inSolo)
            livePeers.Text = $"{rightHudTitle.Text}   {rightHudStatus.Text.Replace("\n", "  /  ")}".Trim();
        else
        {
            livePeers.Text = string.Join("  /  ", Enumerable.Range(0, world.PlayerCount)
                .Where(slot => slot != flow.Slot).Select(slot =>
                    $"P{slot + 1} {AmmoStatus(world, slot)} / {SideStatus(world.Actors[slot])}"));
            if (!flow.SteamMode)
                livePeers.Text += flow.UdpCorrectionSmoothing ? "  /  F6 smooth on" : "  /  F6 smooth off";
        }
    }

    private void RefreshDiagnostics(CoopLobby flow, CoopWorld world, bool inSolo, SteamLobbyStatus steam)
    {
        var n = flow.Network;
        string report;
        if (world != null && (flow.Session.Playing || flow.Session.Connecting))
        {
            report = $"{Safe(flow.Route, 34)}\nTick {world.Tick}   RTT {n.LastPing} ms" +
                $"\nAverage {n.AveragePing:0} ms   Jitter {n.Jitter:0.0} ms" +
                $"\nAhead {n.FramesAhead:0.0}f   Stalls {n.Stalls}" +
                $"\nRollbacks {n.Rollbacks}   Last {flow.Resimulated}f   Max {n.MaxRollback}f" +
                $"\nInput delay {flow.InputDelay}f   Limit {flow.Prediction}f" +
                $"\nHits {world.Stats.Hits}   Enemy shots {world.Stats.EnemyShots}" +
                $"\nTiles {world.Stats.BrokenTiles}/{world.Stats.FallenTiles}   Wraps {world.Stats.Wraps}";
            if (!flow.SteamMode)
                report += $"\nSmoothing {(flow.UdpCorrectionSmoothing ? "on" : "off")}   F6";
        }
        else
        {
            string relay = string.IsNullOrEmpty(steam.RelayAvailability) ? "" : $"\nRelay access: {Safe(steam.RelayAvailability, 25)}";
            report = flow.ReadyStatus?.Replace("   |   ", "\n") ??
                $"{(inSolo ? "Solo practice" : "No rollback session")}\nSteam: {(steam.Online ? "Online" : "Unavailable")}" +
                $"{relay}\n{Safe(flow.Error ?? steam.InitializationDetail, 37)}";
        }
        diagText.Text = report.TrimEnd();
        diagnosticsFrame.Height = 35 + Math.Max(1, diagText.WrappedText.Count) * 20;
    }

    private static string DisplayLabel(ArenaDisplay display) => display switch
    {
        ArenaDisplay.Overlay => "B: BOTH",
        ArenaDisplay.Hitboxes => "B: BOXES",
        _ => "B: SPRITES"
    };

    private static string WaveStatus(CoopWorld world) => !world.Arena.WavesEnabled || world.Arena.WaveCount == 0 ? "" :
        world.WavesCleared ? "\nWaves cleared" :
        world.WaveIntroRemaining > 0 ? $"\nWave {world.Stats.Wave}/{world.Arena.WaveCount}\nStarts {world.WaveIntroRemaining / 60f:0.0}s" :
        $"\nWave {world.Stats.Wave}/{world.Arena.WaveCount}\n{world.WaveEnemiesRemaining} enemies";

    private static string AmmoStatus(CoopWorld world, int slot)
    {
        if (world.UsesPeltast(slot)) return $"Spears {world.Actors[slot].Ammo}";
        if (!world.ChakramOnly(slot)) return $"Arrows {world.Actors[slot].Ammo}";
        if (world.Tuning.Chakram.InventoryCapacity > 1) return $"Chakrams {world.HeldChakrams(slot)}";
        return world.Chakrams[slot].Mode switch
        {
            CoopWorld.ChakramMode.Held => "Chakram ready",
            CoopWorld.ChakramMode.Flying => "Chakram flying",
            _ => "Chakram spent"
        };
    }

    private static string SideStatus(CoopWorld.Actor actor) =>
        actor.Respawn != 0 ? "Respawn" : actor.Shield != 0 ? "Shield" : "Exposed";
}
