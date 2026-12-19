using System;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Tower.App;
using Tower.Input;
using Tower.Presentation;
using Tower.Session.Practice;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private sealed class PlaygroundPanel
    {
        private CoopWorld lastPracticeWorld;
        private CoopInput lastPracticeEdge;
        private readonly Button displayMode, pausePractice, stepPractice, startRecording, stopRecording;
        private readonly ContainerRuntime inspectTab, timingTab, effectsTab, scenariosTab;
        private readonly Button scenariosTabButton, startBlock, startRevive, switchRevive, reloadRevive, resetDrill, exitDrill, decreaseDelay, increaseDelay;
        private readonly TextRuntime drillDelay, drillResult, drillScores, drillHelp, reviveStatus;
        private readonly Button inspectTabButton, timingTabButton, effectsTabButton, effectsToggle;
        private readonly Button rimToggle, shadowToggle;
        private readonly TextRuntime lightingLabel, status;
        private readonly Button[] weaponButtons = new Button[PlayerAppearance.Weapons.Length];
        private readonly SpriteRuntime pauseSymbol;
        private readonly TextRuntime weaponLabel;
        private Button hovered;
        private readonly System.Collections.Generic.Dictionary<Button, string> hints = new();

        private SpriteRuntime Command(Button button, Symbol symbol, string label)
        {
            hints.Add(button, label);
            button.Visual.RollOn += (_, _) => hovered = button;
            button.Visual.RollOff += (_, _) => { if (hovered == button) hovered = null; };
            return ui.Icon(button, symbol);
        }
        private readonly Button[] lightingButtons = new Button[3];
        private enum PlaygroundTab { Inspect, Timing, Effects, Scenarios }
        private PlaygroundTab selectedPlaygroundTab;
        private readonly TextRuntime practiceText, playgroundPose, replayStatus, toolsHint;
        private readonly TowerUi ui;
        private readonly TextRuntime forecastValue, delayValue, delayTiming;
        private readonly Button earlier, later, lessDelay, moreDelay, launchAssist, flightAssist;

        public PlaygroundPanel(TowerUi ui, CoopLobby flow)
        {
            this.ui = ui;
            const int x = 644, w = 208;
            var page = ui.practice;
            status = ui.ToolShell(page, "DEBUG PLAYGROUND", flow);
            inspectTabButton = ui.ToolButton(page, "Inspect", x, 48, 102, () => selectedPlaygroundTab = PlaygroundTab.Inspect);
            timingTabButton = ui.ToolButton(page, "Timing", x + 106, 48, 102, () => selectedPlaygroundTab = PlaygroundTab.Timing);
            effectsTabButton = ui.ToolButton(page, "Effects", x, 79, 102, () => selectedPlaygroundTab = PlaygroundTab.Effects);
            scenariosTabButton = ui.ToolButton(page, "Scenarios", x + 106, 79, 102, () => selectedPlaygroundTab = PlaygroundTab.Scenarios);
            foreach (var action in ui.playgroundActions)
            {
                if (action is not Button button || button.Visual.Name is not ("BACK" or "FOCUS / F5")) continue;
                Command(button, button.Visual.Name == "BACK" ? Symbol.Back : Symbol.Focus, button.Visual.Name);
            }
            Command(inspectTabButton, Symbol.Search, "Inspect");
            Command(timingTabButton, Symbol.Clock, "Timing");
            Command(effectsTabButton, Symbol.Effects, "Effects");
            Command(scenariosTabButton, Symbol.Shield, "Scenarios");
            inspectTab = ui.PracticeTabPanel();
            timingTab = ui.PracticeTabPanel();
            effectsTab = ui.PracticeTabPanel();
            scenariosTab = ui.PracticeTabPanel();
            ui.ToolText(scenariosTab, "SCENARIOS", x, 116, w, Mint);
            startBlock = ui.ToolButton(scenariosTab, "Perfect Block", x, 138, 120, flow.Session.StartBlockDrill);
            startRevive = ui.ToolButton(scenariosTab, "Revive", x + 124, 138, 84, flow.Session.StartReviveDrill);
            drillHelp = ui.ToolText(scenariosTab, "", x, 170, w, Muted, .79f);
            drillDelay = ui.ToolText(scenariosTab, "", x, 209, w, Ink, .86f);
            decreaseDelay = ui.ToolButton(scenariosTab, "-1 frame", x, 230, 102, () => flow.Session.AdjustPlaygroundDelay(-1));
            increaseDelay = ui.ToolButton(scenariosTab, "+1 frame", x + 106, 230, 102, () => flow.Session.AdjustPlaygroundDelay(1));
            drillResult = ui.ToolText(scenariosTab, "", x, 266, w, Mint, .86f);
            drillScores = ui.ToolText(scenariosTab, "", x, 288, w, Ink, .80f);
            switchRevive = ui.ToolButton(scenariosTab, "", x, 357, 110, () =>
            {
                if (flow.Session.Drill is ReviveDrill { RescueOnly: true }) flow.Session.StartReviveDrill();
                else flow.Session.StartRescueOnly();
            });
            resetDrill = ui.ToolButton(scenariosTab, "Reset / R", x + 114, 357, 94, flow.Session.ResetPractice);
            exitDrill = ui.ToolButton(scenariosTab, "Return to level", x, 389, w, flow.Session.ExitDrill);
            reviveStatus = ui.ToolText(page, "", 12, 383, 610, Mint, .84f);
            ui.ToolText(inspectTab, "ACTOR", x, 120, w, Mint);
            ui.ToolText(inspectTab, "State\nVelocity X / Y\nDodge / CD\nCoyote\nJump buf / hold\nCatch stop\nFeather / pad\nMiracle tick\nLast edge", x, 146, 110, Muted, .82f);
            practiceText = ui.ToolText(inspectTab, "", x + 116, 146, w - 116, Ink, .82f);
            playgroundPose = ui.ToolText(inspectTab, "", x, 309, w, Mint);
            string[] legend = ["Body", "Hit zone", "Pickup", "Pivot"];
            Color[] colors = [Color.Cyan, Color.Salmon, Color.LightGreen, Color.HotPink];
            for (int i = 0; i < legend.Length; i++)
            {
                int lx = x + i % 2 * 100, ly = 368 + i / 2 * 24;
                Rect(inspectTab, lx, ly + 5, 8, 8, colors[i]);
                ui.ToolText(inspectTab, legend[i], lx + 14, ly, 84, Muted, .8f);
            }
            forecastValue = ui.ToolText(timingTab, "", x, 124, w, Ink);
            earlier = ui.ToolButton(timingTab, "-1", x, 154, 65, () => flow.Session.Playground.AdjustForecast(-1));
            later = ui.ToolButton(timingTab, "+1", x + 69, 154, 65, () => flow.Session.Playground.AdjustForecast(1));
            ui.ToolText(timingTab, "Forecast uses held input.", x, 191, w, Muted, .82f);
            delayValue = ui.ToolText(timingTab, "", x, 252, w, Ink);
            lessDelay = ui.ToolButton(timingTab, "-1", x, 282, 65, () => flow.Session.AdjustPlaygroundDelay(-1));
            moreDelay = ui.ToolButton(timingTab, "+1", x + 69, 282, 65, () => flow.Session.AdjustPlaygroundDelay(1));
            delayTiming = ui.ToolText(timingTab, "", x, 320, w, Muted);
            ui.ToolText(timingTab, "SHOT ASSIST", x, 366, w, Mint);
            launchAssist = ui.ToolButton(timingTab, "", x, 390, 102, flow.Session.ToggleLaunchAssist);
            flightAssist = ui.ToolButton(timingTab, "", x + 106, 390, 102, flow.Session.ToggleFlightAssist);
            lightingLabel = ui.ToolText(effectsTab, "SCENE LIGHTING", x, 129, w, Mint);
            string[] lightLabels = ["Original", "Light only", "Final"];
            int[] offsets = [0, 70, 151], widths = [68, 79, 57];
            foreach (var view in Enum.GetValues<LightingView>())
            {
                int i = (int)view;
                lightingButtons[i] = ui.ToolButton(effectsTab, lightLabels[i], x + offsets[i], 157, widths[i],
                    () => flow.SelectLighting(view));
            }
            rimToggle = ui.ToolButton(effectsTab, "", x, 198, w, flow.ToggleGroundRim);
            shadowToggle = ui.ToolButton(effectsTab, "", x, 231, w, flow.ToggleBackdropShadows);
            ui.ToolText(effectsTab, "GAME FEEL", x, 287, w, Mint);
            effectsToggle = ui.ToolButton(effectsTab, "", x, 315, w, flow.TogglePlaygroundEffects);

            weaponLabel = ui.ToolText(page, "WEAPON", 12, 386, 64, Mint, .8f);
            foreach (var weapon in Enum.GetValues<PracticeWeapon>())
            {
                int index = (int)weapon;
                weaponButtons[index] = ui.ToolButton(page, $"{index + 1}  {PlayerAppearance.Weapons[index]}",
                    80 + index * 70, 381, 66, () => flow.Session.ChangePlaygroundWeapon(weapon), 24);
                Command(weaponButtons[index], (Symbol)index, $"{index + 1}  {PlayerAppearance.Weapons[index]}");
            }
            replayStatus = ui.ToolText(page, "", 12, 407, 460, Amber, .76f);
            toolsHint = ui.ToolText(page, "F8 / Start   Navigate", 474, 403, 155, Muted, .76f);
            displayMode = ui.ToolButton(page, "", 210, 441, 100, flow.CycleDisplay);
            pausePractice = ui.ToolButton(page, "", 320, 441, 100, flow.Session.TogglePracticePause);
            stepPractice = ui.ToolButton(page, "STEP / .", 424, 441, 80, flow.Session.RequestPracticeStep);
            startRecording = ui.ToolButton(page, "RECORD", 516, 441, 108, flow.Session.TogglePracticeRecording);
            stopRecording = ui.ToolButton(page, "END RECORD", 516, 441, 108, flow.Session.TogglePracticeRecording);
            reloadRevive = ui.ToolButton(page, "Reload JSON", 516, 441, 108, () => flow.Session.ReloadReviveSettings());
            pauseSymbol = Command(pausePractice, Symbol.Pause, "Pause");
            Command(stepPractice, Symbol.Step, "Step / .");
            Command(startRecording, Symbol.Record, "Record");
            Command(stopRecording, Symbol.Stop, "Stop recording");
        }

        private void RefreshScenario(CoopLobby flow, CoopWorld world, IPlaygroundDrill drill)
        {
            startBlock.IsEnabled = startRevive.IsEnabled = !flow.Session.Recording;
            ButtonTint(startBlock, drill is PerfectBlockDrill ? PixelUiTheme.Primary : ToolFace);
            ButtonTint(startRevive, drill is ReviveDrill ? PixelUiTheme.Primary : ToolFace);
            resetDrill.Text = flow.Controls.Bound(Microsoft.Xna.Framework.Input.Keys.R) ? "Reset" : "Reset / R";
            exitDrill.IsVisible = resetDrill.IsVisible = drill != null;
            reloadRevive.IsVisible = switchRevive.IsVisible = reviveStatus.Visible = drill is ReviveDrill;
            if (drill is ReviveDrill revive)
            {
                var settings = world.Tuning.Player.Respawn;
                switchRevive.Text = revive.RescueOnly ? "Full drill" : "Rescue only";
                drillHelp.Text = $"Move to P2. Hold {ui.Devices.Prompt(0, Binding.Give)}.\nStart {settings.ReviveStartDistancePixels}px   Stay {settings.ReviveHoldDistancePixels}px";
                int progress = world.GiveProgress(1);
                drillResult.Text = world.Revives(0) > 0 ? "Revived" :
                    revive.ReturnIn > 0 ? $"Respawn in {revive.ReturnIn}f" :
                    world.Downed(1) ? progress > 0 ? "Reviving" : "P2 down" :
                    world.Results[1].Deaths == 0 ? "First hit incoming" : "P2 returned";
                string range = "-";
                if (world.Downed(1))
                    foreach (var body in world.Corpses)
                    {
                        if (body.Target != 1 || !world.IsReturnBody(body)) continue;
                        var player = world.Actors[0];
                        double dx = FixedMath.Difference(player.X, body.X, CoopWorld.Width);
                        double dy = FixedMath.Difference(player.Y - 8 * CoopWorld.Scale, body.Y, CoopWorld.Height);
                        range = $"{Math.Sqrt(dx * dx + dy * dy) / CoopWorld.Scale:0.0} px";
                        break;
                    }
                drillScores.Text = $"Distance    {range}\nHold    {progress} / {world.GiveTicks}f\n" +
                    $"P1 protection    {world.ProtectionLeft(0)}f\nP2 protection    {world.ProtectionLeft(1)}f";
                string info = flow.Session.ReviveReloadStatus ?? drillResult.Text;
                reviveStatus.Text = $"Respawns    P1  {world.RespawnsLeft(0)}     P2  {world.RespawnsLeft(1)}      /      {info}";
                replayStatus.Text = $"Give    {(revive.Pressed ? "ON" : "OFF")}     /     Applied    {(revive.Applied ? "ON" : "OFF")}     /     Delay    {flow.Session.Playground.DelayTicks}f";
            }
            else if (drill is PerfectBlockDrill block)
            {
                drillHelp.Text = $"Hold {ui.Devices.Prompt(0, Binding.Fire)} to guard.\nWindow  {world.Tuning.Peltast.PerfectBlock.WindowTicks} frames";
                drillResult.Text = block.Result;
                drillScores.Text = $"Perfect    {block.Perfect}\nBlocked   {block.Normal}\nMissed    {block.Missed}";
            }
            else
            {
                drillHelp.Text = flow.Session.Recording ? "End recording to start." : "Choose a drill to start.";
                drillResult.Text = "Perfect Block";
                drillScores.Text = "Time a guard against P2.\n\nRevive\nGive P2 a respawn.";
            }
        }

        public void Refresh(CoopLobby flow, CoopWorld world, CoopWorld.Actor actor)
        {
            if (!ReferenceEquals(lastPracticeWorld, world))
            {
                lastPracticeWorld = world;
                lastPracticeEdge = 0;
                if (flow.InspectLighting && selectedPlaygroundTab != PlaygroundTab.Scenarios)
                    selectedPlaygroundTab = PlaygroundTab.Effects;
            }
            var drill = flow.Session.Drill;
            weaponLabel.Visible = drill == null;
            for (int i = 0; i < weaponButtons.Length; i++)
            {
                var button = weaponButtons[i];
                button.IsVisible = drill == null;
                button.IsEnabled = flow.Session.CanChangeWeapon;
                ButtonTint(button, i == (int)world.EquippedWeapon ? PixelUiTheme.Primary : ToolFace);
            }
            bool scenarios = selectedPlaygroundTab == PlaygroundTab.Scenarios;
            scenariosTab.Visible = scenarios;
            ButtonTint(scenariosTabButton, scenarios ? PixelUiTheme.Primary : ToolFace);
            RefreshScenario(flow, world, drill);
            inspectTab.Visible = selectedPlaygroundTab == PlaygroundTab.Inspect;
            timingTab.Visible = selectedPlaygroundTab == PlaygroundTab.Timing;
            effectsTab.Visible = selectedPlaygroundTab == PlaygroundTab.Effects;
            ButtonTint(inspectTabButton, inspectTab.Visible ? PixelUiTheme.Primary : ToolFace);
            ButtonTint(timingTabButton, timingTab.Visible ? PixelUiTheme.Primary : ToolFace);
            ButtonTint(effectsTabButton, effectsTab.Visible ? PixelUiTheme.Primary : ToolFace);
            lightingLabel.Visible = flow.InspectLighting;
            for (int i = 0; i < lightingButtons.Length; i++)
            {
                var button = lightingButtons[i];
                button.IsVisible = flow.InspectLighting;
                ButtonTint(button, (int)flow.Lighting == i ? PixelUiTheme.Primary : ToolFace);
            }
            rimToggle.IsVisible = shadowToggle.IsVisible = drill == null && flow.Session.DisplayLevel != null;
            rimToggle.Text = flow.ShowGroundRim ? "Ground rim   ON" : "Ground rim   OFF";
            shadowToggle.Text = flow.ShowBackdropShadows ? "Backdrop shadows   ON" : "Backdrop shadows   OFF";
            ButtonTint(rimToggle, flow.ShowGroundRim ? PixelUiTheme.Primary : ToolFace);
            ButtonTint(shadowToggle, flow.ShowBackdropShadows ? PixelUiTheme.Primary : ToolFace);
            effectsToggle.Text = flow.PlaygroundEffects ? "FX ON" : "FX OFF";
            if (actor.Pressed != 0)
                lastPracticeEdge = (CoopInput)actor.Pressed;
            int age = actor.Dash != 0 ? world.ActionTick - actor.DashStarted + 1 : 0;
            string move = actor.CatchStop > 0 ? "CATCH STOP" : actor.Slide != 0 ? "SLIDE" :
                age > world.Tuning.Player.DodgeTicks ? "STALL" : actor.Dash != 0 ? "DODGE" :
                actor.Ledge != 0 ? "LEDGE" : actor.Boost > 0 ? "BOOST" : "FREE";
            string state = flow.Session.PracticePaused ? "PAUSED" :
                drill != null && ui.navigatingTools ? "F8 / START TO PLAY" : "LIVE";
            status.Text = $"{flow.Session.DisplayLevel?.Name}      /      {state}     T {world.Tick}";
            toolsHint.Text = ui.navigatingTools ? "F8 / Start   Play" : "F8 / Start   Navigate";
            practiceText.Text = $"{move}\n{actor.Vx} / {actor.Vy}\n{age} / {actor.Cooldown}\n{actor.Coyote}\n" +
                $"{actor.JumpBuffer} / {actor.JumpHold}\n{actor.CatchStop}\n{actor.Wings} / {actor.LastPad}\n" +
                $"{actor.MiracleTick}\n{(lastPracticeEdge == 0 ? "-" : (lastPracticeEdge & CoopWorld.Give) == CoopWorld.Give ? "Give" : Safe(lastPracticeEdge.ToString(), 12))}";
            var drawn = flow.DrawnPlaygroundPose;
            playgroundPose.Text = $"Sim {actor.X / (float)CoopWorld.Scale:0.0} {actor.Y / (float)CoopWorld.Scale:0.0}\n" +
                $"Draw {drawn.X / CoopWorld.Scale} {drawn.Y / CoopWorld.Scale}";
            displayMode.Text = DisplayLabel(flow.Display);
            pauseSymbol.TextureLeft = 16 * (int)(flow.Session.PracticePaused ? Symbol.Play : Symbol.Pause);
            hints[pausePractice] = flow.Session.PracticePaused ? "Resume" : "Pause";
            var focus = ui.navigatingTools ? ui.menus.Selected as Button : hovered;
            if (focus != null && focus.Visual.AbsoluteVisible && hints.TryGetValue(focus, out var hint))
                toolsHint.Text = hint;
            stepPractice.IsEnabled = flow.Session.PracticePaused;
            startRecording.IsVisible = !flow.Session.Recording && drill == null;
            stopRecording.IsVisible = flow.Session.Recording;
            if (drill is not ReviveDrill)
                replayStatus.Text = drill is PerfectBlockDrill block
                    ? $"Perfect Block    /    {block.Result}    /    {flow.Session.Playground.DelayTicks}f delay"
                    : flow.Session.ReplayStatus;
            int frames = flow.Session.Playground.ForecastFrames;
            int delay = flow.Session.Playground.DelayTicks;
            drillDelay.Text = $"Delay   {delay}f   /   {delay * 1000.0 / 60:0} ms";
            decreaseDelay.IsEnabled = delay > 0;
            increaseDelay.IsEnabled = delay < PlaygroundTools.MaxDelayTicks;
            earlier.IsEnabled = frames > 0;
            later.IsEnabled = frames < PlaygroundTools.MaxForecastFrames;
            lessDelay.IsEnabled = delay > 0;
            moreDelay.IsEnabled = delay < PlaygroundTools.MaxDelayTicks;
            var assist = drill == null ? flow.Session.Assist : default;
            launchAssist.IsEnabled = flightAssist.IsEnabled = drill == null;
            launchAssist.Text = assist.Launch ? "Launch ON" : "Launch OFF";
            flightAssist.Text = assist.Flight ? "Flight ON" : "Flight OFF";
            ButtonTint(launchAssist, assist.Launch ? PixelUiTheme.Primary : ToolFace);
            ButtonTint(flightAssist, assist.Flight ? PixelUiTheme.Primary : ToolFace);
            forecastValue.Text = frames == 0 ? "Forecast off" : $"Forecast +{frames}f";
            delayValue.Text = $"Delay {delay}t";
            delayTiming.Text = $"{delay * 1000.0 / 60:0}ms local\n~{delay * 2000.0 / 60:0}ms RTT";
        }
    }
}
