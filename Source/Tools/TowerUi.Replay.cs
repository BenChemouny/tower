using System;
using System.IO;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Microsoft.Xna.Framework.Input;
using Tower.App;
using Tower.Session.Playback;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private sealed class ReplayBrowser
    {
        private readonly TextRuntime replaySelection, replayBrowserStatus;
        private readonly Button previousReplay, nextReplay, playReplay;
        private string[] replays = Array.Empty<string>();
        private int replayIndex;
        private string replayListError, replayOpenError;

        public ReplayBrowser(TowerUi ui, CoopLobby flow)
        {
            ui.Header(ui.replayBrowser, "PLAY REPLAY", "Debug Playground recordings");
            previousReplay = ui.Action(ui.replayBrowser, "<", 36, 132, 42, () => SelectReplay(-1));
            nextReplay = ui.Action(ui.replayBrowser, ">", 562, 132, 42, () => SelectReplay(1));
            replaySelection = ui.Label(ui.replayBrowser, "", 92, 144, Mint);
            replaySelection.Width = 456;
            replaySelection.WidthUnits = DimensionUnitType.Absolute;
            replaySelection.MaxNumberOfLines = 1;
            replaySelection.IsTruncatingWithEllipsisOnLastLine = true;
            replayBrowserStatus = ui.ConnectionLabel(ui.replayBrowser, 187);
            playReplay = ui.Action(ui.replayBrowser, "PLAY", 36, 244, 142, () =>
            {
                if (replays.Length > 0)
                    replayOpenError = flow.OpenReplay(replays[replayIndex]);
            });
            ui.Action(ui.replayBrowser, "BACK", 36, 418, 100, () => flow.OpenSubmenu(MainSubmenu.Tools));
        }

        public void Open(CoopLobby flow)
        {
            replayIndex = 0;
            replayListError = replayOpenError = null;
            replays = Array.Empty<string>();
            try
            {
                replays = Directory.GetFiles(PracticeReplay.DirectoryPath, "*.replay");
                Array.Sort(replays, (left, right) => StringComparer.Ordinal.Compare(right, left));
            }
            catch (DirectoryNotFoundException)
            {
                // The folder is created by the first recording.
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                replayListError = "Could not read the replay folder.";
                Console.Error.WriteLine(failure.Message);
            }
            flow.OpenSubmenu(MainSubmenu.Replays);
        }

        private void SelectReplay(int offset)
        {
            replayIndex = Math.Clamp(replayIndex + offset, 0, Math.Max(0, replays.Length - 1));
            replayOpenError = null;
        }

        public void Refresh()
        {
            bool hasReplay = replays.Length > 0;
            previousReplay.IsEnabled = replayIndex > 0;
            nextReplay.IsEnabled = replayIndex < replays.Length - 1;
            playReplay.IsEnabled = hasReplay;
            replaySelection.Text = hasReplay ? Safe(Path.GetFileName(replays[replayIndex]), 55) : "";
            replayBrowserStatus.Text = replayOpenError ?? replayListError ??
                (hasReplay ? $"Recording {replayIndex + 1} / {replays.Length}" : "Record a run in Debug Playground to play it here.");
        }
    }

    private sealed class ReplayTimeline
    {
        private readonly TowerUi owner;
        private readonly TextRuntime replayPlaybackStatus;
        private readonly Button pauseReplay;
        private readonly Button replayDisplay;
        private readonly Button replaySpeed;
        private readonly TextRuntime replayInput;
        private readonly RectangleRuntime replayTimelineProgress, replayTimelineThumb;
        private const int ReplayTrackTop = 49, ReplayTrackBottom = 354;
        private const int ReplayTrackX = RightPanel + 19;
        private MouseState previousReplayMouse;
        private bool scrubbingReplay;
        private int replayFrameCount;
        private readonly Action<int> seekReplay;

        public ReplayTimeline(TowerUi ui, CoopLobby flow)
        {
            owner = ui;
            const int replayInset = 8, replayPanelWidth = SideWidth - 2 * replayInset;
            seekReplay = flow.Session.SeekReplay;
            ui.SidePanelText(ui.replayControls, "TIMELINE", RightPanel + replayInset, 18, Mint);
            Rect(ui.replayControls, ReplayTrackX - 2, ReplayTrackTop, 5, ReplayTrackBottom - ReplayTrackTop, Muted * .38f);
            replayTimelineProgress = new RectangleRuntime
            {
                X = ReplayTrackX - 2,
                Y = ReplayTrackTop,
                Width = 5,
                Height = 0,
                FillColor = Mint,
                IsFilled = true,
                StrokeWidth = 0
            };
            replayTimelineThumb = new RectangleRuntime
            {
                X = ReplayTrackX - 7,
                Y = ReplayTrackTop - 3,
                Width = 15,
                Height = 7,
                FillColor = Ink,
                IsFilled = true,
                StrokeWidth = 0
            };
            ui.replayControls.Children.Add(replayTimelineProgress);
            ui.replayControls.Children.Add(replayTimelineThumb);
            pauseReplay = ui.Action(ui.replayControls, "PAUSE", RightPanel + replayInset, 368, replayPanelWidth,
                flow.Session.TogglePracticePause, height: 24);
            replaySpeed = ui.Action(ui.replayControls, "", RightPanel + replayInset, 397, replayPanelWidth,
                flow.Session.CycleReplaySpeed, height: 24);
            replayDisplay = ui.Action(ui.replayControls, "", replayInset, 187, replayPanelWidth, flow.CycleDisplay, height: 24);

            ui.SidePanelText(ui.replayControls, "INPUT", RightPanel + 39, 46, Mint).Width = SideWidth - 47;
            replayInput = ui.SidePanelText(ui.replayControls, "", RightPanel + 39, 66, Ink);
            replayInput.Width = SideWidth - 47;
            replayPlaybackStatus = ui.SidePanelText(ui.replayControls, "", replayInset, 137, Amber);
            replayPlaybackStatus.MaxNumberOfLines = 5;
            replayPlaybackStatus.IsTruncatingWithEllipsisOnLastLine = true;
        }

        public void Refresh(CoopLobby flow)
        {
            bool canAdvance = flow.Session.ReplayError == null && flow.Session.ReplayFrame < flow.Session.ReplayLength;
            pauseReplay.Text = flow.Session.PracticePaused ? "RESUME" : "PAUSE";
            pauseReplay.IsEnabled = canAdvance;
            replayFrameCount = flow.Session.ReplayLength;
            float progress = flow.Session.ReplayFrame / (float)Math.Max(1, replayFrameCount);
            replayTimelineProgress.Height = progress * (ReplayTrackBottom - ReplayTrackTop);
            replayTimelineThumb.Y = ReplayTrackTop + replayTimelineProgress.Height - 3;
            replayDisplay.Text = DisplayLabel(flow.Display);
            replaySpeed.Text = $"RATE {flow.Session.ReplaySpeed:0.##}X";
            replayInput.Text = ReplayInputLabel(flow.Session.ReplayFrame, flow.Session.ReplayInput);
            replayPlaybackStatus.Text = flow.Session.ReplayError ??
                (canAdvance ? flow.Session.PracticePaused ? "Paused" : "Playing" : "Replay complete");
        }

        public void UpdatePointer(bool active)
        {
            var mouse = Mouse.GetState();
            if (!active || !owner.replayControls.Visible || replayFrameCount == 0)
                scrubbingReplay = false;
            else
            {
                float zoom = owner.gum.Renderer.Camera.Zoom;
                float x = mouse.X / zoom - owner.canvas.X;
                float y = mouse.Y / zoom - owner.canvas.Y;
                bool pressed = mouse.LeftButton == ButtonState.Pressed;
                bool began = pressed && previousReplayMouse.LeftButton == ButtonState.Released &&
                    Math.Abs(x - ReplayTrackX) <= 15 && y >= ReplayTrackTop - 6 && y <= ReplayTrackBottom + 6;
                if (began || scrubbingReplay && mouse.Y != previousReplayMouse.Y)
                {
                    float progress = Math.Clamp((y - ReplayTrackTop) / (ReplayTrackBottom - ReplayTrackTop), 0, 1);
                    seekReplay((int)MathF.Round(progress * replayFrameCount));
                }
                scrubbingReplay = pressed && (began || scrubbingReplay);
            }
            previousReplayMouse = mouse;
        }

        private static string ReplayInputLabel(int frame, CoopInput input)
        {
            if (frame == 0)
                return "Initial state";
            if (input == 0)
                return "None";

            return input.ToString()
                .Replace(", ", "\n")
                .Replace("SpawnArcher", "+Archer")
                .Replace("SpawnFlyingEye", "+Flying Eye")
                .Replace("SpawnBellEye", "+BellEye");
        }
    }
}
