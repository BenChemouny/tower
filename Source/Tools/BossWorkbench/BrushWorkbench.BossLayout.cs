using System;
using Microsoft.Xna.Framework;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Session.Tools;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class BrushWorkbench
{
    private static readonly Color Gold = new(246, 193, 118);
    private (string Name, BossParameter[] Rows)[] BossPages =>
        model.HasCollector ? BossParameter.CollectorPages : model.HasColossus ? BossParameter.ColossusPages : model.HasPrototype ? BossParameter.PrototypePages : BossParameter.Pages;

    private static string PhaseName(int phase) => phase switch
    {
        1 => "Awakening", 2 => "Pendulum", 3 => "Last Toll", _ => "Waiting"
    };

    private void DrawBossTabs()
    {
        if (!model.CanAuthorBoss) return;
        int x = Right - 371;
        if (!model.IsBossLevel)
        {
            Button(x + 44, 10, 151, 28, "Make boss level", "Enable level tuning and add or promote a Bell Eye", () => ShowBoss());
            return;
        }
        Button(x, 10, 59, 28, "Arena", "Edit platforms, spawns, waves and lighting", CloseBoss, !bossOpen);
        Button(x + 63, 10, 55, 28, "Boss", "Tune this level and preview attacks", () => ShowBoss(), bossOpen && !directing);
        Button(x + 122, 10, 80, 28, "Director", "Edit boss presentation and audition cues",
            () => OpenDirector(BossMoment.Entrance), directing, !model.HasPrototype);
    }

    private string BossHint() => directing ? "P   Pause     .   Step     Drag tracks to move or resize     Shift   Fine adjustment     Esc   Arena" : preview?.FullTest == true
        ? "Full playtest   ·   Normal damage and waves   ·   Esc returns to tuning"
        : "P   Pause or resume     .   Step     Drag a value to adjust     Esc   Arena";

    private void DrawBossWorkspace()
    {
        if (directing) { DrawDirector(); return; }
        bool testing = preview?.FullTest == true;
        bossPage = Math.Min(bossPage, BossPages.Length - 1);
        Label("BOSS LEVEL", 14, 64, 11, Accent, true);
        Sprite(model.HasCollector ? ArenaPieceKind.Collector : model.HasColossus ? ArenaPieceKind.Colossus : ArenaPieceKind.BellEye, new Rectangle(12, 86, 45, 40));
        Label(model.HasCollector ? "Collector" : model.HasColossus ? "Colossus" : "Bell Eye", 64, 92, 19, Text, true);
        Fill(13, 136, 174, 1, Edge);
        int y = 151;
        int pitch = model.HasCollector ? Math.Clamp((height - Footer - 158 - y) / BossPages.Length, 24, 36) : 36;
        for (int i = 0; i < BossPages.Length; i++)
        {
            int index = i;
            bool active = i == bossPage;
            var row = new Rectangle(13, y, 174, Math.Min(31, pitch - 1));
            Tile(row, active, BossPages[i].Name, () => { bossPage = index; regularArmed = false; status = ""; });
            Label((i + 1).ToString("00"), 24, y + 8, 12, active ? Accent : Dim, true);
            Label(BossPages[i].Name, 54, y + 6, 15, active ? Accent : Text, active);
            if (active) Fill(13, y, 3, row.Height, Accent);
            y += pitch;
        }
        y = height - Footer - 152;
        Label("LEVEL SETTINGS", 14, y, 10, Muted, true);
        Button(13, y + 24, 174, 27, "Revert tuning", "Restore this level's last saved tuning, keeping all geometry",
            () => ChangeBossField(BossValues with { Settings = model.File.Arena.BossSettings ?? GameplayConfiguration.Current.Boss }),
            enabled: !testing && model.BossSettings != (model.File.Arena.BossSettings ?? GameplayConfiguration.Current.Boss));
        Button(13, y + 57, 174, 27, "Load defaults", "Restore defaults for this boss", LoadBossDefaults, enabled: !testing);
        Button(13, y + 103, 174, 27, regularArmed ? "Confirm regular level" : "Make regular level",
            "Keep pieces and clear encounter settings and links", MakeRegular, regularArmed, !testing);

        int indexOfWave = Array.IndexOf(bossWaves, previewWave);
        void Wave(int delta)
        {
            previewWave = bossWaves[indexOfWave + delta];
            RestartBossPreview();
        }
        int x = Left + 14;
        Button(x, 55, 26, 24, "‹", "Previous boss wave", () => Wave(-1), enabled: !testing && indexOfWave > 0);
        Label("Wave " + (testing ? preview.World.Stats.Wave : previewWave + 1), x + 37, 59, 14, Text, true);
        Button(x + 100, 55, 26, 24, "›", "Next boss wave", () => Wave(1),
            enabled: !testing && indexOfWave >= 0 && indexOfWave + 1 < bossWaves.Length);
        Label(testing ? "FULL PLAYTEST" : "LIVE PREVIEW", x + 145, 60, 12, testing ? Gold : Accent, true);
        if (preview != null)
        {
            var w = preview.World;
            var state = w.Boss(preview.Slot);
            string phase = state.Mode == BossMode.Bell ? PhaseName(state.Phase) : $"Phase {state.Phase}";
            string info = w.RunEnded ? w.Phase.ToString() : state.Stage == EncounterStage.Inactive ? "Waiting for boss" :
                $"{phase}    HP {w.Actors[preview.Slot].Health} / {state.MaxHealth}";
            Label(info, x + 274, 58, 14, Text);
        }
        Button(Right - 265, 55, 118, 24, previewDisplay.ToString(), "Cycle sprites, hitbox overlay and collision view", () =>
        {
            previewDisplay = (ArenaDisplay)(((int)previewDisplay + 1) % 3);
            invalidate();
        });
        Button(Right - 141, 55, 61, 24, "Focus", "Hide the editor panels  ·  Tab", FocusView);
        Button(Right - 74, 55, 61, 24, "Screen", "Toggle fullscreen  ·  F11", fullscreen);
        if (EditingPaths) DrawHandPaths();
        DrawBossInspector(testing);
        if (preview != null) DrawBossTimeline();
        else
        {
            Label("Preview unavailable", x, Strip + 16, 17, Warning, true);
            Label("Check the arena or choose another preview mode. Your draft is preserved.", x, Strip + 47, 14, Text);
        }
    }

    private void DrawBossInspector(bool testing)
    {
        int x = Right + 14;
        bool local = bossPage == 0;
        var rows = BossPages[bossPage].Rows;
        Label(testing ? "FULL PLAYTEST" : local ? "PREVIEW ONLY" : rows.Length == 0 ? "LIVE DATA" : "SAVED WITH LEVEL",
            x, 64, 11, testing ? Gold : Accent, true);
        Label(BossPages[bossPage].Name, x, 87, 21, Text, true);
        Fill(x, 122, 212, 1, Edge);
        if (testing)
        {
            Label("Normal waves and damage", x, 141, 14, Text);
            Label("Preview overrides are off.", x, 166, 14, Muted);
            Button(x, 202, 212, 28, "Return to tuning", "End playtest  ·  Esc", () => RestartBossPreview());
            DrawBossReadout(256);
            return;
        }
        if (rows.Length == 0) DrawBossReadout(140);
        else
        {
            var draft = BossValues;
            var reference = new BossDraft(model.File.Arena.BossSettings ?? GameplayConfiguration.Current.Boss);
            if (!local) reference = reference with { Players = draft.Players, Phase = draft.Phase };
            bool sequence = model.HasColossus && BossPages[bossPage].Name is "Attack order" or "Lead hand";
            int y = 135;
            if (sequence)
            {
                for (int n = 1; n <= 3; n++)
                {
                    int phase = n;
                    Button(x + (n - 1) * 72, y, 68, 25, "Phase " + n, "Edit and preview this phase",
                        () => ChangeBossField(draft with { Phase = phase, PreviewHP = 0, ArmorMask = 0 }), draft.Phase == n);
                }
                y += 36;
            }
            if (bossPage == 1)
            {
                for (int i = 1; i <= 4; i++)
                {
                    int count = i;
                    Button(x + (i - 1) * 54, y, 50, 25, i + "P", "Tune this party size and preview with idle partners",
                        () => ChangeBossField(draft with { Players = count }), draft.Players == i);
                }
                y += 36;
            }
            foreach (var field in rows)
            {
                DrawBossField(field, draft, reference, y);
                y += local && rows.Length >= 7 ? 34 : 39;
            }
            y += 9;
            if (local)
            {
                if (model.HasColossus)
                {
                    Label("Last open sector", x, y, 13, Muted);
                    string[] compass = ["E", "SE", "S", "SW", "W", "NW", "N", "NE"];
                    for (int i = 0; i < 8; i++)
                    {
                        int mask = 255 ^ (1 << i);
                        Button(x + i * 26, y + 19, 25, 24, compass[i], "Rehearse the final hit from " + compass[i],
                            () => ChangeBossField(draft with { ArmorMask = mask, Phase = 3, PreviewHP = 1 }), draft.ArmorMask == mask);
                    }
                    Button(x, y + 48, 210, 23, "Reset HP and plates", "Use phase defaults",
                        () => ChangeBossField(draft with { PreviewHP = 0, ArmorMask = 0 }));
                }
                else
                {
                    Label("P1 uses your controls.", x, y, 13, Muted);
                    Label("Other slots stand idle.", x, y + 19, 13, Muted);
                    if (model.HasCollector) Label("Scenarios are preview only.", x, y + 41, 13, Gold);
                    else if (model.HasPrototype) Label("Safe hits allow crush deaths.", x, y + 38, 13, Muted);
                    else Label($"Phase {draft.Phase}   {PhaseName(draft.Phase)}", x, y + 48, 14, Gold, true);
                }
                if (!model.HasPrototype && draft.Players > 1)
                {
                    Label("Idle partners", x, y + 80, 12, Muted);
                    for (int i = 1; i < draft.Players; i++)
                    {
                        int slot = i;
                        string weapon = draft.Loadout(i) switch
                        {
                            PracticeWeapon.Chakram => "Ring", PracticeWeapon.Peltast => "Spear", _ => "Bow"
                        };
                        Button(x + 71 * (i - 1), y + 98, 69, 23, $"P{i + 1} {weapon}", "Cycle this partner's weapon",
                            () => ChangeBossField(draft.CyclePartner(slot)));
                    }
                }
            }
            else if (model.HasCollector && BossPages[bossPage].Name is "Phase 2 shots" or "Phase 3 shots")
            {
                int phase = BossPages[bossPage].Name == "Phase 2 shots" ? 2 : 3;
                Label("Preview a captured weapon", x, y, 13, Gold);
                for (int i = 0; i < 4; i++)
                {
                    int beat = i + 1;
                    var shot = draft.Returns(phase).At(i);
                    var weapon = shot switch
                    {
                        CollectorShot.Bank => PracticeWeapon.Chakram,
                        CollectorShot.Crossfire => PracticeWeapon.Bow, _ => draft.Weapon
                    };
                    int size = shot == CollectorShot.Crossfire ? Math.Max(2, draft.Players) : draft.Players;
                    Button(x + i * 53, y + 18, 50, 25, beat.ToString(), $"Rehearse {shot} with {weapon}",
                        () => ChangeBossField(draft with
                        {
                            Phase = phase, Beat = beat, Storage = StoragePreview.Shot,
                            Weapon = weapon, Players = Math.Min(size, model.File.Arena.PlayerSpawnCapacity)
                        }), draft.Storage == StoragePreview.Shot && draft.Beat == beat && draft.Phase == phase);
                }
                Label("Bank uses a Chakram.", x, y + 54, 13, Muted);
                Label("Crossfire needs a teammate.", x, y + 73, 13, Muted);
            }
            else if (sequence)
            {
                Label("Preview beat", x, y, 13, Gold);
                for (int i = 1; i <= 5; i++)
                {
                    int beat = i;
                    Button(x + (i - 1) * 42, y + 18, 38, 25, i.ToString(), "Isolate this beat in the live hand timeline",
                        () => ChangeBossField(draft with { Beat = beat }), draft.Beat == beat);
                }
                var attack = draft.Sequence.Attack(draft.Beat - 1);
                Label(attack switch
                {
                    HandAttack.Crossing => "Hammer, then opposite sweep",
                    HandAttack.Ascension => "Second slam during the lift",
                    HandAttack.Clap => "Both hands close inward",
                    HandAttack.Sweep => "Drop, turn and sweep",
                    HandAttack.Alternating => "Two staggered slams",
                    _ => "Track, slam and lift"
                }, x, y + 51, 13, Muted);
            }
            else
            {
                Label(EditingPaths ? "Drag grips to move or resize." : "Green values have changed.", x, y, 13, Muted);
                Label(EditingPaths ? "Gold sets the landing height." : "Click a label to revert it.", x, y + 19, 13, Muted);
            }
        }

        int bottom = height - Footer - 133;
        Fill(x, bottom, 212, 1, Edge);
        Label("PREVIEW TOOLS", x, bottom + 13, 11, Muted, true);
        void Adjust(string label, int y, int value, int max, Action<int> change)
        {
            Label(label, x, y + 4, 13, Text);
            Button(x + 93, y, 27, 26, "–", "Reduce by one tick", () => change(-1), enabled: value > 0);
            Center($"{value} t", new Rectangle(x + 120, y, 65, 26), 13, Text);
            Button(x + 185, y, 27, 26, "+", "Increase by one tick", () => change(1), enabled: value < max);
        }
        Adjust("Input delay", bottom + 36, previewDelay, Session.Practice.PlaygroundTools.MaxDelayTicks, delta =>
        {
            previewDelay += delta;
            RestartBossPreview();
        });
        Adjust("Forecast", bottom + 68, previewForecast, Session.Practice.PlaygroundTools.MaxForecastFrames, delta =>
        {
            previewForecast += delta;
            preview?.Tools.AdjustForecast(delta);
            if (previewForecast > 0 && previewDisplay == ArenaDisplay.Sprites) previewDisplay = ArenaDisplay.Overlay;
            invalidate();
        });
        Label("60 ticks = 1 second", x, bottom + 105, 13, Dim);
    }

    private void DrawBossField(BossParameter field, BossDraft draft, BossDraft reference, int y)
    {
        int x = Right + 14;
        bool changed = field.Read(draft) != field.Read(reference);
        var label = new Rectangle(x, y, 91, 29);
        if (changed) controls.Add(new Control(label, "Revert " + field.Name, () =>
            ChangeBossField(field.Write(draft, field.Read(reference)))));
        Label(field.Name, x, y + 6, 13, changed ? Accent : Text, changed);
        void Adjust(int delta) => ChangeBossField(field.Adjust(draft, delta));
        var value = new Rectangle(x + 115, y, 73, 29);
        Button(x + 91, y, 22, 29, "‹", "Previous value", () => Adjust(-1));
        Button(x + 190, y, 22, 29, "›", "Next value", () => Adjust(1));
        string text = field.Format(draft);
        bool numeric = field.Labels == null;
        Tile(value, false, numeric ? "Drag horizontally  ·  Shift for fine steps" : "Cycle " + field.Name,
            () => Adjust(1), drag: numeric ? Adjust : null);
        int size = 13;
        while (size > 9 && ui.Width(text, size) > value.Width - 3) size--;
        Center(text, value, size, changed ? Accent : Text);
    }

    private void DrawBossReadout(int y)
    {
        if (preview == null) return;
        int x = Right + 14;
        var w = preview.World;
        var boss = w.Boss(preview.Slot);
        void Row(string name, string value)
        {
            Label(name, x, y, 13, Muted);
            Label(value, x + 96, y, 13, Text);
            y += 26;
        }
        int active = 0;
        foreach (var bullet in w.Bullets) if (bullet.Expires != 0) active++;
        Row("Tick", w.ActionTick.ToString());
        Row("Stage", boss.Stage.ToString());
        if (boss.Mode == BossMode.Collector)
        {
            int total = CoopWorld.ArrowCapacity + w.Chakrams.Length;
            int Next(int start)
            {
                for (int n = 0; n < total; n++)
                {
                    int slot = (start + n) % total;
                    if (w.Weapon(slot).Phase is not (CoopWorld.WeaponPhase.Empty or CoopWorld.WeaponPhase.Held)) return slot;
                }
                return 0;
            }
            string Actor(int index) => index < 0 ? "-" : index < 4 ? $"P{index + 1}" : "Collector";
            inspectedWeapon = Next(inspectedWeapon);
            var weapon = w.Weapon(inspectedWeapon);
            Row("Charge", $"{boss.Counter} / {w.CollectorThreshold(boss.ActorSlot)}");
            if (boss.Emitter.Step == BossStep.Recover)
                Row(boss.Overloaded ? "Overload" : "Recoil", $"{boss.OpeningHits} / {w.CollectorHitLimit(boss)} hits");
            else
                Row($"Shot {boss.AttackNumber % 4 + 1}", boss.Emitter.Step == BossStep.Idle ? "Waiting" : boss.ReturnStyle.ToString());
            if (weapon.Phase != CoopWorld.WeaponPhase.Empty)
            {
                Row($"#{inspectedWeapon + 1} {weapon.Kind}", weapon.Phase.ToString());
                Row("Source", Actor(weapon.Source));
                Row("Control", Actor(weapon.Controller));
                Row("Recovery", weapon.RecoveryPlayer < 0 ? "Compatible" : Actor(weapon.RecoveryPlayer));
                if (weapon.Socket >= 0)
                {
                    var s = w.Sockets[weapon.Socket];
                    Row("Lantern slot", (weapon.Socket + 1).ToString());
                    Row("Age", $"{w.ActionTick - s.Stored} t");
                    if (s.Release > w.ActionTick && s.Release < s.Deadline)
                        Row("Release", $"{s.Release - w.ActionTick} t");
                    else
                        Row("Eject by", $"{s.Deadline - w.ActionTick} t");
                }
            }
            Button(x, y + 4, 212, 27, "Next projectile", "Cycle deployed weapons", () => inspectedWeapon = Next(inspectedWeapon + 1));
            return;
        }
        if (boss.Mode == BossMode.Colossus && w.Parts.Length >= 3)
        {
            Row("Beat", ((Math.Max(1, boss.AttackNumber) - 1) % 5 + 1).ToString());
            Row("Left hand", w.Parts[1].Step.ToString());
            Row("Right hand", w.Parts[2].Step.ToString());
            Row("Targets", $"{w.Parts[1].Target} / {w.Parts[2].Target}");
            int plates = 0;
            for (int i = 0; i < 8; i++) if (w.HeadArmored(preview.Slot, i)) plates++;
            Row("Plates", $"{plates} / 8");
            Row("Snapshot", $"{w.SnapshotSize} B");
            Row("Last seek", $"{preview.LastSeekMicros:0} us");
            return;
        }
        Row("Attack", $"{boss.Attack}  #{boss.AttackNumber}");
        Row("Targets", $"{boss.Target} / {boss.SecondTarget}");
        Row("Weak spot", w.BossRecovery(preview.Slot).Phase.ToString());
        Row("Stagger", boss.Stagger.ToString());
        Row("Bullets", $"{active} / {CoopWorld.BulletCapacity}");
        Row("Snapshot", $"{w.SnapshotSize} B");
        Row("Last seek", $"{preview.LastSeekMicros:0} us");
        Button(x, y + 4, 212, 27, "Inspect next boss", "Cycle active encounter slots", preview.NextBoss);
    }

    private void DrawStrokePlan(int x, int y)
    {
        var p = preview;
        var windows = p.FirstStroke();
        int start = x + 145, width = Right - 14 - start;
        for (int h = 0; h < 2; h++)
        {
            int row = y + 20 * h;
            Label(h == 0 ? "Left" : "Right", x, row, 13, h == 0 ? Accent : Gold, true);
            var step = p.World.Parts.Length < 3 ? PartStep.Idle : p.World.Parts[h + 1].Step;
            Label(step.ToString(), x + 49, row, 13, Text);
            Fill(start, row, width, 15, Card);
        }
        foreach (var window in windows)
        {
            int left = start + window.Start * width / p.StrokeLength;
            int length = start + window.End * width / p.StrokeLength - left;
            int row = y + window.Hand * 20;
            var color = window.Step switch
            {
                PartStep.Slam or PartStep.Clap or PartStep.Sweep or PartStep.Impact => Warning,
                PartStep.Track or PartStep.Warning or PartStep.Pull or PartStep.Hold => Gold,
                PartStep.Rest or PartStep.Lift => Accent,
                _ => Muted
            };
            Fill(left, row, Math.Max(1, length - 1), 15, color);
            if (length > 8 * window.Step.ToString().Length + 6)
                Label(window.Step.ToString(), left + 3, row, 11, Card, true);
        }
        Fill(start + p.Position * width / p.StrokeLength - 1, y - 2, 2, 39, Text);
        var area = new Rectangle(start, y, width, 35);
        controls.Add(new Control(area, "Drag the first beat to rehearse both hands with neutral inputs", () =>
        {
            gesture = Gesture.Timeline;
            timelineStart = p.Position;
            strokeDrag = area;
            p.Paused = true;
            SeekBossAtPointer();
        }));
    }

    private void DrawBossTimeline()
    {
        var p = preview;
        var boss = p.World.Boss(p.Slot);
        int x = Left + 14, y = Strip + 11;
        bool ended = p.World.RunEnded;
        if (StrokePage) p.FirstStroke();
        Button(x, y, 89, 29, p.Paused ? "Run" : "Pause", "Pause or resume  ·  P", ToggleBossPause, !p.Paused, !ended);
        Button(x + 95, y, 60, 29, "Step", "Advance one tick  ·  .", StepBossPreview, enabled: !ended);
        Button(x + 161, y, 56, 29, "–15", "Seek back 15 ticks", () => SeekBossPreview(-15), enabled: p.Position > p.Earliest);
        Button(x + 223, y, 56, 29, "+15", "Seek forward 15 ticks", () => SeekBossPreview(15), enabled: p.Position < TimelineEnd);
        Button(x + 285, y, 76, 29, "Restart", "Restart with these settings", () => RestartBossPreview(p.FullTest, !p.Paused || ended));
        Button(x + 367, y, 70, 29, p.SpeedDivisor switch { 2 => "0.5×", 4 => "0.25×", _ => "1×" }, "Cycle playback speed", () =>
        {
            p.SpeedDivisor = p.SpeedDivisor == 4 ? 1 : p.SpeedDivisor * 2;
            if (!p.FullTest) previewSpeed = p.SpeedDivisor;
        });
        Button(x + 443, y, 84, 29, p.Loop ? "Loop on" : "Loop off", $"Repeat the first {p.LoopTicks} ticks",
            () => bossLoop = p.Loop = !p.Loop, p.Loop, !p.FullTest);
        Label($"Frame {p.Position} / {TimelineEnd}", x + 546, y - 3, 13, Muted);
        timelineBounds = new Rectangle(x + 546, y + 14, Right - x - 560, 17);
        int spanTicks = TimelineEnd - p.Earliest;
        int played = spanTicks == 0 ? 0 : (p.Position - p.Earliest) * timelineBounds.Width / spanTicks;
        Fill(timelineBounds.X, y + 21, timelineBounds.Width, 3, Edge);
        Fill(timelineBounds.X, y + 21, played, 3, Accent);
        Fill(timelineBounds.X + played - 2, y + 17, 4, 11, spanTicks == 0 ? Dim : Accent);
        if (spanTicks > 0)
            controls.Add(new Control(timelineBounds, "Drag to seek through recorded inputs", () =>
            {
                gesture = Gesture.Timeline;
                timelineStart = p.Position;
                p.Paused = true;
                SeekBossAtPointer();
            }));
        bool hand = boss.HandSlot != 0;
        int span = (Right - Left - 28) / (hand ? 3 : 2);
        void Track(int i, string label, BossChannel channel, Color color)
        {
            int start = x + i * span;
            int age = channel.Age(p.World.ActionTick);
            string info = channel.Duration == 0 ? "Idle" : $"{channel.Step}   {age} / {channel.Duration}";
            Label(label, start, y + 44, 13, color, true);
            Label(info, start + 55, y + 44, 13, Text);
            Fill(start, y + 68, span - 14, 4, Card);
            if (channel.Duration != 0) Fill(start, y + 68, age * (span - 14) / channel.Duration, 4, color);
        }
        if (boss.Mode == BossMode.Collector)
        {
            var world = p.World;
            int at = x;
            int width = (Right - Left - 28) / 3;
            foreach (var socket in world.Sockets)
            {
                if (!socket.Occupied || at > x + width * 2) continue;
                int end = Math.Min(socket.Release, socket.Deadline);
                int remain = Math.Max(0, end - world.ActionTick);
                string target = socket.Target == 0 ? "" : $"   P{socket.Target}";
                Label($"{world.Weapon(socket.Weapon - 1).Kind}{target}   {remain} t", at, y + 44, 13, Text);
                Fill(at, y + 68, width - 14, 4, Card);
                Fill(at, y + 68, remain * (width - 14) / Math.Max(1, end - socket.Stored), 4, socket.Target == 0 ? Accent : Gold);
                at += width;
            }
            if (at == x && boss.Emitter.Step == BossStep.Recover)
            {
                string state = boss.Overloaded ? "Overload" : "Recoil";
                int left = boss.Emitter.Duration - boss.Emitter.Age(world.ActionTick);
                int hits = world.CollectorHitLimit(boss) - boss.OpeningHits;
                Label($"{state}     {left} t     Hits left   {hits}", x, y + 44, 14, Gold);
            }
            else if (at == x) Label("Waiting for a direct hit", x, y + 44, 14, Gold);
            return;
        }
        if (StrokePage && p.StrokeLength > 0 && p.Earliest == 0 && p.Position <= p.StrokeLength)
        {
            DrawStrokePlan(x, y + 38);
            return;
        }
        if (boss.Mode == BossMode.Colossus)
        {
            for (int i = 1; i < p.World.Parts.Length && i <= 2; i++)
            {
                var part = p.World.Parts[i];
                var color = i == 1 ? Accent : Gold;
                int offset = x + (i - 1) * span;
                int age = part.Age(p.World.ActionTick);
                Label(i == 1 ? "Left" : "Right", offset, y + 44, 13, color, true);
                Label(part.Step == PartStep.Idle ? "Idle" : $"{part.Attack}   {part.Step}   {age} / {part.Duration}",
                    offset + 55, y + 44, 13, Text);
                Fill(offset, y + 68, span - 14, 4, Card);
                if (part.Duration > 0) Fill(offset, y + 68, age * (span - 14) / part.Duration, 4, color);
            }
            return;
        }
        if (boss.OpenCore)
        {
            Label("Core", x, y + 44, 13, Accent, true);
            Label("Exposed on all sides", x + 55, y + 44, 13, Text);
            Fill(x, y + 68, span - 14, 4, Accent);
        }
        else Track(0, "Body", boss.Motion, Accent);
        Track(1, "Volley", boss.Emitter, Gold);
        if (hand) Track(2, "Hand", boss.Hand, new Color(137, 191, 236));
    }
}
