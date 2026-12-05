using System;
using System.Text;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Tower.App;
using Tower.Presentation;
using Tower.Session.Playback;
using Tower.Simulation;
using static Tower.Simulation.CoopInput;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private sealed class MovementLabPanel
    {
        private readonly Button[] stations;
        private readonly Button reset, feed, pause, step, ghostSpeed;
        private readonly TextRuntime instructions, metrics, lastAction, history;
        private readonly StringBuilder trace = new();
        private readonly InputBadge playerBadge, ghostBadge;

        public MovementLabPanel(TowerUi ui, CoopLobby flow)
        {
            const int x = 8, right = RightPanel + x, width = SideWidth - 2 * x;
            var layer = ui.movementLab;
            stations = new Button[MovementLab.Stations.Length];
            for (int i = 0; i < stations.Length; i++)
            {
                var drill = (MovementLab.Drill)i;
                stations[i] = ui.Action(layer, MovementLab.Stations[i].Name, x, 64 + i * 27, width,
                    () => flow.Session.SelectMovementDrill(drill), height: 24);
                if (stations[i].Visual is ButtonVisual visual)
                    visual.TextInstance.FontScale = .85f;
            }
            instructions = ui.SidePanelText(layer, "", x, 257, Ink);
            feed = ui.Action(layer, "FEED / T", x, 378, width, () => flow.Session.Lab?.FeedArrow(), height: 24);
            reset = ui.Action(layer, "RESET / R", x, 408, width, flow.Session.ResetPractice, height: 24);
            ui.SidePanelText(layer, "1-7 Select drill", right, 461, Muted);

            ui.SidePanelText(layer, "MOVEMENT TRACE", right, 15, Mint);
            metrics = ui.SidePanelText(layer, "", right, 37, Ink);
            lastAction = ui.SidePanelText(layer, "", right, 137, Amber);
            ui.SidePanelText(layer, "RECENT INPUTS", right, 177, Mint);
            history = ui.SidePanelText(layer, "", right, 199, Ink);
            ui.SidePanelText(layer, "D1/D2  Dodge\nTab / LShift\nLB/LT or RB/RT\nJ  Jump  C/A\nS  Shoot", right, 374, Muted);
            const int split = (width - 4) / 2;
            pause = ui.Action(layer, "PAUSE", right, 320, split, flow.Session.TogglePracticePause, height: 24);
            step = ui.Action(layer, "STEP", right + split + 4, 320, split, flow.Session.RequestPracticeStep, height: 24);
            ghostSpeed = ui.Action(layer, "GHOST 0.5X / G", right, 347, width, () => flow.Session.Lab?.ToggleGhostSpeed(), height: 24);
            foreach (var button in new[] { pause, step, ghostSpeed })
                if (button.Visual is ButtonVisual visual)
                    visual.TextInstance.FontScale = .75f;
            playerBadge = new InputBadge(ui, "YOU", Mint);
            ghostBadge = new InputBadge(ui, "GHOST", ArenaView.MovementGhostColor);
        }

        public void Refresh(CoopLobby flow, CoopWorld world, CoopWorld.Actor actor)
        {
            var lab = flow.Session.Lab;
            for (int i = 0; i < stations.Length; i++)
                ButtonTint(stations[i], i == (int)lab.Selected ? PixelUiTheme.Primary : PixelUiTheme.Button);
            instructions.Text = lab.Current.Instructions;
            reset.IsEnabled = !lab.Waiting;
            feed.IsVisible = lab.Selected == MovementLab.Drill.Catch;
            feed.IsEnabled = lab.FeedTicks == 0;
            feed.Text = lab.FeedTicks > 0 ? $"ARROW IN {lab.FeedTicks}t" : "FEED / T";
            pause.Text = flow.Session.PracticePaused ? "RESUME" : "PAUSE";
            step.IsEnabled = flow.Session.PracticePaused;
            ghostSpeed.Text = lab.GhostFullSpeed ? "GHOST 1X / G" : "GHOST 0.5X / G";
            int vx = actor.Vx * 60 / CoopWorld.Scale, vy = actor.Vy * 60 / CoopWorld.Scale;
            int dodge = actor.Dash > 0 ? world.ActionTick - actor.DashStarted + 1 : 0;
            string timing = lab.Selected == MovementLab.Drill.WallJump
                ? $"Wall cancel {actor.WallJumpCancelTicks}t" : $"Catch stop {actor.CatchStop}";
            metrics.Text = $"Tick {world.Tick}\nVX {vx}  VY {vy}\nDodge {dodge} / CD {actor.Cooldown}\nJump buf {actor.JumpBuffer}\nCoyote {actor.Coyote}\n{timing}";
            lastAction.Text = lab.LastAction ?? (lab.Waiting ? "Waiting for input" : "");
            var live = playerBadge.Update(world, flow.DrawnPlaygroundPose, flow.ArenaShake);
            var demo = lab.Demo.World;
            var ghost = ghostBadge.Update(demo, demo.Actors[0], flow.ArenaShake);
            if (live.Intersects(ghost))
                ghost.Y = live.Top >= ghost.Height + 8 ? live.Top - ghost.Height - 4 : live.Bottom + 4;
            playerBadge.Place(live);
            ghostBadge.Place(ghost);

            trace.Clear();
            for (int i = 0; i < lab.HistoryCount; i++)
            {
                var entry = lab.Recent(i);
                if (i > 0)
                    trace.Append('\n');
                var buttons = entry.Edges & (Jump | CoopWorld.DodgeButtons | Shoot | ShootAlt);
                trace.Append(entry.Tick).Append(' ').Append(Direction(entry.Held));
                AppendButtons(trace, buttons);
                if (entry.Action.Length != 0)
                    trace.Append("\n  ").Append(entry.Action);
            }
            history.Text = trace.ToString();
        }

        private static void AppendButtons(StringBuilder text, CoopInput buttons)
        {
            if ((buttons & Dodge) != 0) text.Append(" D1");
            if ((buttons & DodgeAlt) != 0) text.Append(" D2");
            if ((buttons & DodgeLeftTrigger) != 0) text.Append(" LT");
            if ((buttons & DodgeRightTrigger) != 0) text.Append(" RT");
            if ((buttons & DodgeFace) != 0) text.Append(" B");
            if ((buttons & DodgeRightShift) != 0) text.Append(" RS");
            if ((buttons & Jump) != 0) text.Append(" J");
            if ((buttons & (Shoot | ShootAlt)) != 0) text.Append(" S");
        }

        private sealed class InputBadge
        {
            private const int BadgeHeight = 32;
            private const CoopInput Actions = Jump | CoopWorld.DodgeButtons | Shoot | ShootAlt;
            private readonly string name;
            private readonly ContainerRuntime container = new() { Height = BadgeHeight, HasEvents = false };
            private readonly RectangleRuntime background, accentLine;
            private readonly TextRuntime title, controls;
            private readonly StringBuilder keys = new();
            private CoopWorld previousWorld;
            private int previousTick = -1, tapTick = -1;
            private CoopInput lastTap;

            public InputBadge(TowerUi ui, string name, Color accent)
            {
                this.name = name;
                ui.movementLab.Children.Add(container);
                background = new RectangleRuntime { IsFilled = true, FillColor = new Color(18, 15, 29), Height = BadgeHeight, StrokeWidth = 0 };
                accentLine = new RectangleRuntime { IsFilled = true, FillColor = accent, Height = 1, StrokeWidth = 0 };
                container.Children.Add(background);
                container.Children.Add(accentLine);
                title = CreateLabel(ui, 2, accent);
                controls = CreateLabel(ui, 16, Ink);
            }

            private TextRuntime CreateLabel(TowerUi ui, int y, Color color)
            {
                var label = ui.Label(container, "", 0, y, color);
                label.WidthUnits = DimensionUnitType.Absolute;
                label.HorizontalAlignment = RenderingLibrary.Graphics.HorizontalAlignment.Center;
                label.MaxNumberOfLines = 1;
                return label;
            }

            public Rectangle Update(CoopWorld world, CoopWorld.Actor pose, Point shake)
            {
                var actor = world.Actors[0];
                container.Visible = actor.Respawn == 0;
                if (world != previousWorld || world.Tick < previousTick)
                {
                    previousWorld = world;
                    previousTick = -1;
                    lastTap = 0;
                }
                if (world.Tick != previousTick)
                {
                    previousTick = world.Tick;
                    var pressed = (CoopInput)actor.Pressed & Actions;
                    if (pressed != 0)
                    {
                        lastTap = pressed;
                        tapTick = world.Tick;
                    }
                }

                keys.Clear().Append(name);
                if (lastTap != 0 && world.Tick - tapTick < 8)
                {
                    keys.Append(" TAP");
                    AppendButtons(keys, lastTap);
                }
                title.Text = keys.ToString();
                var held = (CoopInput)actor.Previous;
                keys.Clear().Append(Direction(held));
                AppendButtons(keys, held);
                controls.Text = keys.ToString();
                int length = Math.Max(title.Text.Length, controls.Text.Length);
                int width = Math.Clamp(length * 7 + 12, 48, 164);
                title.FontScale = Math.Min(.68f, 11.8f / Math.Max(1, title.Text.Length));
                controls.FontScale = Math.Min(.8f, 11.8f / Math.Max(1, controls.Text.Length));
                var arena = ArenaLayout.PreviewCanvas;
                float x = pose.X / (float)CoopWorld.Scale + shake.X;
                float y = pose.Y / (float)CoopWorld.Scale + shake.Y - world.BodyHeight(0, pose);
                return new Rectangle(
                    Math.Clamp(arena.X + (int)(x * arena.Width / CoopWorld.Width) - width / 2, arena.Left + 4, arena.Right - width - 4),
                    Math.Clamp(arena.Y + (int)(y * arena.Height / CoopWorld.Height) - BadgeHeight - 18, 4, Height - BadgeHeight - 4),
                    width, BadgeHeight);
            }

            public void Place(Rectangle bounds)
            {
                container.X = bounds.X;
                container.Y = bounds.Y;
                container.Width = background.Width = accentLine.Width = title.Width = controls.Width = bounds.Width;
            }
        }

        private static string Direction(CoopInput input)
        {
            string vertical = (input & (Up | Down)) switch { Up => "U", Down => "D", _ => "" };
            string horizontal = (input & (Left | Right)) switch { Left => "L", Right => "R", _ => "" };
            return vertical.Length + horizontal.Length == 0 ? "-" : vertical + horizontal;
        }
    }
}
