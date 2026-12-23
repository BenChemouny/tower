using System;
using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Tower.Presentation;
using Tower.Session.Configuration;
using Tower.Session.Netcode;
using Tower.Session.Practice;
using Tower.Session.Tools;
using Tower.Simulation;

namespace Tower.UI;

internal sealed partial class BrushWorkbench
{
    private BossPractice preview;
    private BossDraft previewOptions, beforeBossScrub;
    private int timelineStart;
    private bool StrokePage => !directing && model.HasColossus && preview is { FullTest: false } &&
        BossPages[bossPage].Name is "Attack order" or "Lead hand";
    private int TimelineEnd => directing ? preview.LoopTicks : StrokePage
        ? Math.Max(preview.Latest, preview.StrokeLength) : preview.Latest;
    private Rectangle timelineBounds;
    private Rectangle? strokeDrag;
    private ArenaDisplay previewDisplay;
    private ArenaPresentation bossPresentation;
    private bool bossOpen, bossLoop, regularArmed;
    private int inspectedWeapon;
    private int bossPage, previewWave, previewSpeed, previewDelay, previewForecast;
    private int[] bossWaves = [];
    private BossDraft BossValues => previewOptions with { Settings = model.BossSettings };

    private void ResetBossWorkspace()
    {
        preview = null;
        directing = serpentStudy = soloTrack = false;
        showEvent = BossMoment.Entrance;
        showTrack = ShowTrack.Animation;
        bossOpen = regularArmed = bossLoop = false;
        previewDisplay = model.HasPrototype ? ArenaDisplay.Overlay : ArenaDisplay.Sprites;
        previewSpeed = 1;
        previewDelay = previewForecast = previewWave = bossPage = 0;
        inspectedWeapon = 0;
        previewOptions = new BossDraft(GameplayConfiguration.Current.Boss);
        if (model.IsBossLevel) ShowBoss();
    }

    private void ShowBoss(bool fullTest = false)
    {
        CancelGesture();
        colorOpen = mapTools = waveTools = regularArmed = false;
        if (!model.IsBossLevel)
        {
            try { model.SetBossLevel(true); }
            catch (ArgumentException e) { Message(e.Message, true); return; }
            Changed();
        }
        directing = serpentStudy = false;
        bossOpen = true;
        previewWave = model.Wave;
        RestartBossPreview(fullTest, run: fullTest);
    }

    public void TestBossLevel() => ShowBoss(fullTest: true);

    private void CloseBoss()
    {
        CancelGesture();
        directing = serpentStudy = false;
        bossOpen = regularArmed = false;
        if (model.IsBossLevel && preview != null) SetWave(previewWave);
        preview = null;
        bossPresentation?.Reset();
        section = Section.Objects;
        tool = Tool.Select;
        wavePage = model.Wave / 8;
        status = "";
        controls.Clear();
        invalidate();
    }

    private void RestartBossPreview(bool fullTest = false, bool? run = null)
    {
        bool running = run ?? preview is { Paused: false, FullTest: false };
        bossWaves = model.BossWaves();
        if (Array.IndexOf(bossWaves, previewWave) < 0 && bossWaves.Length > 0) previewWave = bossWaves[0];
        preview = null;
        bossPresentation?.Reset();
        devices.ConsumeHeld();
        regularArmed = false;
        try
        {
            var level = model.Draft();
            preview = new BossPractice(level, BossValues, previewWave, fullTest,
                directing && !serpentStudy ? showEvent : null, serpentStudy)
            {
                SpeedDivisor = fullTest ? 1 : previewSpeed, Paused = !running, Loop = !fullTest && (directing ? showLoop : bossLoop)
            };
            if (!fullTest)
            {
                preview.Tools.AdjustDelay(previewDelay);
                preview.Tools.AdjustForecast(previewForecast);
            }
            status = "";
        }
        catch (ArgumentException e) { Message(e.Message, true); }
        invalidate();
    }

    private void UpdateBossPreview(bool step = false)
    {
        if (preview == null || preview.World.RunEnded || preview.Paused && !step) return;
        devices.FollowTrainingDevice();
        bool shortcut = devices.KeysNow.IsKeyDown(Keys.LeftControl) || devices.KeysNow.IsKeyDown(Keys.RightControl);
        int previousPosition = preview.Position;
        if (!preview.Update(shortcut ? 0 : devices.Read(0, false), step)) return;
        if (preview.Position <= previousPosition) bossPresentation?.Reset();
        bossPresentation?.Advance();
        bossPresentation?.Present(FeedbackFrame.Capture(preview.World), preview.World, enhanced: true);
        invalidate();
    }

    private void ToggleBossPause()
    {
        if (preview == null || preview.World.RunEnded) return;
        preview.Paused = !preview.Paused;
        status = "";
    }

    private void StepBossPreview()
    {
        if (preview == null) return;
        preview.Paused = true;
        UpdateBossPreview(step: true);
    }

    private void SeekBossPreview(int delta)
    {
        if (preview == null) return;
        bossPresentation?.Reset();
        if (directing || StrokePage)
            preview.SeekRehearsal(preview.Position + delta, bossPresentation == null ? null : bossPresentation.RestoreBossCue);
        else
            preview.Seek(preview.Position + delta, bossPresentation == null ? null : bossPresentation.RestoreBossCue);
        invalidate();
    }

    private void SeekBossAtPointer()
    {
        var bounds = strokeDrag ?? timelineBounds;
        int offset = Math.Clamp(pointer.X - bounds.Left, 0, bounds.Width);
        int end = strokeDrag.HasValue ? preview.StrokeLength : TimelineEnd;
        int frame = preview.Earliest + (int)Math.Round((end - preview.Earliest) * (double)offset / bounds.Width);
        if (frame != preview.Position) SeekBossPreview(frame - preview.Position);
    }

    private void DrawBossScene(ArenaView view)
    {
        bossPresentation ??= new ArenaPresentation(view, audio);
        var world = preview.World;
        Span<PlayerAppearance?> oldLooks = stackalloc PlayerAppearance?[CoopWorld.PlayerCapacity];
        view.PlayerLooks.CopyTo(oldLooks);
        try
        {
            for (int slot = 0; slot < world.PlayerCount; slot++)
                view.PlayerLooks[slot] = new PlayerAppearance(slot, world.UsesChakram(slot) ? 2 : world.UsesPeltast(slot) ? 1 : 0);
            bossPresentation.Render(world, 0, false, false, Matrix.Identity, previewDisplay,
                previewDisplay == ArenaDisplay.Sprites ? null : preview.Forecast(), null, PreviewDirection(), paused: preview.Paused, resultConfirmed: true);
        }
        finally { oldLooks.CopyTo(view.PlayerLooks); }
    }

    private void ChangeBossField(BossDraft next)
    {
        if (next == BossValues) return;
        if (next.Phase != previewOptions.Phase && next.ArmorMask == previewOptions.ArmorMask)
            next = next with { PreviewHP = 0, ArmorMask = 0 };
        if (next.SwingStart != previewOptions.SwingStart && next.Phase != 2)
            next = next with { Phase = 2, PreviewHP = 0 };
        if (next.PreviewHP != previewOptions.PreviewHP && next.ArmorMask == previewOptions.ArmorMask)
            next = next with { ArmorMask = 0 };
        if (!model.HasCollector && !model.HasPrototype && (next.ArmorMask != 0 || next.PreviewHP > 0))
        {
            var scenario = next.Scenario(model.HasColossus);
            next = next with { Phase = scenario.Phase, PreviewHP = scenario.HP };
        }
        model.SetBossSettings(next.Settings);
        previewOptions = next;
        Changed();
        if (gesture is not (Gesture.Scrub or Gesture.Hand)) RestartBossPreview();
    }

    private void LoadBossDefaults()
    {
        try
        {
            ChangeBossField(BossValues with { Settings = model.HasCollector ? CollectorSettings.Production() : model.HasColossus ? ColossusSettings.Defaults() : BossConfiguration.Read() });
            Message("Loaded BellEye.json into this level. Save to keep the changes.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            Message("Cannot read the boss defaults. Your current settings are unchanged.", true);
        }
    }

    private void MakeRegular()
    {
        if (!regularArmed)
        {
            regularArmed = true;
            Message("Click again to clear boss tuning and links. Bells become Classic. All pieces stay.", true);
            return;
        }
        model.SetBossLevel(false);
        CloseBoss();
        Changed();
        Message("Converted to a regular level. Undo to restore boss settings and links.");
    }
}
