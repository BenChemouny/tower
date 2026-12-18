using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Tower.App;
using Tower.Input;
using Tower.Presentation;
using Tower.Session.Netcode;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private sealed class LoadoutSlot
    {
        public SpriteRuntime Portrait, Weapon;
        public ContainerRuntime WeaponTile, WeaponContent;
        public TextRuntime Name, WeaponName, Number, Description, Device;
        public Button Left, Right;
        public ArcherLoadout Choice;
        public bool Local, Host;
        public int Frame;
        public TimeSpan Elapsed;
        public double WeaponTime;
    }
    private readonly LoadoutSlot[] loadoutSlots = new LoadoutSlot[Tower.Simulation.CoopWorld.PlayerCapacity];

    private readonly record struct PortraitFrame(Rectangle Source, TimeSpan Duration);
    private readonly PortraitFrame[][] portraitFrames = new PortraitFrame[PlayerAppearance.Characters.Length][];
    private readonly List<Texture2D> loadoutTextures = new();
    private readonly Texture2D[] archerPortraits = new Texture2D[PlayerAppearance.Characters.Length];
    private readonly Texture2D[] selectionWeapons = new Texture2D[PlayerAppearance.Weapons.Length];
    private readonly Texture2D[] peltastIcons = new Texture2D[Tower.Simulation.CoopWorld.PlayerCapacity];
    private ContainerRuntime loadoutPage;
    private Button loadoutNext;
    private static readonly Color stageGold = new(255, 208, 129), stageCream = new(245, 221, 191);

    private void CreateLoadoutScreen(GraphicsDevice device, CoopLobby flow)
    {
        loadoutFlow = flow;
        loadoutPage = Layer();
        loadoutPage.Width = CanvasWidth;
        var artDirectory = Path.Combine(AppContext.BaseDirectory, "Content", "Ui", "Pixel", "Selection");
        Texture2D Load(string name)
        {
            using var file = File.OpenRead(Path.Combine(artDirectory, name + ".png"));
            var texture = Texture2D.FromStream(device, file, DefaultColorProcessors.PremultiplyAlpha);
            loadoutTextures.Add(texture);
            return texture;
        }
        SpriteRuntime Art(ContainerRuntime parent, Texture2D texture, int width, int height)
        {
            var sprite = new SpriteRuntime
            {
                Texture = texture, Width = width, Height = height, WidthUnits = DimensionUnitType.Absolute,
                HeightUnits = DimensionUnitType.Absolute
            };
            parent.Children.Add(sprite);
            return sprite;
        }
        TextRuntime Center(ContainerRuntime parent, string text, int x, int y, int width, float scale, bool name = false)
        {
            var label = Label(parent, text, x, y, stageCream);
            if (name)
                PixelUiTheme.Font(label, "Silkscreen");
            label.WidthUnits = DimensionUnitType.Absolute;
            label.Width = width;
            label.FontScale = scale;
            label.HorizontalAlignment = RenderingLibrary.Graphics.HorizontalAlignment.Center;
            return label;
        }

        Art(loadoutPage, Load("BannerHall"), CanvasWidth, Height);
        for (int i = 0; i < archerPortraits.Length; i++)
        {
            string name = PlayerAppearance.Characters[i].Name;
            archerPortraits[i] = Load(name);
            portraitFrames[i] = ReadPortraitFrames(Path.Combine(artDirectory, name + ".json"), archerPortraits[i].Bounds);
        }
        for (int i = 0; i < selectionWeapons.Length; i++)
            selectionWeapons[i] = Load(PlayerAppearance.Weapons[i]);
        for (int slot = 0; slot < peltastIcons.Length; slot++)
        {
            peltastIcons[slot] = ArenaView.ColorSunwheel(selectionWeapons[1], ArenaView.ActorColor(slot));
            loadoutTextures.Add(peltastIcons[slot]);
        }

        PageHeading(loadoutPage, "CHARACTER SELECTION");
        const int slotWidth = 120, arrowWidth = 24;
        int slotsLeft = (CanvasWidth - loadoutSlots.Length * slotWidth) / 2;
        for (int i = 0; i < loadoutSlots.Length; i++)
        {
            int owner = i;
            var slot = new ContainerRuntime { X = slotsLeft + i * slotWidth, Width = slotWidth, Height = 406 };
            loadoutPage.Children.Add(slot);
            var view = loadoutSlots[i] = new LoadoutSlot();
            view.Device = Center(slot, "", 0, 80, slotWidth, .92f);
            view.Device.Color = Mint;
            view.Number = Center(slot, $"P{i + 1}", 0, 308, slotWidth, .8f, name: true);
            view.Number.Color = new Color(154, 149, 153);
            view.Portrait = Art(slot, archerPortraits[0], 72, 72);
            var hit = new ContainerRuntime { X = 24, Y = 226, Width = 72, Height = 72, HasEvents = true };
            slot.Children.Add(hit);
            hit.Click += (_, _) =>
            {
                if (LocalPad(owner) is >= 0 and var pad && party.Local(pad).Stage == LoadoutStage.Character)
                    ConfirmLoadout(pad);
            };
            view.Description = Center(slot, "", 0, 364, slotWidth, 1);
            view.Portrait.TextureAddress = Gum.Managers.TextureAddress.Custom;
            view.Portrait.X = (slotWidth - view.Portrait.Width) / 2;
            view.Portrait.Y = 226;
            view.Name = Center(slot, "", 0, 334, slotWidth, 1f, name: true);
            view.Name.Color = Muted;
            view.Name.Text = "Join";
            const int weaponWidth = 96, weaponHeight = 64;
            var clip = view.WeaponTile = new ContainerRuntime
            {
                X = (slotWidth - weaponWidth) / 2, Y = 152, Width = weaponWidth, Height = weaponHeight, ClipsChildren = true
            };
            slot.Children.Add(clip);
            var tile = view.WeaponContent = new ContainerRuntime { Width = weaponWidth, Height = weaponHeight, HasEvents = true };
            clip.Children.Add(tile);
            Rect(tile, 0, 0, weaponWidth, weaponHeight, stageGold);
            Rect(tile, 2, 2, weaponWidth - 4, weaponHeight - 4, new Color(34, 42, 55));
            view.Weapon = Art(tile, selectionWeapons[0], 48, 40);
            view.WeaponName = Center(tile, "", 0, 38, weaponWidth, 1);
            view.WeaponName.MaxNumberOfLines = 1;
            view.WeaponName.Color = stageGold;
            tile.Click += (_, _) =>
            {
                if (LocalPad(owner) is >= 0 and var pad && party.Local(pad).Stage == LoadoutStage.Weapon)
                    ConfirmLoadout(pad);
            };
            view.Left = Action(slot, "<", 0, 247, arrowWidth, () => { if (LocalPad(owner) is >= 0 and var pad) CycleLoadout(pad, -1); }, height: 30);
            view.Right = Action(slot, ">", slotWidth - arrowWidth, 247, arrowWidth, () => { if (LocalPad(owner) is >= 0 and var pad) CycleLoadout(pad, 1); }, height: 30);
            ButtonTint(view.Left, new Color(69, 76, 91));
            ButtonTint(view.Right, new Color(69, 76, 91));
            view.Portrait.Visible = clip.Visible = view.Left.IsVisible = view.Right.IsVisible = false;
        }
        Action(loadoutPage, "Controls  F8 / Y", 24, 430, 210, () => OpenControls(0), height: 40);
        Center(loadoutPage, "Backspace / B   Back", 618, 440, 226, .9f);
        loadoutNext = FooterAction(loadoutPage, "Continue", 260, 344, ConfirmLoadout);
        ButtonTint(loadoutNext, PixelUiTheme.Primary);
        loadoutPage.Visible = false;
    }

    private static PortraitFrame[] ReadPortraitFrames(string path, Rectangle bounds)
    {
        using var stream = File.OpenRead(path);
        using var atlas = JsonDocument.Parse(stream);
        var frames = atlas.RootElement.GetProperty("frames");
        var result = new PortraitFrame[frames.GetArrayLength()];
        if (result.Length == 0)
            throw new InvalidDataException($"Empty portrait atlas in {path}.");

        int index = 0;
        foreach (var frame in frames.EnumerateArray())
        {
            var rect = frame.GetProperty("frame");
            var source = new Rectangle(rect.GetProperty("x").GetInt32(), rect.GetProperty("y").GetInt32(),
                rect.GetProperty("w").GetInt32(), rect.GetProperty("h").GetInt32());
            int milliseconds = frame.GetProperty("duration").GetInt32();
            if (milliseconds <= 0 || source.Width <= 0 || source.Height <= 0 || !bounds.Contains(source))
                throw new InvalidDataException($"Invalid portrait frame {index} in {path}.");
            result[index++] = new PortraitFrame(source, TimeSpan.FromMilliseconds(milliseconds));
        }
        return result;
    }

    private void ApplyPortraitFrame(LoadoutSlot view)
    {
        Rectangle source = portraitFrames[view.Choice.Character][view.Frame].Source;
        view.Portrait.TextureLeft = source.X;
        view.Portrait.TextureTop = source.Y;
        view.Portrait.TextureWidth = source.Width;
        view.Portrait.TextureHeight = source.Height;
    }

    private void UpdatePortrait(TimeSpan elapsed)
    {
        if (!ShowingLoadout)
            return;
        foreach (var view in loadoutSlots)
        {
            if (view.Choice.Stage == LoadoutStage.Empty)
                continue;
            var frames = portraitFrames[view.Choice.Character];
            if (view.WeaponTile.Visible && view.WeaponTime < .14)
            {
                view.WeaponTime = Math.Min(.14, view.WeaponTime + elapsed.TotalSeconds);
                double progress = view.WeaponTime >= .14 ? 1 : Step30(view.WeaponTime) / .14;
                int inset = Snap(48 * Math.Pow(1 - progress, 4));
                view.WeaponTile.X = 12 + inset;
                view.WeaponTile.Width = 96 - inset * 2;
                view.WeaponContent.X = -inset;
            }
            view.Elapsed += elapsed;
            if (view.Elapsed < frames[view.Frame].Duration)
                continue;
            do
            {
                view.Elapsed -= frames[view.Frame].Duration;
                view.Frame = (view.Frame + 1) % frames.Length;
            } while (view.Elapsed >= frames[view.Frame].Duration);
            ApplyPortraitFrame(view);
        }
    }

    private void ShowSlot(int index, ArcherLoadout choice, int seat = -1, bool host = false)
    {
        var view = loadoutSlots[index];
        bool local = seat >= 0;
        view.Device.Text = local ? LocalControls.Label(Devices.Device(seat)) :
            choice.Stage == LoadoutStage.Empty ? "" : "Online";
        view.Description.Text = choice.Stage == LoadoutStage.Empty ? "Enter / A" :
            !local ? "" : choice.Stage switch
            {
                LoadoutStage.Character => Devices.Device(seat) == 0 ? "Enter" : "A",
                LoadoutStage.Weapon => $"Hold {Devices.Prompt(seat, Binding.Fire)}\n" +
                    (choice.Weapon == 1 ? "to guard" : "to aim"),
                _ => $"Jump {Devices.Prompt(seat, Binding.Jump)}\nDodge {Devices.Prompt(seat, Binding.Dodge)}"
            };
        var previous = view.Choice;
        if (previous == choice && view.Local == local && view.Host == host)
            return;
        view.Choice = choice;
        view.Local = local;
        view.Host = host;
        bool present = choice.Stage != LoadoutStage.Empty;
        view.Portrait.Visible = present;
        view.Number.Color = local ? Mint : Muted;
        view.Name.Color = present ? stageGold : Muted;
        view.Number.Text = $"P{index + 1}" + (choice.Stage == LoadoutStage.Ready ? " READY" : host ? " HOST" : "");
        view.Name.Text = present ? PlayerAppearance.Characters[choice.Character].Name : "Join";
        if (present && (previous.Stage == LoadoutStage.Empty || previous.Character != choice.Character))
        {
            view.Elapsed = TimeSpan.Zero;
            view.Frame = 0;
            view.Portrait.Texture = archerPortraits[choice.Character];
            ApplyPortraitFrame(view);
        }
        view.Left.IsVisible = view.Right.IsVisible = local && (choice.Stage == LoadoutStage.Character ||
            choice.Stage == LoadoutStage.Weapon && selectionWeapons.Length > 1);
        view.Left.Y = view.Right.Y = choice.Stage == LoadoutStage.Character ? 247 : 218;
        if (previous.Stage < LoadoutStage.Weapon) view.WeaponTime = 0;
        view.WeaponTile.Visible = choice.Stage is LoadoutStage.Weapon or LoadoutStage.Ready;
        view.Weapon.Texture = choice.Weapon == 1 ? peltastIcons[index] : selectionWeapons[choice.Weapon];
        int scale = choice.Weapon == 1 ? 2 : 1;
        view.Weapon.Width = view.Weapon.Texture.Width * scale;
        view.Weapon.Height = view.Weapon.Texture.Height * scale;
        view.Weapon.X = (96 - view.Weapon.Width) / 2;
        view.Weapon.Y = (40 - view.Weapon.Height) / 2;
        view.Weapon.Color = choice.Weapon == 2 ? ArenaView.ActorColor(index) : Color.White;
        view.WeaponName.Text = PlayerAppearance.Weapons[choice.Weapon].ToUpperInvariant();
    }
}
