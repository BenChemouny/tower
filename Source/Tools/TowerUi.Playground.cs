using System;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Tower.App;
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
        private readonly Button scenariosTabButton, toggleDrill, resetDrill, decreaseDelay, increaseDelay;
        private readonly TextRuntime drillDelay, drillResult, drillScores, drillHelp;
        private readonly Button inspectTabButton, timingTabButton, effectsTabButton, effectsToggle;
        private readonly TextRuntime lightingLabel, status;
        private readonly Button[] weaponButtons = new Button[PlayerAppearance.Weapons.Length];
        private readonly TextRuntime weaponLabel;
        private readonly Button[] lightingButtons = new Button[3];
        private enum PlaygroundTab { Inspect, Timing, Effects, Scenarios }
        private PlaygroundTab selectedPlaygroundTab;
        private readonly TextRuntime practiceText, playgroundPose, replayStatus, toolsHint;
        private readonly TowerUi ui;
        private readonly TextRuntime forecastValue, delayValue, delayTiming;
        private readonly Button earlier, later, lessDelay, moreDelay;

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
            inspectTab = ui.PracticeTabPanel();
            timingTab = ui.PracticeTabPanel();
            effectsTab = ui.PracticeTabPanel();
            scenariosTab = ui.PracticeTabPanel();
            ui.ToolText(scenariosTab, "PERFECT BLOCK", x, 119, w, Mint);
            toggleDrill = ui.ToolButton(scenariosTab, "", x, 144, w, flow.Session.ToggleBlockDrill);
            drillHelp = ui.ToolText(scenariosTab, "", x, 179, w, Muted, .79f);
            drillDelay = ui.ToolText(scenariosTab, "", x, 230, w, Ink, .86f);
            decreaseDelay = ui.ToolButton(scenariosTab, "-1 frame", x, 253, 102, () => flow.Session.AdjustPlaygroundDelay(-1));
            increaseDelay = ui.ToolButton(scenariosTab, "+1 frame", x + 106, 253, 102, () => flow.Session.AdjustPlaygroundDelay(1));
            drillResult = ui.ToolText(scenariosTab, "", x, 293, w, Mint);
            drillScores = ui.ToolText(scenariosTab, "", x, 318, w, Ink, .80f);
            resetDrill = ui.ToolButton(scenariosTab, "Reset / R", x, 389, w, flow.Session.ResetPractice);
            ui.ToolText(inspectTab, "ACTOR", x, 120, w, Mint);
            ui.ToolText(inspectTab, "State\nVelocity X / Y\nDodge / CD\nCoyote\nJump buf / hold\nCatch stop\nFeather / pad\nMiracle tick\nLast edge", x, 146, 110, Muted, .82f);
            practiceText = ui.ToolText(inspectTab, "", x + 116, 146, w - 116, Ink, .82f);
            playgroundPose = ui.ToolText(inspectTab, "", x, 309, w, Mint);
            ui.ToolText(inspectTab, "Cyan body  /  Red hit zone\nGreen pickup  /  Pink pivot", x, 368, w, Muted, .78f);
            forecastValue = ui.ToolText(timingTab, "", x, 124, w, Ink);
            earlier = ui.ToolButton(timingTab, "-1", x, 154, 65, () => flow.Session.Playground.AdjustForecast(-1));
            later = ui.ToolButton(timingTab, "+1", x + 69, 154, 65, () => flow.Session.Playground.AdjustForecast(1));
            ui.ToolText(timingTab, "Purple forecast holds the current input.", x, 191, w, Muted, .82f);
            delayValue = ui.ToolText(timingTab, "", x, 252, w, Ink);
            lessDelay = ui.ToolButton(timingTab, "-1", x, 282, 65, () => flow.Session.AdjustPlaygroundDelay(-1));
            moreDelay = ui.ToolButton(timingTab, "+1", x + 69, 282, 65, () => flow.Session.AdjustPlaygroundDelay(1));
            delayTiming = ui.ToolText(timingTab, "", x, 320, w, Muted);
            lightingLabel = ui.ToolText(effectsTab, "SCENE LIGHTING", x, 129, w, Mint);
            string[] lightLabels = ["Original", "Light only", "Final"];
            int[] offsets = [0, 70, 151], widths = [68, 79, 57];
            foreach (var view in Enum.GetValues<LightingView>())
            {
                int i = (int)view;
                lightingButtons[i] = ui.ToolButton(effectsTab, lightLabels[i], x + offsets[i], 157, widths[i],
                    () => flow.SelectLighting(view));
            }
            ui.ToolText(effectsTab, "GAME FEEL", x, 225, w, Mint);
            effectsToggle = ui.ToolButton(effectsTab, "", x, 253, w, flow.TogglePlaygroundEffects);
            ui.ToolText(effectsTab, "Hitstop, screen shake, sprite effects and layered audio.", x, 293, w, Muted);
            weaponLabel = ui.ToolText(page, "WEAPON", 12, 386, 64, Mint, .8f);
            foreach (var weapon in Enum.GetValues<PracticeWeapon>())
            {
                int index = (int)weapon;
                weaponButtons[index] = ui.ToolButton(page, $"{index + 1}  {PlayerAppearance.Weapons[index]}",
                    80 + index * 104, 381, 100, () => flow.Session.ChangePlaygroundWeapon(weapon), 23);
            }
            replayStatus = ui.ToolText(page, "", 12, 407, 460, Amber, .76f);
            toolsHint = ui.ToolText(page, "F8 / Start   Navigate", 474, 403, 155, Muted, .76f);
            displayMode = ui.ToolButton(page, "", 210, 441, 100, flow.CycleDisplay);
            pausePractice = ui.ToolButton(page, "", 320, 441, 100, flow.Session.TogglePracticePause);
            stepPractice = ui.ToolButton(page, "STEP / .", 424, 441, 80, flow.Session.RequestPracticeStep);
            startRecording = ui.ToolButton(page, "RECORD", 516, 441, 108, flow.Session.TogglePracticeRecording);
            stopRecording = ui.ToolButton(page, "END RECORD", 516, 441, 108, flow.Session.TogglePracticeRecording);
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
            var drill = flow.Session.BlockDrill;
            weaponLabel.Visible = drill == null;
            for (int i = 0; i < weaponButtons.Length; i++)
            {
                var button = weaponButtons[i];
                button.IsVisible = drill == null;
                button.IsEnabled = flow.Session.CanChangeWeapon;
                ButtonTint(button, i == (int)world.EquippedWeapon ? PixelUiTheme.Primary : ToolFace);
            }
            scenariosTab.Visible = selectedPlaygroundTab == PlaygroundTab.Scenarios;
            ButtonTint(scenariosTabButton, scenariosTab.Visible ? PixelUiTheme.Primary : ToolFace);
            toggleDrill.Text = drill == null ? "Start drill" : "Return to level";
            toggleDrill.IsEnabled = !flow.Session.Recording;
            resetDrill.IsVisible = drill != null;
            int window = world.Tuning.Peltast.PerfectBlock.WindowTicks;
            drillHelp.Text = flow.Session.Recording ? "End recording to start." :
                $"You are on the left.\nHold X or Z to guard.\nWindow  {window} frames";
            drillResult.Text = drill?.Result ?? "Stationary archer";
            drillScores.Text = drill == null ? "One shot every 2.5s.\nDelay changes reset scores." :
                $"Perfect    {drill.Perfect}\nBlocked   {drill.Normal}\nMissed    {drill.Missed}";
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
                $"{actor.MiracleTick}\n{(lastPracticeEdge == 0 ? "-" : Safe(lastPracticeEdge.ToString(), 12))}";
            var drawn = flow.DrawnPlaygroundPose;
            playgroundPose.Text = $"Sim {actor.X / (float)CoopWorld.Scale:0.0} {actor.Y / (float)CoopWorld.Scale:0.0}\n" +
                $"Draw {drawn.X / CoopWorld.Scale} {drawn.Y / CoopWorld.Scale}";
            displayMode.Text = DisplayLabel(flow.Display);
            pausePractice.Text = flow.Session.PracticePaused ? "RESUME" : "PAUSE";
            stepPractice.IsEnabled = flow.Session.PracticePaused;
            startRecording.IsVisible = !flow.Session.Recording && drill == null;
            stopRecording.IsVisible = flow.Session.Recording;
            replayStatus.Text = drill == null ? flow.Session.ReplayStatus :
                $"Perfect Block    /    {drill.Result}    /    {flow.Session.Playground.DelayTicks}f delay";
            int frames = flow.Session.Playground.ForecastFrames;
            int delay = flow.Session.Playground.DelayTicks;
            drillDelay.Text = $"Delay   {delay}f   /   {delay * 1000.0 / 60:0} ms";
            decreaseDelay.IsEnabled = delay > 0;
            increaseDelay.IsEnabled = delay < PlaygroundTools.MaxDelayTicks;
            earlier.IsEnabled = frames > 0;
            later.IsEnabled = frames < PlaygroundTools.MaxForecastFrames;
            lessDelay.IsEnabled = delay > 0;
            moreDelay.IsEnabled = delay < PlaygroundTools.MaxDelayTicks;
            forecastValue.Text = frames == 0 ? "Forecast off" : $"Forecast +{frames}f";
            delayValue.Text = $"Delay {delay}t";
            delayTiming.Text = $"{delay * 1000.0 / 60:0}ms local\n~{delay * 2000.0 / 60:0}ms RTT";
        }
    }
}
