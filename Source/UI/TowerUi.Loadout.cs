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
        public ContainerRuntime WeaponTile;
        public TextRuntime Name, WeaponName, Number;
        public Button Left, Right;
        public ArcherLoadout Choice;
        public bool Local;
        public int Frame;
        public TimeSpan Elapsed;
    }
    private readonly LoadoutSlot[] loadoutSlots = new LoadoutSlot[Tower.Simulation.CoopWorld.PlayerCapacity];
    private MatchLoadout onlineLoadout;
    private int LocalLoadoutSlot => onlineLoadout?.Slot ?? 0;
    private readonly record struct PortraitFrame(Rectangle Source, TimeSpan Duration);
    private readonly PortraitFrame[][] portraitFrames = new PortraitFrame[PlayerAppearance.Characters.Length][];
    private readonly List<Texture2D> loadoutTextures = new();
    private readonly Texture2D[] archerPortraits = new Texture2D[PlayerAppearance.Characters.Length];
    private readonly Texture2D[] selectionWeapons = new Texture2D[PlayerAppearance.Weapons.Length];
    private ContainerRuntime loadoutPage;
    private TextRuntime loadoutTitle, loadoutHint;
    private Button loadoutNext, loadoutBack;
    private CoopLobby loadoutFlow;
    private PlayerAppearance draftAppearance;
    private LoadoutStage loadoutStep;
    private bool soloPicker;
    private GamePadState lastLoadoutPad;
    private bool ShowingLoadout => loadoutStep != LoadoutStage.Empty;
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

        loadoutTitle = Center(loadoutPage, "", 0, 8, CanvasWidth, 2.2f);
        const int slotWidth = 120, arrowWidth = 24;
        int slotsLeft = (CanvasWidth - loadoutSlots.Length * slotWidth) / 2;
        for (int i = 0; i < loadoutSlots.Length; i++)
        {
            int owner = i;
            var slot = new ContainerRuntime { X = slotsLeft + i * slotWidth, Width = slotWidth, Height = 406 };
            loadoutPage.Children.Add(slot);
            var view = loadoutSlots[i] = new LoadoutSlot();
            view.Number = Center(slot, $"P{i + 1}", 0, 308, slotWidth, .8f, name: true);
            view.Number.Color = new Color(154, 149, 153);
            view.Portrait = Art(slot, archerPortraits[0], 72, 72);
            view.Portrait.TextureAddress = Gum.Managers.TextureAddress.Custom;
            view.Portrait.X = (slotWidth - view.Portrait.Width) / 2;
            view.Portrait.Y = 226;
            view.Name = Center(slot, "", 0, 328, slotWidth, 1.15f, name: true);
            view.Name.Color = stageGold;
            const int weaponWidth = 92, weaponHeight = 40;
            var tile = view.WeaponTile = new ContainerRuntime
            {
                X = (slotWidth - weaponWidth) / 2, Y = 180, Width = weaponWidth, Height = weaponHeight, HasEvents = true
            };
            slot.Children.Add(tile);
            Rect(tile, 0, 0, weaponWidth, weaponHeight, new Color(169, 145, 107));
            Rect(tile, 2, 2, weaponWidth - 4, weaponHeight - 4, new Color(34, 42, 55));
            view.Weapon = Art(tile, selectionWeapons[0], 42, 34);
            view.Weapon.X = 3;
            view.Weapon.Y = 3;
            view.WeaponName = Center(tile, "", 40, 8, 51, .70f, name: true);
            view.WeaponName.Color = stageGold;
            tile.Click += (_, _) => { if (owner == LocalLoadoutSlot) ConfirmLoadout(); };
            view.Left = Action(slot, "<", 0, 247, arrowWidth, () => { if (owner == LocalLoadoutSlot) CycleLoadout(-1); }, height: 30);
            view.Right = Action(slot, ">", slotWidth - arrowWidth, 247, arrowWidth, () => { if (owner == LocalLoadoutSlot) CycleLoadout(1); }, height: 30);
            ButtonTint(view.Left, new Color(69, 76, 91));
            ButtonTint(view.Right, new Color(69, 76, 91));
            view.Portrait.Visible = tile.Visible = view.Left.IsVisible = view.Right.IsVisible = false;
        }
        loadoutHint = Center(loadoutPage, "", 148, 431, 440, .85f);
        loadoutBack = Action(loadoutPage, "Back", 26, 420, 106, BackLoadout, height: 40);
        loadoutNext = Action(loadoutPage, "Choose weapon", 600, 420, 238, ConfirmLoadout, height: 40);
        ButtonTint(loadoutBack, new Color(86, 64, 78));
        ButtonTint(loadoutNext, new Color(141, 94, 66));
        ((ButtonVisual)loadoutBack.Visual).TextInstance.FontScale = 1f;
        ((ButtonVisual)loadoutNext.Visual).TextInstance.FontScale = 1f;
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

    private void ShowSlot(int index, ArcherLoadout choice, bool local)
    {
        var view = loadoutSlots[index];
        var previous = view.Choice;
        if (previous == choice && view.Local == local)
            return;
        view.Choice = choice;
        view.Local = local;
        bool present = choice.Stage != LoadoutStage.Empty;
        view.Portrait.Visible = present;
        view.Number.Color = local ? stageGold : new Color(154, 149, 153);
        view.Number.Text = choice.Stage == LoadoutStage.Ready ? $"P{index + 1} READY" : $"P{index + 1}";
        view.Name.Text = present ? PlayerAppearance.Characters[choice.Character].Name : "";
        if (present && (previous.Stage == LoadoutStage.Empty || previous.Character != choice.Character))
        {
            view.Elapsed = TimeSpan.Zero;
            view.Frame = 0;
            view.Portrait.Texture = archerPortraits[choice.Character];
            ApplyPortraitFrame(view);
        }
        view.Left.IsVisible = view.Right.IsVisible = local && (choice.Stage == LoadoutStage.Character ||
            choice.Stage == LoadoutStage.Weapon && selectionWeapons.Length > 1);
        view.Left.Y = view.Right.Y = choice.Stage == LoadoutStage.Character ? 247 : 185;
        view.WeaponTile.Visible = choice.Stage is LoadoutStage.Weapon or LoadoutStage.Ready;
        view.Weapon.Texture = selectionWeapons[choice.Weapon];
        view.WeaponName.Text = PlayerAppearance.Weapons[choice.Weapon];
    }

    private void RefreshOnlineLoadout(CoopLobby flow)
    {
        var match = flow.Session.Match;
        var roster = match.SelectingLoadout ? match.Loadout : null;
        if (onlineLoadout != roster)
        {
            onlineLoadout = roster;
            loadoutStep = LoadoutStage.Empty;
            for (int i = 0; i < loadoutSlots.Length; i++)
                ShowSlot(i, default, false);
            if (roster != null)
            {
                soloPicker = false;
                draftAppearance = flow.SelectedAppearance;
                lastLoadoutPad = GamePad.GetState(PlayerIndex.One);
                ShowLoadoutStage(LoadoutStage.Character);
            }
        }
        if (roster != null)
            for (int i = 0; i < loadoutSlots.Length; i++)
                ShowSlot(i, roster[i], i == roster.Slot);
    }

    private void BeginLoadout(bool solo)
    {
        soloPicker = solo;
        if (!solo)
        {
            loadoutStep = LoadoutStage.Empty;
            return;
        }
        draftAppearance = loadoutFlow.SelectedAppearance;
        for (int i = 0; i < loadoutSlots.Length; i++)
            ShowSlot(i, default, false);
        lastLoadoutPad = GamePad.GetState(PlayerIndex.One);
        ShowLoadoutStage(LoadoutStage.Character);
    }

    private void ShowLoadoutStage(LoadoutStage step)
    {
        loadoutStep = step;
        bool characters = step == LoadoutStage.Character;
        var choice = new ArcherLoadout((byte)draftAppearance.Character, (byte)draftAppearance.Weapon, step);
        onlineLoadout?.Choose(choice);
        ShowSlot(LocalLoadoutSlot, choice, true);
        bool ready = step == LoadoutStage.Ready;
        loadoutHint.Text = ready ? "Waiting for the other archers" : lastLoadoutPad.IsConnected
            ? characters ? "D-pad to browse   A to choose" : "A to equip   B to go back"
            : characters ? "Left / Right to browse   Enter to choose" : "Enter to equip   Backspace to go back";
        loadoutTitle.Text = ready ? "Ready for the arena" : characters ? "Choose an archer" : "Choose a weapon";
        loadoutBack.Text = onlineLoadout != null && step != LoadoutStage.Weapon ? "Leave" : "Back";
        loadoutNext.IsVisible = !ready;
        loadoutNext.Text = characters ? "Choose weapon  >" : $"Equip {PlayerAppearance.Weapons[choice.Weapon]}  >";
    }

    private void CycleLoadout(int direction)
    {
        if (loadoutStep == LoadoutStage.Character)
            draftAppearance = draftAppearance with
            {
                Character = (draftAppearance.Character + direction + archerPortraits.Length) % archerPortraits.Length
            };
        else if (loadoutStep == LoadoutStage.Weapon && selectionWeapons.Length > 1)
            draftAppearance = draftAppearance with
            {
                Weapon = (draftAppearance.Weapon + direction + selectionWeapons.Length) % selectionWeapons.Length
            };
        else
            return;
        audio.Play("ui-focus", .16f);
        ShowLoadoutStage(loadoutStep);
    }

    private void ConfirmLoadout()
    {
        if (loadoutStep == LoadoutStage.Character)
            ShowLoadoutStage(LoadoutStage.Weapon);
        else if (loadoutStep == LoadoutStage.Weapon)
        {
            loadoutFlow.SelectedAppearance = draftAppearance;
            if (onlineLoadout != null)
                ShowLoadoutStage(LoadoutStage.Ready);
            else
                loadoutStep = LoadoutStage.Empty;
        }
    }

    private void BackLoadout()
    {
        if (loadoutStep == LoadoutStage.Weapon)
            ShowLoadoutStage(LoadoutStage.Character);
        else if (onlineLoadout != null)
            loadoutFlow.ReturnToMenu();
        else
            CancelLevelPicker();
    }

    public bool HandleLoadoutEscape()
    {
        if (!soloPicker && onlineLoadout == null)
            return false;
        if (ShowingLoadout)
            BackLoadout();
        else
            BackFromLevelPicker();
        return true;
    }

    private bool HandleSoloArenaPad(HostInput input)
    {
        var pad = input.GamePad;
        var previous = lastLoadoutPad;
        lastLoadoutPad = pad;
        if (!input.IsActive)
            return false;
        bool Press(Buttons button) => pad.IsButtonDown(button) && previous.IsButtonUp(button);
        if (Press(Buttons.B))
            BackFromLevelPicker();
        else if (Press(Buttons.A))
            ConfirmLevel();
        else if (Press(Buttons.DPadLeft))
            MoveLevel(-1);
        else if (Press(Buttons.DPadRight))
            MoveLevel(1);
        else if (Press(Buttons.LeftShoulder))
            MoveWorld(-1);
        else if (Press(Buttons.RightShoulder))
            MoveWorld(1);
        else
            return false;
        return true;
    }

    private bool HandleLoadoutInput(HostInput input)
    {
        var pad = input.GamePad;
        bool Press(Buttons button) => pad.IsButtonDown(button) && lastLoadoutPad.IsButtonUp(button);
        bool left = input.Pressed(Keys.Left) || Press(Buttons.DPadLeft) || Press(Buttons.LeftThumbstickLeft);
        bool right = input.Pressed(Keys.Right) || input.Pressed(Keys.Tab) || Press(Buttons.DPadRight) || Press(Buttons.LeftThumbstickRight);
        bool back = input.Pressed(Keys.Back) || Press(Buttons.B);
        bool confirm = input.Pressed(Keys.Enter) || input.Pressed(Keys.Space) || Press(Buttons.A);
        lastLoadoutPad = pad;
        if (!input.IsActive)
            return true;
        if (back)
            BackLoadout();
        else if (confirm)
            ConfirmLoadout();
        else if (left != right)
            CycleLoadout(left ? -1 : 1);
        return true;
    }
}
