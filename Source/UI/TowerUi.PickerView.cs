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

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private readonly Button[] banners = new Button[2], pickerRows = new Button[4], groups = new Button[3];
    private readonly SpriteRuntime[] bannerCloth = new SpriteRuntime[2], bannerCrest = new SpriteRuntime[2];
    private readonly TextRuntime[] bannerName = new TextRuntime[2];
    private readonly SpriteRuntime[] rowCrests = new SpriteRuntime[4];
    private readonly List<Texture2D> pickerTextures = new();
    private Button pickerOpen, newLevel, newWorld, pickerPrev, pickerNext, previousWorld, nextWorld;
    private TextRuntime pickerTitle, worldName, pickerStatus, previewName, pickerHint;
    private ContainerRuntime rod, archive, liveTick;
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
        Rect(levelPicker, 0, 0, 864, 74, new Color(21, 20, 34));
        Rect(levelPicker, 0, 72, 864, 2, new Color(86, 81, 101));
        Rect(levelPicker, 0, 420, 864, 60, new Color(21, 20, 34));
        Rect(levelPicker, 0, 420, 864, 2, new Color(86, 81, 101));
        pickerTitle = Label(levelPicker, "", 24, 17);
        PixelUiTheme.Font(pickerTitle, "Silkscreen");
        Label(levelPicker, "Tab / Y   Focus", 320, 27, Muted);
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
        var crests = Load("Ui/Pixel/Picker/WorldCrests");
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
            var crest = rowCrests[i] = Sprite(rowArt, crests, 14, 2, 40, 40);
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
        Action(levelPicker, "BACK", 16, 432, 98, BackFromPicker, 36);
        newWorld = Action(levelPicker, "+ WORLD", 128, 432, 126, () => NewEditorFile(true), 36);
        newLevel = Action(levelPicker, "+ LEVEL", 264, 432, 126, () => NewEditorFile(false), 36);
        pickerPrev = Action(levelPicker, "<", 412, 432, 42, () => PagePicker(-1), 36);
        pickerNext = Action(levelPicker, ">", 463, 432, 42, () => PagePicker(1), 36);
        pickerOpen = Action(levelPicker, "", 542, 432, 302, ConfirmLevel, 36);
        pickerHint = Label(levelPicker, "", 539, 439, Muted);
        pickerStatus = Label(levelPicker, "", 306, 366, Amber);
        pickerStatus.WidthUnits = DimensionUnitType.Absolute;
        pickerStatus.Width = 520;
        pickerStatus.MaxNumberOfLines = 2;
        pickerStatus.IsTruncatingWithEllipsisOnLastLine = true;
    }

    private void PagePicker(int direction)
    {
        if (!DebugPicker && !pickingLevel) ChooseWorld(FirstWorld + direction * banners.Length);
        else ChooseLevel(FirstLevel + direction * pickerRows.Length);
    }

    private static string WorldLabel(string world) => world.StartsWith("world", StringComparison.OrdinalIgnoreCase)
        ? "World " + world[5..] : world;

    private void UpdatePickerView()
    {
        bool debug = DebugPicker, rows = debug || pickingLevel;
        pickerTitle.Text = debug ? "LEVEL BROWSER" : pickingLevel ? "SELECT LEVEL" : "SELECT WORLD";
        groups[2].IsVisible = debug;
        for (int i = 0; i < groups.Length; i++)
        {
            groups[i].X = (debug ? 538 : 641) + i * 103;
            ButtonTint(groups[i], i == (int)pickerGroup ? PixelUiTheme.Primary : PixelUiTheme.Button);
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
            bannerName[i].Text = WorldLabel(world);
        }
        archive.Visible = worldName.Visible = previousWorld.IsVisible = nextWorld.IsVisible = debug;
        worldName.Text = levelWorlds.Length == 0 ? "Empty" : WorldLabel(levelWorlds[levelWorldIndex]);
        previousWorld.IsEnabled = levelWorldIndex > 0;
        nextWorld.IsEnabled = levelWorldIndex + 1 < levelWorlds.Length;
        for (int i = 0; i < pickerRows.Length; i++)
        {
            var row = pickerRows[i];
            int index = FirstLevel + i;
            row.IsVisible = rows && index < worldLevels.Length;
            if (!row.IsVisible) continue;
            row.Text = worldLevels[index].Arena == null ? worldLevels[index].Name + "  !" : worldLevels[index].Name;
            int capacity = worldLevels[index].Arena?.PlayerSpawnCapacity ?? 0;
            row.IsEnabled = debug || party == null || party.Host && !party.Prepared && capacity >= party.Count;
            if (!debug && capacity > 0 && party != null && capacity < party.Count) row.Text += $"   ({capacity} starts)";
            rowCrests[i].Visible = !debug;
            rowCrests[i].TextureLeft = 48 * (pickerPvP ? 2 : worldLevels[index].Name == "world1-2" ? 3 : levelWorldIndex % 2);
            row.Width = debug ? 230 : 508;
            row.Y = (debug ? 195 : 126) + i * (debug ? 50 : 56);
            ((ButtonVisual)row.Visual).TextInstance.FontScale = debug ? 1.25f : 1.75f;
            ButtonTint(row, index == worldLevelIndex ? PixelUiTheme.Primary : PixelUiTheme.Button);
        }
        var selectedLevel = worldLevels.Length == 0 ? null : worldLevels[worldLevelIndex];
        if (!debug) party?.FocusLevel(selectedLevel, pickingLevel);
        liveTick.Visible = debug && selectedLevel != null;
        int target = 210 + (worldLevelIndex - FirstLevel) * 50;
        if (target != cursorTo) { cursorFrom = (int)liveTick.Y; cursorTo = target; cursorTime = 0; }
        previewName.Visible = debug;
        previewName.Text = selectedLevel?.Name ?? "";
        pickerStatus.Text = selectedLevel?.Problem ?? (selectedLevel == null ? "No levels in this collection." : "");
        if (!debug && party != null && selectedLevel?.Arena?.PlayerSpawnCapacity < party.Count)
            pickerStatus.Text = $"Choose a level with {party.Count} player starts.";
        if (debug && pickerStatus.Text.Length > 0) previewName.Text = "";
        newLevel.IsVisible = newWorld.IsVisible = pickerOpen.IsVisible = debug;
        pickerOpen.Text = pickerUse == PickerUse.Editor ? "OPEN IN EDITOR" : "OPEN IN PLAYGROUND";
        pickerOpen.IsEnabled = selectedLevel?.Arena != null;
        ButtonTint(pickerOpen, PixelUiTheme.Primary);
        pickerHint.Visible = !debug;
        pickerHint.FontScale = 1.4f;
        pickerHint.Text = !debug && party is { Prepared: true } ? "Connecting party..." : party is { Host: false } && !debug ? "Host is choosing" : pickingLevel ? "Enter / A   Choose level" : "Enter / A   Open world";
        int count = rows ? worldLevels.Length : levelWorlds.Length;
        int page = rows ? FirstLevel : FirstWorld, size = rows ? pickerRows.Length : banners.Length;
        pickerPrev.IsVisible = pickerNext.IsVisible = count > size;
        pickerPrev.IsEnabled = page > 0;
        pickerNext.IsEnabled = page + size < count;
        AnimatePicker(0);
    }

    private void AnimatePicker(double elapsed)
    {
        if (DebugPicker)
        {
            cursorTime = Math.Min(1, cursorTime + elapsed / .085);
            liveTick.Y = 2 * (int)Math.Round((cursorTo + (cursorFrom - cursorTo) * Math.Pow(1 - cursorTime, 3)) / 2);
        }
        else
        {
            rodPosition = Math.Clamp(rodPosition + (pickingLevel ? 1 : -1) * elapsed / .18, 0, 1);
            double t = 1 - Math.Pow(1 - rodPosition, 3);
            for (int i = 0; i < banners.Length; i++)
            {
                int start = levelWorlds.Length - FirstWorld == 1 ? 166 : 82 + 168 * i;
                banners[i].X = 2 * (int)Math.Round(start + (FirstWorld + i == levelWorldIndex ? (32 - start) * t : 0));
            }
        }
        for (int i = 0; i < pickerRows.Length; i++)
        {
            double t = Math.Clamp((rodPosition - i * .08) / (1 - i * .08), 0, 1);
            pickerRows[i].X = DebugPicker ? 22 : 2 * (155 + (int)Math.Round(278 * Math.Pow(1 - t, 3)));
        }
    }
}
