using System;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Tower.App;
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
        private readonly Button feed, pause, step, ghostSpeed, traceButton;
        private readonly TextRuntime status, instructions, lastAction, details, cue, toolsHint;
        private readonly TextRuntime[,] cells = new TextRuntime[2, MovementLab.InputWindow];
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
            status.X = 644;
            status.Width = 210;
            ui.ToolText(layer, "DRILLS", 646, 50, 130, Mint);
            ui.ToolText(layer, "1 - 7", 800, 51, 56, Muted, .76f);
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
            ui.ToolButton(layer, "RETRY / R", 211, 441, 97, flow.Session.ResetPractice);
            pause = ui.ToolButton(layer, "PAUSE", 318, 441, 92, flow.Session.TogglePracticePause);
            step = ui.ToolButton(layer, "STEP / .", 414, 441, 78, flow.Session.RequestPracticeStep);
            ghostSpeed = ui.ToolButton(layer, "", 501, 441, 126, () => flow.Session.Lab?.ToggleGhostSpeed());
            toolsHint = ui.ToolText(layer, "F8 / Start   Navigate", 642, 446, 164, Muted, .75f);
            Rect(layer, 0, 379, 632, 50, ToolSteel);
            ui.ToolText(layer, "YOU", 12, 393, 48, Mint, .8f);
            ui.ToolText(layer, "GHOST", 12, 411, 48, ArenaView.MovementGhostColor, .8f);
            ui.ToolText(layer, "16 ticks     /     Numpad direction     J jump     D1/D2 dodge     S shoot", 61, 379, 560, Muted, .68f);
            for (int i = 0; i < MovementLab.InputWindow; i++)
            {
                int x = 60 + i * 35;
                Rect(layer, x, 394, 1, 32, ToolLine);
                for (int r = 0; r < 2; r++)
                    cells[r, i] = ui.ToolText(layer, "", x + 3, 394 + r * 17, 34,
                        r == 0 ? Mint : ArenaView.MovementGhostColor, .72f);
            }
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
            var station = MovementLab.Stations[index];
            instructions.Text = station.Instructions.Replace("\n\n", "  ").Replace('\n', ' ');
            cue.Text = lab.Current.Name + "   /   " + lab.Current.Instructions.Split('.')[0].Replace('\n', ' ').Trim();
            toolsHint.Text = ui.navigatingTools ? "F8 / Start   Play" : "F8 / Start   Navigate";
            status.Text = $"{(flow.Session.PracticePaused ? "PAUSED" : lab.Waiting ? "WAITING" : "LIVE")}     T {world.Tick}";
            lastAction.Text = "Last   " + (lab.LastAction ?? "-");
            bool showTrace = trace && index == (int)lab.Selected;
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
            feed.Text = lab.FeedTicks > 0 ? $"FEED {lab.FeedTicks}t" : "FEED / T";
            pause.Text = flow.Session.PracticePaused ? "RESUME" : "PAUSE";
            step.IsEnabled = flow.Session.PracticePaused;
            ghostSpeed.Text = lab.GhostFullSpeed ? "GHOST 1X / G" : "GHOST 0.5X / G";
            for (int i = 0; i < MovementLab.InputWindow; i++)
            {
                var sample = lab.Sample(i);
                cells[0, i].Text = InputText(sample.Player);
                cells[1, i].Text = InputText(sample.Ghost);
            }
        }
    }
}
