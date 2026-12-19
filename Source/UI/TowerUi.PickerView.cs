using System;
using System.Collections.Generic;
using System.IO;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Tower.Presentation;
using Tower.Session.Configuration;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private readonly Button[] banners = new Button[2], pickerRows = new Button[8], groups = new Button[3];
    private readonly SpriteRuntime[] bannerCloth = new SpriteRuntime[2], bannerCrest = new SpriteRuntime[2];
    private readonly TextRuntime[] bannerName = new TextRuntime[2];
    private readonly SpriteRuntime[] rowCrests = new SpriteRuntime[8];
    private readonly List<Texture2D> pickerTextures = new();
    private Button archiveBack, ruleDown, ruleUp, practiceMode, pickerOpen, newLevel, newBoss, newColossus, newCollector, newWorld, pickerPrev, pickerNext, previousWorld, nextWorld;
    private TextRuntime pickerHelp, pickerTitle, worldName, pickerStatus, previewName, pickerHint;
    private ContainerRuntime archiveFooter, groupLine, rod, archive, liveTick;
    private double rodPosition, cursorTime;
    private int cursorFrom, cursorTo;

    private void CreatePickerView(GraphicsDevice device)
    {
        Texture2D Load(string path)
        {
            using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Content", path + ".png"));
            var texture = Texture2D.FromStream(device, file, DefaultColorProcessors.PremultiplyAlpha);
            pickerTextures.Add(texture);
            return texture;
        }
        SpriteRuntime Sprite(ContainerRuntime parent, Texture2D texture, int x, int y, int width, int height)
        {
            var sprite = new SpriteRuntime { Texture = texture, X = x, Y = y, Width = width, Height = height,
                WidthUnits = DimensionUnitType.Absolute, HeightUnits = DimensionUnitType.Absolute };
            parent.Children.Add(sprite);
            return sprite;
        }
        ContainerRuntime Part(ContainerRuntime parent, int width, int height)
        {
            var part = new ContainerRuntime { Width = width, Height = height, HasEvents = false };
            parent.Children.Add(part);
            return part;
        }
        levelPicker.ClipsChildren = true;
        var chapel = Load("Arena/Backgrounds/LancetChapel");
        Sprite(levelPicker, chapel, 0, -8, 864, 494).Color = new Color(76, 71, 89);
        pickerTitle = PageHeading(levelPicker, "");
        archiveFooter = Part(levelPicker, CanvasWidth, Height);
        Footer(archiveFooter);
        groupLine = Part(levelPicker, 94, 2);
        Rect(groupLine, 0, 56, 94, 2, stageGold);
        pickerHelp = Label(levelPicker, "Tab / Y   Focus", 320, 27, Muted);
        string[] groupNames = ["PvE", "PvP", "Studies"];
        for (int i = 0; i < groups.Length; i++)
        {
            var group = (PickerGroup)i;
            groups[i] = Action(levelPicker, groupNames[i], 538 + i * 103, 17, 94, () => SetPickerGroup(group), 38);
        }

        rod = Part(levelPicker, 864, 416);
        Rect(rod, 66, 110, 732, 6, new Color(160, 130, 97));
        Rect(rod, 64, 108, 8, 10, stageGold);
        Rect(rod, 794, 108, 8, 10, stageGold);
        var cloth = Load("Ui/Pixel/Picker/OathBanner");
        var crests = worldCrests = Load("Ui/Pixel/Picker/WorldCrests");
        for (int i = 0; i < banners.Length; i++)
        {
            int slot = i;
            var b = banners[i] = Action(levelPicker, "", 0, 106, 200, () => OpenWorld(FirstWorld + slot), 280);
            var visual = (ButtonVisual)b.Visual;
            visual.Background.Visible = false;
            var panel = new ContainerRuntime { Width = 200, Height = 280, HasEvents = false };
            visual.Children.Add(panel);
            bannerCloth[i] = Sprite(panel, cloth, 0, 0, 200, 280);
            var icon = bannerCrest[i] = Sprite(panel, crests, 52, 50, 96, 96);
            icon.TextureAddress = Gum.Managers.TextureAddress.Custom;
            icon.TextureWidth = icon.TextureHeight = 48;
            bannerName[i] = Label(panel, "", 12, 174, stageCream);
            bannerName[i].WidthUnits = DimensionUnitType.Absolute;
            bannerName[i].Width = 176;
            bannerName[i].HorizontalAlignment = RenderingLibrary.Graphics.HorizontalAlignment.Center;
            bannerName[i].FontScale = 1.65f;
        }

        archive = Part(levelPicker, 864, 418);
        Rect(archive, 0, 74, 270, 346, new Color(33, 32, 49));
        Rect(archive, 269, 74, 2, 346, new Color(86, 81, 101));
        Label(archive, "WORLD", 19, 83, Muted);
        Label(archive, "LEVELS", 19, 166, Muted);
        Rect(archive, 287, 84, 552, 317, new Color(89, 83, 100));
        Sprite(archive, levelPreview, 290, 87, 546, 312);
        previousWorld = Action(levelPicker, "<", 17, 116, 43, () => ChooseWorld(levelWorldIndex - 1), 35);
        nextWorld = Action(levelPicker, ">", 209, 116, 43, () => ChooseWorld(levelWorldIndex + 1), 35);
        worldName = Label(levelPicker, "", 62, 122, stageGold);
        worldName.WidthUnits = DimensionUnitType.Absolute;
        worldName.Width = 146;
        worldName.HorizontalAlignment = RenderingLibrary.Graphics.HorizontalAlignment.Center;
        previewName = Label(levelPicker, "", 296, 400, Mint);
        for (int i = 0; i < pickerRows.Length; i++)
        {
            int slot = i;
            var row = pickerRows[i] = Action(levelPicker, "", 0, 0, 220, () =>
            {
                ChooseLevel(FirstLevel + slot);
                if (!DebugPicker) ConfirmLevel();
            }, 44);
            var rowArt = new ContainerRuntime { Width = 48, Height = 44, HasEvents = false };
            row.Visual.Children.Add(rowArt);
            var crest = rowCrests[i] = Sprite(rowArt, crests, 36, 16, 48, 48);
            crest.TextureAddress = Gum.Managers.TextureAddress.Custom;
            crest.TextureWidth = crest.TextureHeight = 48;
            // Browsing a row immediately updates the preview. Opening stays explicit.
            row.Visual.RollOn += (_, _) =>
            {
                int index = FirstLevel + slot;
                if (DebugPicker && levelPicker.Visible && row.IsVisible && index < worldLevels.Length && index != worldLevelIndex)
                    ChooseLevel(index);
            };
        }

        liveTick = Part(levelPicker, 12, 14);
        Rect(liveTick, 0, 0, 4, 14, stageGold);
        Rect(liveTick, 4, 3, 4, 8, stageGold);
        liveTick.X = 8;
        archiveBack = FooterAction(levelPicker, "Back", 16, 104, BackFromPicker);
        ruleDown = Action(levelPicker, "<", 374, 416, 48, () => AdjustRules(-1), 40);
        practiceMode = Action(levelPicker, "", 428, 416, 264, () => AdjustRules(1), 40);
        ruleUp = Action(levelPicker, ">", 698, 416, 48, () => AdjustRules(1), 40);
        ((ButtonVisual)practiceMode.Visual).TextInstance.FontScale = 1.5f;
        newWorld = Action(levelPicker, "+ WORLD", 115, 432, 99, () => NewEditorFile(true), 36);
        newLevel = Action(levelPicker, "+ LEVEL", 219, 432, 95, () => NewEditorFile(false), 36);
        newBoss = Action(levelPicker, "+ BELL", 319, 432, 77, () => NewEditorFile(false, boss: true), 36);
        newColossus = Action(levelPicker, "+ COLOSSUS", 401, 432, 116,
            () => NewEditorFile(false, boss: true, type: Tower.Simulation.BossMode.Colossus), 36);
        newCollector = Action(levelPicker, "+ COLLECTOR", 522, 432, 122,
            () => NewEditorFile(false, boss: true, type: Tower.Simulation.BossMode.Collector), 36);
        pickerPrev = Action(levelPicker, "<", 412, 432, 42, () => PagePicker(-1), 36);
        pickerNext = Action(levelPicker, ">", 463, 432, 42, () => PagePicker(1), 36);
        pickerOpen = Action(levelPicker, "", 542, 432, 302, ConfirmLevel, 36);
        pickerHint = FooterHint(levelPicker, "", 540);

        pickerStatus = Label(levelPicker, "", 306, 366, Amber);
        pickerStatus.WidthUnits = DimensionUnitType.Absolute;
        pickerStatus.Width = 520;
        pickerStatus.MaxNumberOfLines = 2;
        pickerStatus.IsTruncatingWithEllipsisOnLastLine = true;
    }

    private void PagePicker(int direction)
    {
        if (!DebugPicker && !pickingLevel) ChooseWorld(FirstWorld + direction * banners.Length);
        else ChooseLevel(FirstLevel + direction * PageSize);
    }

    private static string WorldLabel(string world) => world.StartsWith("world", StringComparison.OrdinalIgnoreCase)
        ? "World " + world[5..] : world == LevelFiles.Tutorials ? "Tutorials" : world;

    // The editor, network and replay formats keep the numbered room identifiers.
    private (string Title, int Crest) RoomArt(LevelFile level) => (level.PvP, level.Name) switch
    {
        (false, "world1-1") => ("LANTERN GATE", 0),
        (false, "world1-2") => ("ROSE NAVE", 1),
        (false, "world1-3") => ("BELLWORKS", 0),
        (false, "world1-4") => ("HIGH BELFRY", 3),
        (false, "world1-6") => ("THE COLLECTOR", 1),
        (false, "world1-5") => ("CATHEDRAL COLOSSUS", 1),
        (true, "world1-1") => ("CROWN COURT", 2),
        _ => (LevelLabel(level.Name), level.PvP ? 2 : levelWorldIndex % 2)
    };

    private void UpdatePickerView()
    {
        bool debug = DebugPicker, rows = debug || pickingLevel;
        pickerTitle.Text = debug ? "LEVEL BROWSER" : pickingLevel ? "SELECT LEVEL" : "SELECT WORLD";
        groups[2].IsVisible = debug;
        groupLine.X = (debug ? 538 : 641) + (int)pickerGroup * 103;
        for (int i = 0; i < groups.Length; i++)
        {
            groups[i].X = (debug ? 538 : 641) + i * 103;
            ButtonTint(groups[i], i == (int)pickerGroup ? new Color(58, 51, 78) : PixelUiTheme.Button);
        }
        rod.Visible = !debug;
        for (int i = 0; i < banners.Length; i++)
        {
            int index = FirstWorld + i;
            bool selected = index == levelWorldIndex;
            banners[i].IsVisible = !debug && index < levelWorlds.Length && (!pickingLevel || selected);
            if (!banners[i].IsVisible) continue;
            string world = levelWorlds[index];
            int crest = pickerPvP ? 2 : index % 2;
            bannerCrest[i].TextureLeft = crest * 48;
            bannerCloth[i].Color = selected ? Color.White : new Color(151, 155, 181);
            bannerCrest[i].Color = selected ? Color.White : new Color(176, 176, 197);
            bannerName[i].Text = world == "world1" ? "Vesper Keep" : WorldLabel(world);
        }
        archive.Visible = worldName.Visible = previousWorld.IsVisible = nextWorld.IsVisible = debug;
        worldName.Text = levelWorlds.Length == 0 ? "Empty" : WorldLabel(levelWorlds[levelWorldIndex]);
        previousWorld.IsEnabled = levelWorldIndex > 0;
        nextWorld.IsEnabled = levelWorldIndex + 1 < levelWorlds.Length;
        for (int i = 0; i < pickerRows.Length; i++)
        {
            var row = pickerRows[i];
            int index = FirstLevel + i;
            row.IsVisible = rows && i < PageSize && index < worldLevels.Length;
            if (!row.IsVisible) continue;
            var art = RoomArt(worldLevels[index]);
            row.Text = debug ? worldLevels[index].Tutorial switch
            {
                TutorialKind.None => worldLevels[index].Name,
                TutorialKind.Basics => "1   First steps",
                var kind => $"{(int)kind}   {kind}"
            } : art.Title;
            if (worldLevels[index].Arena == null) row.Text += "  !";
            else if (debug && worldLevels[index].IsBossLevel) row.Text += "   BOSS";
            int capacity = worldLevels[index].Arena?.PlayerSpawnCapacity ?? 0;
            row.IsEnabled = debug || party == null || party.Host && !party.Prepared && capacity >= party.Count;

            rowCrests[i].Visible = !debug;
            rowCrests[i].TextureLeft = 48 * art.Crest;
            row.Width = debug ? 230 : 120;
            row.Height = debug ? 44 : 120;
            row.Y = debug ? 195 + i * 50 : (worldLevels.Length - FirstLevel <= 4 ? 188 : 124) + i / 4 * 130;
            var text = ((ButtonVisual)row.Visual).TextInstance;
            text.FontScale = debug ? 1.25f : row.Text.Length <= 8 ? 1.25f : 1;
            text.Y = debug ? 0 : 30;
            text.MaxNumberOfLines = 1;
            text.IsTruncatingWithEllipsisOnLastLine = true;
            ButtonTint(row, index == worldLevelIndex ? PixelUiTheme.Primary : PixelUiTheme.Button);
        }
        var selectedLevel = worldLevels.Length == 0 ? null : worldLevels[worldLevelIndex];
        archiveBack.IsVisible = archiveFooter.Visible = debug;
        pickerHelp.Text = debug ? "Tab / Y   Focus" : Devices.Device(0) == 0 ?
            "Q / E   Mode      Esc   Back" : "LB / RB   Mode      B   Back";
        ruleDown.IsVisible = ruleUp.IsVisible = practiceMode.IsVisible =
            !debug && pickingLevel && party != null && (pickerPvP || selectedLevel?.Arena is { WavesEnabled: true, WaveCount: > 0 });
        if (practiceMode.IsVisible)
        {
            ruleDown.IsEnabled = ruleUp.IsEnabled = practiceMode.IsEnabled = party.Host && !party.Prepared;
            practiceMode.Text = pickerPvP ? $"Rounds   {party.Rules.Rounds}" :
                loadoutFlow.UnlimitedPractice && party.Peers == 1 ? "Unlimited" : $"Respawns   {party.Rules.Respawns}";
        }
        if (!debug) party?.FocusLevel(selectedLevel, pickingLevel);
        liveTick.Visible = debug && selectedLevel != null;
        int target = 210 + (worldLevelIndex - FirstLevel) * 50;
        if (target != cursorTo) { cursorFrom = (int)liveTick.Y; cursorTo = target; cursorTime = 0; }
        previewName.Visible = debug;
        previewName.Text = selectedLevel?.IsBossLevel == true ? $"{selectedLevel.Name}   /   BOSS LEVEL" : selectedLevel?.Name ?? "";
        pickerStatus.Text = selectedLevel?.Problem ?? (selectedLevel == null ? "No levels in this collection." : "");
        if (!debug && party != null && selectedLevel?.Arena?.PlayerSpawnCapacity < party.Count)
            pickerStatus.Text = $"Choose a level with {party.Count} player starts.";
        if (!debug && party?.Count == 1 && selectedLevel?.PvP == true)
            pickerStatus.Text = "PvP needs at least two players.";
        if (debug && pickerStatus.Text.Length > 0) previewName.Text = "";
        newLevel.IsVisible = newWorld.IsVisible = pickerOpen.IsVisible = debug;
        bool canCreateBoss = pickerUse == PickerUse.Editor && pickerGroup == PickerGroup.PvE;
        newBoss.IsVisible = newColossus.IsVisible = newCollector.IsVisible = canCreateBoss;
        pickerOpen.X = canCreateBoss ? 746 : 542;
        pickerOpen.Width = canCreateBoss ? 98 : 302;
        pickerOpen.Text = canCreateBoss ? "OPEN" : pickerUse == PickerUse.Editor ? "OPEN IN EDITOR" :
            selectedLevel is { Tutorial: not TutorialKind.None } ? "START TUTORIAL" : "OPEN IN PLAYGROUND";
        pickerOpen.IsEnabled = selectedLevel?.Arena != null;
        ButtonTint(pickerOpen, PixelUiTheme.Primary);
        pickerHint.Visible = !debug && party is { Host: false };
        pickerHint.X = 48;
        pickerHint.Y = 398;
        pickerHint.Text = "Host choosing";
        int count = rows ? worldLevels.Length : levelWorlds.Length;
        int page = rows ? FirstLevel : FirstWorld, size = rows ? PageSize : banners.Length;
        pickerPrev.IsVisible = pickerNext.IsVisible = count > size;
        pickerPrev.X = canCreateBoss ? 650 : debug ? 412 : 64;
        pickerNext.X = canCreateBoss ? 698 : debug ? 463 : 220;
        pickerStatus.Y = debug ? 366 : 380;
        pickerPrev.IsEnabled = page > 0;
        pickerNext.IsEnabled = page + size < count;
        AnimatePicker(0);
    }

    private void AnimatePicker(double elapsed)
    {
        double slide = rodPosition;
        if (DebugPicker)
        {
            cursorTime = Math.Min(1, cursorTime + elapsed / .085);
            liveTick.Y = 2 * (int)Math.Round((cursorTo + (cursorFrom - cursorTo) * Math.Pow(1 - cursorTime, 3)) / 2);
        }
        else
        {
            rodPosition = Math.Clamp(rodPosition + (pickingLevel ? 1 : -1) * elapsed / .18, 0, 1);
            slide = Math.Round(rodPosition * 6) / 6;
            double t = 1 - Math.Pow(1 - slide, 4);
            for (int i = 0; i < banners.Length; i++)
            {
                int start = levelWorlds.Length - FirstWorld == 1 ? 166 : 82 + 168 * i;
                banners[i].X = 2 * (int)Math.Round(start + (FirstWorld + i == levelWorldIndex ? (32 - start) * t : 0));
            }
        }
        for (int i = 0; i < pickerRows.Length; i++)
        {
            double t = Math.Clamp((slide - i * .08) / (1 - i * .08), 0, 1);
            int cols = Math.Min(4, worldLevels.Length - FirstLevel);
            pickerRows[i].X = DebugPicker ? 22 : 2 * (155 + (4 - cols) * 33 + 66 * (i % 4) + (int)Math.Round(278 * Math.Pow(1 - t, 4)));
            if (!DebugPicker && pickerRows[i].IsVisible)
                ButtonTint(pickerRows[i], menus.Selected == pickerRows[i] || (party is { Host: false } && i == worldLevelIndex - FirstLevel)
                    ? PixelUiTheme.Primary : PixelUiTheme.Button);
        }
        if (practiceMode.IsVisible)
        {
            void Tint(Button button) => ButtonTint(button, menus.Selected == button ? PixelUiTheme.Primary : PixelUiTheme.Button);
            Tint(ruleDown);
            Tint(practiceMode);
            Tint(ruleUp);
        }
    }
}
