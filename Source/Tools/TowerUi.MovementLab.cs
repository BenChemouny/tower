using System;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Tower.App;
using Tower.Input;
using Microsoft.Xna.Framework.Input;
using Tower.Presentation;
using Tower.Session.Practice;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private sealed class MovementLabPanel
    {
        private readonly Button[] stations = new Button[MovementLab.Stations.Length];
        private readonly Button retry, feed, pause, step, ghostSpeed, traceButton;
        private readonly TextRuntime status, instructions, lastAction, details, cue, toolsHint;
        private readonly SpriteRuntime[,] directions = new SpriteRuntime[2, MovementLab.InputWindow];
        private readonly TextRuntime[,,] actions = new TextRuntime[2, MovementLab.InputWindow, 3];
        private readonly TextRuntime legend, combo, numberHint;
        private readonly RectangleRuntime cursor;
        private readonly TowerUi ui;
        private MovementLab.Drill? preview, active;
        private bool trace;
        private double elapsed;
        private float cursorStart;
        private int targetY;
        private const int RowY = 78, RowStep = 26;

        public MovementLabPanel(TowerUi ui, CoopLobby flow)
        {
            this.ui = ui;
            var layer = ui.movementLab;
            status = ui.ToolShell(layer, "MOVEMENT LAB", flow);
            cue = ui.ToolText(layer, "", 244, 12, 380, Ink, .8f);
            legend = ui.ToolText(layer, "", 368, 12, 268, Mint, .76f);
            legend.MaxNumberOfLines = 1;
            status.X = 644;
            status.Width = 210;
            ui.ToolText(layer, "DRILLS", 646, 50, 130, Mint);
            numberHint = ui.ToolText(layer, "1 - 7", 800, 51, 56, Muted, .76f);
            for (int i = 0; i < stations.Length; i++)
            {
                var drill = (MovementLab.Drill)i;
                var row = ui.ToolButton(layer, MovementLab.Stations[i].Name, 648, RowY + i * RowStep, 201,
                    () => flow.Session.SelectMovementDrill(drill), 24);
                row.Visual.RollOn += (_, _) => preview = drill;
                row.Visual.RollOff += (_, _) => { if (preview == drill) preview = null; };
                stations[i] = row;
            }
            cursor = new RectangleRuntime { X = 639, Y = RowY + 4, Width = 3, Height = 16,
                IsFilled = true, StrokeWidth = 0, FillColor = Mint };
            layer.Children.Add(cursor);
            instructions = ui.ToolText(layer, "", 645, 270, 204, Ink, .8f);
            details = ui.ToolText(layer, "", 645, 264, 208, Ink, .76f);
            lastAction = ui.ToolText(layer, "", 645, 375, 207, Amber, .82f);
            traceButton = ui.ToolButton(layer, "TRACE", 644, 397, 100, () => trace = !trace);
            feed = ui.ToolButton(layer, "FEED / T", 749, 397, 102, () => flow.Session.Lab?.FeedArrow());
            retry = ui.ToolButton(layer, "RETRY / R", 211, 441, 97, flow.Session.ResetPractice);
            pause = ui.ToolButton(layer, "PAUSE", 318, 441, 92, flow.Session.TogglePracticePause);
            step = ui.ToolButton(layer, "STEP / .", 414, 441, 78, flow.Session.RequestPracticeStep);
            ghostSpeed = ui.ToolButton(layer, "", 501, 441, 126, () => flow.Session.Lab?.ToggleGhostSpeed());
            toolsHint = ui.ToolText(layer, "F8 / Start   Navigate", 642, 446, 164, Muted, .75f);
            Rect(layer, 0, 345, 632, 84, ToolSteel);
            ui.ToolText(layer, "YOU", 10, 364, 48, Mint, .8f);
            ui.ToolText(layer, "GHOST", 10, 398, 48, ArenaView.MovementGhostColor, .8f);
            for (int i = 0; i < MovementLab.InputWindow; i++)
            {
                int x = 60 + i * 35;
                Rect(layer, x, 358, 1, 68, ToolLine);
                for (int row = 0; row < 2; row++)
                {
                    int y = 359 + row * 34;
                    var tile = Tile(ui.glass.Inputs, x + 2, y);
                    directions[row, i] = tile;
                    layer.Children.Add(tile);
                    for (int j = 0; j < 3; j++)
                    {
                        var label = ui.ToolText(layer, "", x + 2 + (j + 1) % 2 * 16, y + (j + 1) / 2 * 16, 16,
                            row == 0 ? Mint : ArenaView.MovementGhostColor, .72f);
                        label.HorizontalAlignment = RenderingLibrary.Graphics.HorizontalAlignment.Center;
                        actions[row, i, j] = label;
                    }
                }
            }
            Rect(layer, 60, 391, 560, 1, ToolLine);
            combo = ui.ToolText(layer, "", 645, 269, 208, Mint);
            instructions.Y = 302;
            instructions.MaxNumberOfLines = 4;
        }

        // Keep direction arrows from the packed input sheet, and label actions
        // from the current profile. The ghost and player use the same legend.
        private const int East = 4 * 34 + 2, North = 4 * 34 + 1, South = 4 * 34 + 3;
        private static readonly Binding[][] Combos =
        [
            [Binding.Dodge, Binding.Cancel],
            [Binding.Down, Binding.Right, Binding.Dodge],
            [Binding.Right, Binding.Dodge, Binding.Jump],
            [Binding.Down, Binding.Right, Binding.Dodge, Binding.Cancel, Binding.Jump],
            [Binding.Up, Binding.Dodge, Binding.Jump, Binding.Cancel],
            [Binding.Up, Binding.Dodge, Binding.Cancel],
            [Binding.Dodge, Binding.Cancel, Binding.Fire]
        ];

        private static void Prompt(SpriteRuntime icon, int id)
        {
            icon.Visible = id >= 0;
            if (id < 0) return;
            icon.TextureLeft = id % 34 * 16;
            icon.TextureTop = id / 34 * 16;
        }

        private string Key(Binding binding) => ui.Devices.Prompt(0, binding);

        private void ShowInputs(int row, int frame, CoopInput input)
        {
            int n = 0;
            void Add(Binding binding)
            {
                if (n == 3) return;
                var label = actions[row, frame, n++];
                string key = Key(binding).Replace("L Shift", "LS").Replace("R Shift", "RS");
                label.FontScale = Math.Min(.75f, 1.7f / key.Length);
                label.Text = key;
            }
            int dx = ((input & Right) != 0 ? 1 : 0) - ((input & Left) != 0 ? 1 : 0);
            int dy = ((input & Down) != 0 ? 1 : 0) - ((input & Up) != 0 ? 1 : 0);
            int arrow = dx != 0 && dy != 0 ? (dy < 0 ? 16 : 18) * 34 + (dx < 0 ? 31 : 32) :
                dy != 0 ? dy < 0 ? North : South : dx < 0 ? 4 * 34 + 4 : dx > 0 ? East : -1;
            Prompt(directions[row, frame], arrow);
            for (int i = (int)Binding.Jump; i < ControlProfile.Actions.Length; i++)
                if (i != (int)Binding.Give && (input & ControlProfile.Actions[i]) != 0) Add((Binding)i);
            while (n < 3) actions[row, frame, n++].Text = "";
        }

        public void Animate(double seconds)
        {
            elapsed = Math.Min(.085, elapsed + seconds);
            cursor.Y = (int)Math.Round(targetY + (cursorStart - targetY) * Math.Pow(1 - elapsed / .085, 3));
        }

        private static string InputText(CoopInput input)
        {
            if (input == 0) return "-";
            int direction = 5 + ((input & Right) != 0 ? 1 : 0) - ((input & Left) != 0 ? 1 : 0)
                + ((input & Up) != 0 ? 3 : 0) - ((input & Down) != 0 ? 3 : 0);
            string dodge = (input & (DodgeAlt | DodgeRightTrigger | DodgeRightShift)) != 0 ? "D2" :
                (input & CoopWorld.DodgeButtons) != 0 ? "D1" : "";
            return (direction == 5 ? "" : direction.ToString()) + ((input & Jump) != 0 ? "J" : "")
                + dodge + ((input & (Shoot | ShootAlt)) != 0 ? "S" : "");
        }

        public void Refresh(CoopLobby flow, CoopWorld world, CoopWorld.Actor actor)
        {
            var lab = flow.Session.Lab;
            if (active != lab.Selected) { active = lab.Selected; preview = null; }
            int browsing = ui.navigatingTools ? Array.IndexOf(stations, ui.menus.Selected as Button) : -1;
            int index = browsing >= 0 ? browsing : (int)(preview ?? lab.Selected);
            int y = RowY + index * RowStep + 4;
            if (targetY != y) { cursorStart = cursor.Y; targetY = y; elapsed = 0; }
            for (int i = 0; i < stations.Length; i++)
                ButtonTint(stations[i], i == (int)lab.Selected ? PixelUiTheme.Primary : ToolFace);

            instructions.Text = string.Format(MovementLab.Stations[index].Instructions, Key(Binding.Dodge), Key(Binding.Cancel));
            legend.Text = $"Jump {Key(Binding.Jump)}   Aim {Key(Binding.Fire)}   Dodge {Key(Binding.Dodge)} / {Key(Binding.Cancel)}";
            legend.FontScale = Math.Min(.76f, 29f / legend.Text.Length);
            retry.Text = flow.Controls.Bound(Keys.R) ? "RETRY" : "RETRY / R";
            step.Text = flow.Controls.Bound(Keys.OemPeriod) ? "STEP" : "STEP / .";
            numberHint.Visible = true;
            for (int i = 0; i < stations.Length; i++)
                if (flow.Controls.Bound(Keys.D1 + i)) numberHint.Visible = false;
            cue.Text = lab.Current.Name;
            toolsHint.Text = ui.navigatingTools ? "F8 / Start   Play" : "F8 / Start   Navigate";
            status.Text = $"{(flow.Session.PracticePaused ? "PAUSED" : lab.Waiting ? "WAITING" : "LIVE")}     T {world.Tick}";
            lastAction.Text = "Last   " + (lab.LastAction ?? "-");
            bool showTrace = trace && index == (int)lab.Selected;
            combo.Visible = !showTrace;
            combo.Text = string.Join("  ", Array.ConvertAll(Combos[index], Key));
            combo.FontScale = Math.Min(1f, 22f / combo.Text.Length);
            instructions.Visible = !showTrace;
            details.Visible = showTrace;
            if (showTrace)
            {
                details.Text = $"VX {actor.Vx * 60 / CoopWorld.Scale}   VY {actor.Vy * 60 / CoopWorld.Scale} px/s\nCooldown {actor.Cooldown}t   Jump buf {actor.JumpBuffer}t\nCoyote {actor.Coyote}t   Wall cancel {actor.WallJumpCancelTicks}t";
                for (int i = 0; i < Math.Min(3, lab.HistoryCount); i++)
                {
                    var entry = lab.Recent(i);
                    details.Text += $"\nT{entry.Tick}    {InputText(entry.Held)}    {entry.Action}";
                }
            }
            ButtonTint(traceButton, trace ? PixelUiTheme.Primary : ToolFace);
            feed.IsVisible = lab.Selected == MovementLab.Drill.Catch;
            feed.IsEnabled = lab.FeedTicks == 0;
            feed.Text = lab.FeedTicks > 0 ? $"FEED {lab.FeedTicks}t" : flow.Controls.Bound(Keys.T) ? "FEED" : "FEED / T";
            pause.Text = flow.Session.PracticePaused ? "RESUME" : "PAUSE";
            step.IsEnabled = flow.Session.PracticePaused;
            ghostSpeed.Text = (lab.GhostFullSpeed ? "GHOST 1X" : "GHOST 0.5X") + (flow.Controls.Bound(Keys.G) ? "" : " / G");
            for (int i = 0; i < MovementLab.InputWindow; i++)
            {
                var sample = lab.Sample(i);
                ShowInputs(0, i, sample.Player);
                ShowInputs(1, i, sample.Ghost);
            }
        }
    }
}
