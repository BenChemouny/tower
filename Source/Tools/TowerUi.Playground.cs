using System;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Tower.App;
using Tower.Presentation;
using Tower.Session.Playback;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private sealed class PlaygroundPanel
    {
        private CoopWorld lastPracticeWorld;
        private CoopInput lastPracticeEdge;
        private readonly Button displayMode, pausePractice, stepPractice, startRecording, stopRecording;
        private readonly ContainerRuntime inspectTab, timingTab, effectsTab;
        private readonly Button inspectTabButton, timingTabButton, effectsTabButton, effectsToggle;
        private readonly TextRuntime lightingLabel;
        private readonly Button[] lightingButtons = new Button[3];
        private enum PlaygroundTab { Inspect, Timing, Effects }
        private PlaygroundTab selectedPlaygroundTab;
        private readonly TextRuntime practiceText, playgroundPose, replayStatus;
        private readonly TextRuntime forecastValue, delayValue, delayTiming;
        private readonly Button earlier, later, lessDelay, moreDelay;

        public PlaygroundPanel(TowerUi ui, CoopLobby flow)
        {
            const int sideInset = 8, sideContent = SideWidth - 2 * sideInset;
            const int inspectX = RightPanel + sideInset;
            ui.SidePanelText(ui.practice, "TABS / F5", sideInset, 139, Mint);
            inspectTabButton = ui.Action(ui.practice, "INSPECT", sideInset, 160, sideContent,
                () => selectedPlaygroundTab = PlaygroundTab.Inspect, height: 24);
            timingTabButton = ui.Action(ui.practice, "TIMING", sideInset, 188, sideContent,
                () => selectedPlaygroundTab = PlaygroundTab.Timing, height: 24);
            effectsTabButton = ui.Action(ui.practice, "EFFECTS", sideInset, 216, sideContent,
                () => selectedPlaygroundTab = PlaygroundTab.Effects, height: 24);

            inspectTab = ui.PracticeTabPanel();
            timingTab = ui.PracticeTabPanel();
            effectsTab = ui.PracticeTabPanel();

            ui.SidePanelText(inspectTab, "Cyan body\nRed hit zone\nGreen pickup\nPink pivot", sideInset, 255, Muted);
            practiceText = ui.SidePanelText(inspectTab, "", inspectX, 109, Ink);
            playgroundPose = ui.SidePanelText(inspectTab, "", inspectX, 252, Mint);

            forecastValue = ui.SidePanelText(timingTab, "", sideInset, 252, new Color(220, 174, 255));
            earlier = ui.Action(timingTab, "-", sideInset, 270, 44, () => flow.Session.Playground.AdjustForecast(-1), height: 22);
            later = ui.Action(timingTab, "+", sideInset + 52, 270, 44, () => flow.Session.Playground.AdjustForecast(1), height: 22);
            ui.SidePanelText(timingTab, "Purple forecast\nHolds input", sideInset, 296, Muted);
            delayValue = ui.SidePanelText(timingTab, "", inspectX, 109, Ink);
            lessDelay = ui.Action(timingTab, "-", inspectX, 128, 44, () => flow.Session.Playground.AdjustDelay(-1), height: 22);
            moreDelay = ui.Action(timingTab, "+", inspectX + 52, 128, 44, () => flow.Session.Playground.AdjustDelay(1), height: 22);
            delayTiming = ui.SidePanelText(timingTab, "", inspectX, 156, Muted);

            effectsToggle = ui.Action(effectsTab, "", sideInset, 253, sideContent, flow.TogglePlaygroundEffects, height: 26);
            ui.SidePanelText(effectsTab, "Off keeps base\nsound cues.", sideInset, 289, Muted);
            ui.SidePanelText(effectsTab, "Hitstop\nScreen shake\nSprite effects\nAudio layers\nand pitch", inspectX, 109, Mint);

            lightingLabel = ui.SidePanelText(effectsTab, "LIGHTING", inspectX, 189, Mint);
            string[] lightLabels = ["ORIGINAL", "LIGHT ONLY", "FINAL"];
            foreach (var view in Enum.GetValues<LightingView>())
                lightingButtons[(int)view] = ui.Action(effectsTab, lightLabels[(int)view], inspectX, 211 + 30 * (int)view,
                    sideContent, () => flow.SelectLighting(view), height: 25);

            replayStatus = ui.SidePanelText(ui.practice, "", sideInset, 379, Amber);
            replayStatus.MaxNumberOfLines = 4;
            replayStatus.IsTruncatingWithEllipsisOnLastLine = true;

            displayMode = ui.Action(ui.practice, "", inspectX, 310, sideContent, flow.CycleDisplay, height: 24);
            pausePractice = ui.Action(ui.practice, "", inspectX, 338, sideContent, flow.Session.TogglePracticePause, height: 24);
            stepPractice = ui.Action(ui.practice, "STEP / .", inspectX, 366, sideContent, flow.Session.RequestPracticeStep, height: 24);
            startRecording = ui.Action(ui.practice, "START REC", inspectX, 394, sideContent, flow.Session.TogglePracticeRecording, height: 24);
            stopRecording = ui.Action(ui.practice, "END REC", inspectX, 394, sideContent, flow.Session.TogglePracticeRecording, height: 24);
        }

        public void Refresh(CoopLobby flow, CoopWorld world, CoopWorld.Actor actor)
        {
            if (!ReferenceEquals(lastPracticeWorld, world))
            {
                lastPracticeWorld = world;
                lastPracticeEdge = 0;
                if (flow.InspectLighting)
                    selectedPlaygroundTab = PlaygroundTab.Effects;
            }
            inspectTab.Visible = selectedPlaygroundTab == PlaygroundTab.Inspect;
            timingTab.Visible = selectedPlaygroundTab == PlaygroundTab.Timing;
            effectsTab.Visible = selectedPlaygroundTab == PlaygroundTab.Effects;
            ButtonTint(inspectTabButton, inspectTab.Visible ? PixelUiTheme.Primary : PixelUiTheme.Button);
            ButtonTint(timingTabButton, timingTab.Visible ? PixelUiTheme.Primary : PixelUiTheme.Button);
            ButtonTint(effectsTabButton, effectsTab.Visible ? PixelUiTheme.Primary : PixelUiTheme.Button);
            lightingLabel.Visible = flow.InspectLighting;
            for (int i = 0; i < lightingButtons.Length; i++)
            {
                var button = lightingButtons[i];
                button.IsVisible = flow.InspectLighting;
                ButtonTint(button, (int)flow.Lighting == i ? PixelUiTheme.Primary : PixelUiTheme.Button);
            }
            effectsToggle.Text = flow.PlaygroundEffects ? "FX ON" : "FX OFF";
            if (actor.Pressed != 0)
                lastPracticeEdge = (CoopInput)actor.Pressed;
            int age = actor.Dash != 0 ? world.ActionTick - actor.DashStarted + 1 : 0;
            string move = actor.CatchStop > 0 ? "CATCH STOP" : actor.Slide != 0 ? "SLIDE" :
                age > world.Tuning.Player.DodgeTicks ? "STALL" : actor.Dash != 0 ? "DODGE" :
                actor.Ledge != 0 ? "LEDGE" : actor.Boost > 0 ? "BOOST" : "FREE";
            practiceText.Text = $"Tick {world.Tick}\n{move}\nDodge {age} / {actor.Cooldown}\n" +
                $"VX {actor.Vx}\nVY {actor.Vy}\nCoyote {actor.Coyote}\n" +
                $"Jump {actor.JumpBuffer} / {actor.JumpHold}\nCatch {actor.CatchStop}\n" +
                $"Feather {actor.Wings} Pad {actor.LastPad}\nMiracle {actor.MiracleTick}\n" +
                $"Edge {(lastPracticeEdge == 0 ? "-" : Safe(lastPracticeEdge.ToString(), 10))}";
            var drawn = flow.DrawnPlaygroundPose;
            playgroundPose.Text = $"Sim {actor.X / (float)CoopWorld.Scale:0.0} {actor.Y / (float)CoopWorld.Scale:0.0}\n" +
                $"Draw {drawn.X / CoopWorld.Scale} {drawn.Y / CoopWorld.Scale}\nFrame 0 (static)";
            displayMode.Text = DisplayLabel(flow.Display);
            pausePractice.Text = flow.Session.PracticePaused ? "RESUME" : "PAUSE";
            stepPractice.IsEnabled = flow.Session.PracticePaused;
            startRecording.IsVisible = !flow.Session.Recording;
            stopRecording.IsVisible = flow.Session.Recording;
            string status = flow.Session.ReplayStatus;
            replayStatus.Text = status.Length > 22 && status.EndsWith(".replay", StringComparison.Ordinal)
                ? $"Saved replay\n{status[..11]}\n{status[11..22]}\n{status[22..]}"
                : status;
            int frames = flow.Session.Playground.ForecastFrames;
            int delay = flow.Session.Playground.DelayTicks;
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
