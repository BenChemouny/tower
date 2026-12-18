using System;
using System.IO;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Tower.App;
using Tower.Input;
using Tower.Presentation;
using Tower.Session.Playback;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private sealed class ReplayBrowser
    {
        private readonly TowerUi owner;
        private readonly TextRuntime name, status;
        private readonly SpriteRuntime thumbnail;
        private readonly Button[] items = new Button[9];
        private readonly Button play, previous, next;
        private string[] replays = [];
        private int replayIndex;
        private int First => replayIndex / items.Length * items.Length;
        private string replayListError, replayOpenError, previewPath;
        private PracticeReplay.Playback preview;
        private double previewClock;
        private bool previewFailed;
        public CoopWorld Preview => preview?.World;
        public ArenaFeedback Effects { get; private set; }

        public void Animate(double elapsed)
        {
            if (previewPath == null || previewFailed) return;
            previewClock += Math.Min(elapsed, .1);
            if (previewClock < 0) return;
            try
            {
                if (preview == null)
                {
                    preview = new PracticeReplay.Playback(File.ReadAllBytes(previewPath));
                    Effects = new ArenaFeedback(GameFeelTuning.Current, Preview.Tuning);
                    owner.InvalidateLevelPreview();
                }
                // Limit catch-up after stalls. Never seek or emit feedback on the live session.
                while (previewClock >= 1.0 / 60)
                {
                    previewClock -= 1.0 / 60;
                    if (preview.FrameCount == 0) continue;
                    if (!preview.Advance()) preview.Reset();
                    owner.InvalidateLevelPreview();
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or
                ArgumentException or FormatException or InvalidOperationException or System.Text.Json.JsonException)
            {
                preview = null;
                previewFailed = true;
                replayOpenError = "Preview unavailable";
            }
        }

        public ReplayBrowser(TowerUi ui, CoopLobby flow)
        {
            owner = ui;
            var page = ui.replayBrowser;
            page.Width = CanvasWidth;
            ui.PageHeading(page, "REPLAYS");
            for (int i = 0; i < items.Length; i++)
            {
                int slot = i;
                var item = items[i] = ui.Action(page, "", 24 + i % 3 * 126, 98 + i / 3 * 98, 118,
                    () => { Select(First + slot); Play(); }, 90);
                item.Visual.RollOn += (_, _) => { if (item.IsVisible) Select(First + slot); };
            }
            thumbnail = new SpriteRuntime { Texture = ui.levelPreview, X = 422, Y = 98,
                Width = CoopWorld.Width, Height = CoopWorld.Height, WidthUnits = DimensionUnitType.Absolute, HeightUnits = DimensionUnitType.Absolute };
            page.Children.Add(thumbnail);
            name = ui.ToolText(page, "", 422, 354, 420, Mint);
            name.HorizontalAlignment = RenderingLibrary.Graphics.HorizontalAlignment.Center;
            name.MaxNumberOfLines = 2;
            name.IsTruncatingWithEllipsisOnLastLine = true;
            status = ui.ToolText(page, "", 28, 80, 800, Amber);
            ui.Action(page, "Back", 28, 416, 120, () => flow.OpenSubmenu(MainSubmenu.Tools));
            previous = ui.Action(page, "<", 270, 416, 54, () => Select(First - items.Length));
            next = ui.Action(page, ">", 338, 416, 54, () => Select(First + items.Length));
            play = ui.Action(page, "Play", 508, 416, 248, Play);
            void Play()
            {
                if (replays.Length > 0) replayOpenError = flow.OpenReplay(replays[replayIndex]);
            }
        }

        public void Open(CoopLobby flow)
        {
            replayIndex = 0;
            previewPath = null;
            preview = null;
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

        private void Select(int index)
        {
            if (index < 0 || index >= replays.Length) return;
            replayIndex = index;
            replayOpenError = null;
            items[index - First].IsVisible = true;
            owner.menus.Focus(items[index - First]);
        }

        public bool Navigate(HostInput input)
        {
            var last = input.PreviousPad;
            bool Press(Buttons b) => input.GamePad.IsButtonDown(b) && last.IsButtonUp(b);
            if (replays.Length == 0 || !input.IsActive) return false;
            int slot = Array.IndexOf(items, owner.menus.Selected as Button);

            int dx = input.Pressed(Keys.Right) || Press(Buttons.DPadRight) || Press(Buttons.LeftThumbstickRight) ? 1 :
                input.Pressed(Keys.Left) || Press(Buttons.DPadLeft) || Press(Buttons.LeftThumbstickLeft) ? -1 : 0;
            int dy = input.Pressed(Keys.Down) || Press(Buttons.DPadDown) || Press(Buttons.LeftThumbstickDown) ? 1 :
                input.Pressed(Keys.Up) || Press(Buttons.DPadUp) || Press(Buttons.LeftThumbstickUp) ? -1 : 0;
            if (dx == 0 && dy == 0) return false;
            if (slot < 0)
            {
                Select(replayIndex);
                return true;
            }
            int destination = Math.Clamp(First + slot + dx + 3 * dy, 0, replays.Length - 1);
            if (destination != replayIndex) owner.audio.Play("ui-focus", .16f);
            Select(destination);
            return true;
        }

        public void Refresh()
        {
            bool any = replays.Length > 0;
            int focused = Array.IndexOf(items, owner.menus.Selected as Button);
            if (focused >= 0 && First + focused < replays.Length && First + focused != replayIndex)
                Select(First + focused);
            for (int i = 0; i < items.Length; i++)
            {
                int index = First + i;
                var item = items[i];
                item.IsVisible = index < replays.Length;
                if (!item.IsVisible) continue;
                string file = Path.GetFileNameWithoutExtension(replays[index]);
                item.Text = file.StartsWith("play-") && file.Length >= 20
                    ? $"{file[5..9]}-{file[9..11]}-{file[11..13]}\n{file[14..16]}:{file[16..18]}:{file[18..20]}"
                    : Safe(file, 12);
                ButtonTint(item, index == replayIndex ? PixelUiTheme.Primary : PixelUiTheme.Button);
            }
            previous.IsVisible = next.IsVisible = replays.Length > items.Length;
            previous.IsEnabled = First > 0;
            next.IsEnabled = First + items.Length < replays.Length;
            play.IsVisible = any;
            string path = any ? replays[replayIndex] : null;
            if (previewPath != path)
            {
                previewPath = path;
                preview = null;
                // Debounce rapid pointer and D-pad travel across the grid.
                previewFailed = false;
                previewClock = -.125;
            }
            thumbnail.Visible = Preview != null;
            name.Text = any ? $"Recording {replayIndex + 1} / {replays.Length}" : "";
            status.Y = any ? 390 : 224;
            status.HorizontalAlignment = RenderingLibrary.Graphics.HorizontalAlignment.Center;
            status.Text = replayOpenError ?? replayListError ?? (any ? "" : "No recordings");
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
        private const int Left = 32, Right = 832, TrackY = 416;
        private MouseState previousReplayMouse;
        private bool scrubbingReplay;
        private int replayFrameCount;
        private readonly Action<int> seekReplay;

        public ReplayTimeline(TowerUi ui, CoopLobby flow)
        {
            owner = ui;
            seekReplay = flow.Session.SeekReplay;
            var page = ui.replayControls;
            Rect(page, 0, 0, CanvasWidth, 38, ToolSteel);
            Rect(page, 0, 402, CanvasWidth, 78, ToolSteel);
            ui.ToolText(page, "REPLAY", 22, 10, 90, Mint);
            replayPlaybackStatus = ui.ToolText(page, "", 118, 10, 435, Ink);
            replayPlaybackStatus.MaxNumberOfLines = 1;
            replayPlaybackStatus.IsTruncatingWithEllipsisOnLastLine = true;
            replayInput = ui.ToolText(page, "", 566, 10, 282, Mint, .8f);
            replayInput.MaxNumberOfLines = 1;
            replayInput.IsTruncatingWithEllipsisOnLastLine = true;
            Rect(page, Left, TrackY - 2, Right - Left, 4, ToolLine);
            replayTimelineProgress = new RectangleRuntime { X = Left, Y = TrackY - 2, Height = 4, FillColor = Mint, IsFilled = true, StrokeWidth = 0 };
            replayTimelineThumb = new RectangleRuntime { Y = TrackY - 7, Width = 8, Height = 14, FillColor = Ink, IsFilled = true, StrokeWidth = 0 };
            page.Children.Add(replayTimelineProgress);
            page.Children.Add(replayTimelineThumb);
            pauseReplay = ui.Action(page, "Pause", 296, 434, 136, flow.Session.TogglePracticePause, 34);
            replaySpeed = ui.Action(page, "", 442, 434, 102, flow.Session.CycleReplaySpeed, 34);
            replayDisplay = ui.Action(page, "", 690, 434, 142, flow.CycleDisplay, 34);
        }

        public void Refresh(CoopLobby flow)
        {
            bool canAdvance = flow.Session.ReplayError == null && flow.Session.ReplayFrame < flow.Session.ReplayLength;
            pauseReplay.Text = flow.Session.PracticePaused ? "RESUME" : "PAUSE";
            pauseReplay.IsEnabled = canAdvance;
            replayFrameCount = flow.Session.ReplayLength;
            float progress = flow.Session.ReplayFrame / (float)Math.Max(1, replayFrameCount);
            replayTimelineProgress.Width = (int)Math.Round(progress * (Right - Left));
            replayTimelineThumb.X = Left + replayTimelineProgress.Width - 4;
            replayDisplay.Text = DisplayLabel(flow.Display);
            replaySpeed.Text = $"RATE {flow.Session.ReplaySpeed:0.##}X";
            replayInput.Text = "Input    " + ReplayInputLabel(flow.Session.ReplayFrame, flow.Session.ReplayInput);
            replayPlaybackStatus.Text = flow.Session.ReplayError ??
                $"{(canAdvance ? flow.Session.PracticePaused ? "Paused" : "Playing" : "Complete")}    {flow.Session.ReplayFrame} / {replayFrameCount}";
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
                    Math.Abs(y - TrackY) <= 12 && x >= Left - 5 && x <= Right + 5;
                if (began || scrubbingReplay && mouse.X != previousReplayMouse.X)
                {
                    float progress = Math.Clamp((x - Left) / (Right - Left), 0, 1);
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
                .Replace(", ", " + ")
                .Replace("SpawnArcher", "+Archer")
                .Replace("SpawnFlyingEye", "+Flying Eye")
                .Replace("SpawnBellEye", "+BellEye");
        }
    }
}
