using System;
using Microsoft.Xna.Framework;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class BrushWorkbench
{
    private bool directing, serpentStudy, soloTrack, showLoop = true;
    private BossMoment showEvent;
    private ShowTrack showTrack;
    private static readonly ShowTrack[] lanes = Enum.GetValues<ShowTrack>();
    private BossDirection DirectionValues => model.Presentation ?? BossDirection.Standard;
    private static readonly string[] paletteNames = ["Original", "Gold", "Mint", "Ember", "Violet", "White"];

    private ReadOnlySpan<BossMoment> DirectionEvents => model.HasCollector
        ? [BossMoment.Entrance, BossMoment.Ready, BossMoment.Capture, BossMoment.Lock, BossMoment.Release,
            BossMoment.Break, BossMoment.Expose, BossMoment.Hit, BossMoment.Phase, BossMoment.Defeat]
        : model.HasColossus
            ? [BossMoment.Entrance, BossMoment.Ready, BossMoment.Windup, BossMoment.Impact, BossMoment.Plate,
                BossMoment.Shatter, BossMoment.Phase, BossMoment.Defeat]
            : [BossMoment.Entrance, BossMoment.Ready, BossMoment.Lock, BossMoment.Fire, BossMoment.Impact,
                BossMoment.Hit, BossMoment.Phase, BossMoment.Defeat];

    private void OpenDirector(BossMoment moment, bool serpent = false)
    {
        CancelGesture();
        if (!bossOpen) ShowBoss();
        if (!bossOpen) return;
        directing = true;
        serpentStudy = serpent;
        showEvent = moment;
        previewDisplay = ArenaDisplay.Sprites;
        RestartBossPreview(run: true);
    }

    private LevelFile PreviewDirection()
    {
        if (!directing || serpentStudy) return preview.Room;
        var settings = DirectionValues;
        if (soloTrack)
        {
            foreach (var lane in lanes)
                if (lane != showTrack)
                    settings = settings.With(settings.At(showEvent, lane) with { Gain = 0 });
            if (showTrack != ShowTrack.Music) settings = settings with { Music = 0 };
        }
        return preview.Room with { Presentation = settings };
    }

    private void EditDirection(BossDirection value)
    {
        model.SetPresentation(value);
        Changed();
    }

    private void DrawDirector()
    {
        Label("PRESENTATION", 14, 64, 11, Accent, true);
        Label(model.HasCollector ? "The Collector" : model.HasColossus ? "Colossus" : "The Last Toll", 14, 86, 19, Text, true);
        Label("REHEARSE A CUE", 14, 125, 10, Muted, true);
        int y = 148;
        foreach (var moment in DirectionEvents)
        {
            bool active = !serpentStudy && showEvent == moment;
            string label = moment switch
            {
                BossMoment.Phase => "Phase change", BossMoment.Expose => "Core exposed",
                BossMoment.Plate => "Armor forms", BossMoment.Shatter => "Armor breaks",
                BossMoment.Lock => "Target locked", BossMoment.Break => "Lock breaks",
                BossMoment.Impact => "Heavy impact", BossMoment.Fire => "Volley",
                BossMoment.Release => "Return fire", _ => moment.ToString()
            };
            Tile(new Rectangle(13, y, 174, 30), active, "Rehearse " + label, () => OpenDirector(moment));
            Label(label, 25, y + 6, 14, active ? Accent : Text, active);
            if (active) Fill(13, y, 3, 30, Accent);
            y += 34;
        }
        y = height - Footer - 134;
        Label("VISUAL STUDY", 14, y, 10, Muted, true);
        Button(13, y + 21, 174, 28, "Ouroboros", "Open an isolated segmented route", () => OpenDirector(showEvent, true), serpentStudy);
        Button(13, y + 67, 174, 27, "Revert presentation", "Restore all saved presentation settings",
            () => EditDirection(model.File.Presentation), enabled: !serpentStudy && model.Presentation != model.File.Presentation);
        Button(13, y + 99, 174, 27, "Reset this cue", "Restore all seven tracks for this cue", () =>
        {
            var value = DirectionValues;
            foreach (var track in lanes) value = value.With(BossDirection.Standard.At(showEvent, track));
            EditDirection(value);
        }, enabled: !serpentStudy);

        int x = Left + 14;
        if (preview == null)
        {
            Label("Preview unavailable", x, 59, 14, Warning);
            return;
        }
        var p = preview;
        Button(x, 55, 68, 24, p.Paused ? "Run" : "Pause", "Pause or resume  ·  P", ToggleBossPause, !p.Paused);
        Button(x + 74, 55, 49, 24, "Step", "Advance one tick", StepBossPreview);
        Button(x + 129, 55, 70, 24, "Restart", "Repeat this cue", () => RestartBossPreview(run: true));
        Button(x + 205, 55, 61, 24, "Loop", "Repeat at the end of this cue", () => showLoop = p.Loop = !p.Loop, p.Loop);
        Button(x + 272, 55, 60, 24, p.SpeedDivisor switch { 2 => "0.5×", 4 => "0.25×", _ => "1×" },
            "Change preview speed", () => previewSpeed = p.SpeedDivisor = p.SpeedDivisor == 4 ? 1 : 2 * p.SpeedDivisor);
        if (!serpentStudy)
        {
            Button(x + 342, 55, 108, 24, showEvent == BossMoment.Phase ? $"Phase {Math.Min(2, BossValues.Phase)} → {Math.Min(2, BossValues.Phase) + 1}" :
                $"Phase {BossValues.Phase}", "Cycle the rehearsal phase", () =>
                {
                    int max = showEvent == BossMoment.Phase ? 2 : 3;
                    previewOptions = BossValues with { Phase = BossValues.Phase % max + 1 };
                    RestartBossPreview(run: true);
                }, enabled: showEvent != BossMoment.Entrance);
            Button(x + 456, 55, 89, 24, $"Wave {previewWave + 1}", "Cycle boss waves", () =>
            {
                previewWave = bossWaves[(Array.IndexOf(bossWaves, previewWave) + 1) % bossWaves.Length];
                RestartBossPreview(run: true);
            }, enabled: bossWaves.Length > 1);
        }
        Label($"Tick {p.Position} / {p.LoopTicks}", Right - 234, 60, 12, Gold, true);
        Button(Right - 137, 55, 64, 24, "Focus", "Focus the arena  ·  Tab", FocusView);
        Button(Right - 67, 55, 54, 24, "View", "Inspect collision shapes",
            () => { previewDisplay = (ArenaDisplay)(((int)previewDisplay + 1) % 3); invalidate(); });
        if (serpentStudy)
        {
            int at = Right + 14;
            Label("ROUTE STUDY", at, 64, 11, Accent, true);
            Label("Eight moving segments", at, 98, 15, Text, true);
            Label("Gold plates warn of a pulse.", at, 133, 13, Gold);
            Label("Violet carries the charge.", at, 159, 13, Text);
            Label("Shoot mint links to cut it.", at, 185, 13, Accent);
            Label("The head opens every cycle.", at, 211, 13, Text);
            Label("Local preview only", at, 263, 14, Gold);
            Label("Your level stays unchanged.", at, 289, 13, Muted);
        }
        else DirectionInspector();
        DirectionTimeline();
    }

    private void DirectionInspector()
    {
        int x = Right + 14, y = 126;
        var settings = DirectionValues;
        var edit = settings.At(showEvent, showTrack);
        void Apply(TrackEdit next) => EditDirection(settings.With(next));
        void Field(string label, int value, int min, int max, Action<int> set, string unit = "%")
        {
            Label(label, x, y + 5, 13, Text);
            var rect = new Rectangle(x + 118, y, 62, 25);
            Tile(rect, false, "Drag to adjust " + label, null, drag: steps => set(Math.Clamp(value + steps, min, max)));
            Center(value + unit, rect, 13, Accent, true);
            Button(x + 88, y, 25, 25, "–", "Decrease " + label, () => set(value - 1), enabled: value > min);
            Button(x + 185, y, 25, 25, "+", "Increase " + label, () => set(value + 1), enabled: value < max);
            y += 32;
        }
        Label("CUE TRACK", x, 63, 11, Accent, true);
        Label(showTrack.ToString(), x, 88, 17, Text, true);
        Button(x + 108, 86, 49, 26, "Solo", "Audition only this track", () => { soloTrack = !soloTrack; invalidate(); }, soloTrack);
        Button(x + 163, 86, 48, 26, "Reset", "Restore this track", () => Apply(BossDirection.Standard.At(showEvent, showTrack)));
        Field("Start", edit.Start, 0, 99, n => Apply(edit with { Start = n, Length = Math.Min(edit.Length, 100 - n) }));
        Field("Length", edit.Length, 1, 100 - edit.Start, n => Apply(edit with { Length = n }));
        Field("Gain", edit.Gain, 0, 200, n => Apply(edit with { Gain = n }));
        if (showTrack == ShowTrack.Sound)
            Field("Pitch", edit.Pitch, -12, 12, n => Apply(edit with { Pitch = n }), " st");
        else
        {
            Button(x, y, 104, 27, edit.Curve.ToString(), "Cycle the envelope curve",
                () => Apply(edit with { Curve = (ShowCurve)(((int)edit.Curve + 1) % 4) }));
            Button(x + 110, y, 101, 27, paletteNames[edit.Hue], "Cycle the accent palette",
                () => Apply(edit with { Hue = (edit.Hue + 1) % 6 }),
                enabled: showTrack is ShowTrack.Flash or ShowTrack.Light or ShowTrack.Animation or ShowTrack.Debris);
            y += 32;
        }
        for (int i = 0; i < 208; i++)
        {
            int h = (int)(edit.Sample(i, 208) * 25);
            Fill(x + i, y + 56 - h, 1, h + 1, h == 0 ? Edge : Accent);
        }
        y += 78;
        Label("ENCOUNTER", x, y, 11, Accent, true);
        y += 25;
        Button(x, y, 210, 26, "Entrance   ·   " + settings.Entrance, "Cycle ceremony and quick intro", () =>
            EditDirection(settings with { Entrance = settings.Entrance == EntranceStyle.Quick ? EntranceStyle.Ceremony : EntranceStyle.Quick }));
        y += 34;
        Field("Title", settings.TitleTicks, 20, 112, n => EditDirection(settings with { TitleTicks = n }), " t");
        Field("Lighting", settings.Ambient, 0, 150, n => EditDirection(settings with { Ambient = n }));
        Field("Warnings", settings.Warning, 50, 150, n => EditDirection(settings with { Warning = n }));
        Field("Motion", settings.Motion, 0, 150, n => EditDirection(settings with { Motion = n }));
        Field("Score", settings.Music, 0, 100, n => EditDirection(settings with { Music = n }));
        Field("Effects", settings.Sound, 0, 100, n => EditDirection(settings with { Sound = n }));
        Label("Saved with this level", x, y + 8, 13, Muted);
    }

    private void DirectionTimeline()
    {
        int x = Left + 105, y = Strip + 5, width = Right - x - 16;
        int duration = serpentStudy ? preview.LoopTicks :
            BossDirection.Duration(showEvent, model.BossSettings, BossValues.Phase + 1);
        int span = preview.LoopTicks;
        int playhead = Math.Clamp(preview.Position, 0, span) * width / span;
        Label("Seek", Left + 15, y - 1, 11, Muted, true);
        timelineBounds = new Rectangle(x, y - 2, width, 12);
        Fill(x, y + 2, width, 4, Edge);
        Fill(x, y + 2, playhead, 4, Gold);
        Fill(x + playhead - 2, y, 4, 10, Gold);
        controls.Add(new Control(timelineBounds, "Drag to seek without triggering sounds", () =>
        {
            gesture = Gesture.Timeline;
            timelineStart = preview.Position;
            preview.Paused = true;
            SeekBossAtPointer();
        }));
        if (serpentStudy)
        {
            for (int tick = 0; tick < span; tick += 120)
            {
                int start = x + tick * width / span;
                Fill(start, y + 34, 75 * width / span, 8, Edge);
                Fill(start + 75 * width / span, y + 34, Math.Min(45, span - tick - 75) * width / span, 8, Accent);
            }
            Label("Head", Left + 15, y + 30, 12, Accent);
            Label("Mint marks the vulnerable window. Ride a plate across the seam to follow the pulse.", x, y + 60, 13, Text);
            return;
        }
        y += 12;
        var settings = DirectionValues;
        foreach (var lane in lanes)
        {
            var track = settings.At(showEvent, lane);
            bool selected = showTrack == lane;
            var color = selected ? Accent : soloTrack ? Dim : Muted;
            var row = new Rectangle(Left + 8, y, Right - Left - 16, 11);
            if (selected) Fill(row.X, row.Y, row.Width, row.Height, Active);
            Label(lane.ToString(), Left + 15, y - 2, 11, color, selected);
            int left = x + track.First(duration) * width / span;
            int right = x + track.Last(duration) * width / span;
            Fill(x, y + 4, width, 2, Edge);
            Fill(left, y + 2, Math.Max(2, right - left), 6, color * (track.Gain == 0 ? .26f : .78f));
            Fill(left, y + 1, 2, 8, color);
            Fill(right - 2, y + 1, 2, 8, color);
            Fill(x + playhead, y, 1, 11, Gold);
            controls.Add(new Control(row, "Click a lane to edit it. Drag the bar or either edge.", () =>
            {
                showTrack = lane;
                invalidate();
                if (pointer.X < left - 3 || pointer.X > right + 3) return;
                int edge = pointer.X <= left + 6 ? -1 : pointer.X >= right - 6 ? 1 : 0;
                gesture = Gesture.Track;
                model.BeginGesture();
                scrub = delta =>
                {
                    int d = (int)Math.Round(100.0 * span * delta / (width * duration));
                    int end = track.Start + track.Length;
                    int start = edge < 0 ? Math.Clamp(track.Start + d, 0, end - 1) :
                        edge > 0 ? track.Start : Math.Clamp(track.Start + d, 0, 100 - track.Length);
                    int length = edge < 0 ? end - start : edge > 0 ?
                        Math.Clamp(track.Length + d, 1, 100 - start) : track.Length;
                    EditDirection(settings.With(track with { Start = start, Length = length }));
                };
            }));
            y += 11;
        }
    }
}
