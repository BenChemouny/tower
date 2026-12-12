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
        public TextRuntime Name, WeaponName, Number;
        public Button Left, Right;
        public ArcherLoadout Choice;
        public bool Local, Host;
        public int Frame;
        public TimeSpan Elapsed;
        public double BowTime;
    }
    private readonly LoadoutSlot[] loadoutSlots = new LoadoutSlot[Tower.Simulation.CoopWorld.PlayerCapacity];
    private MatchLoadout party;
    private readonly bool[] connectedPads = new bool[4];
    private readonly GamePadState[] previousPads = new GamePadState[4];
    private int LocalPad(int slot)
    {
        for (int pad = 0; party != null && pad < 4; pad++)
            if (party.Actor(party.Peer, pad) == slot) return pad;
        return -1;
    }
    private readonly record struct PortraitFrame(Rectangle Source, TimeSpan Duration);
    private readonly PortraitFrame[][] portraitFrames = new PortraitFrame[PlayerAppearance.Characters.Length][];
    private readonly List<Texture2D> loadoutTextures = new();
    private readonly Texture2D[] archerPortraits = new Texture2D[PlayerAppearance.Characters.Length];
    private readonly Texture2D[] selectionWeapons = new Texture2D[PlayerAppearance.Weapons.Length];
    private readonly Texture2D[] peltastIcons = new Texture2D[Tower.Simulation.CoopWorld.PlayerCapacity];
    private ContainerRuntime loadoutPage;
    private TextRuntime loadoutTitle, loadoutHint;
    private Button loadoutNext, loadoutBack;
    private CoopLobby loadoutFlow;
    private LoadoutStage loadoutStep;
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
        for (int slot = 0; slot < peltastIcons.Length; slot++)
        {
            peltastIcons[slot] = ArenaView.ColorSunwheel(selectionWeapons[1], ArenaView.ActorColor(slot));
            loadoutTextures.Add(peltastIcons[slot]);
        }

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
            view.Name.Text = "Join";
            const int weaponWidth = 92, weaponHeight = 40;
            var clip = view.WeaponTile = new ContainerRuntime
            {
                X = (slotWidth - weaponWidth) / 2, Y = 180, Width = weaponWidth, Height = weaponHeight, ClipsChildren = true
            };
            slot.Children.Add(clip);
            var tile = view.WeaponContent = new ContainerRuntime { Width = weaponWidth, Height = weaponHeight, HasEvents = true };
            clip.Children.Add(tile);
            Rect(tile, 0, 0, weaponWidth, weaponHeight, new Color(169, 145, 107));
            Rect(tile, 2, 2, weaponWidth - 4, weaponHeight - 4, new Color(34, 42, 55));
            view.Weapon = Art(tile, selectionWeapons[0], 42, 34);
            view.Weapon.X = 3;
            view.Weapon.Y = 3;
            view.WeaponName = Center(tile, "", 40, 8, 51, .70f, name: true);
            view.WeaponName.Color = stageGold;
            tile.Click += (_, _) => { if (LocalPad(owner) is >= 0 and var pad) ConfirmLoadout(pad); };
            view.Left = Action(slot, "<", 0, 247, arrowWidth, () => { if (LocalPad(owner) is >= 0 and var pad) CycleLoadout(pad, -1); }, height: 30);
            view.Right = Action(slot, ">", slotWidth - arrowWidth, 247, arrowWidth, () => { if (LocalPad(owner) is >= 0 and var pad) CycleLoadout(pad, 1); }, height: 30);
            ButtonTint(view.Left, new Color(69, 76, 91));
            ButtonTint(view.Right, new Color(69, 76, 91));
            view.Portrait.Visible = clip.Visible = view.Left.IsVisible = view.Right.IsVisible = false;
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
            if (view.WeaponTile.Visible && view.BowTime < .14)
            {
                view.BowTime = Math.Min(.14, view.BowTime + elapsed.TotalSeconds);
                int inset = 2 * (int)Math.Round(23 * Math.Pow(1 - view.BowTime / .14, 3));
                view.WeaponTile.X = 14 + inset;
                view.WeaponTile.Width = 92 - inset * 2;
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

    private void ShowSlot(int index, ArcherLoadout choice, bool local, bool host = false)
    {
        var view = loadoutSlots[index];
        var previous = view.Choice;
        if (previous == choice && view.Local == local && view.Host == host)
            return;
        view.Choice = choice;
        view.Local = local;
        view.Host = host;
        bool present = choice.Stage != LoadoutStage.Empty;
        view.Portrait.Visible = present;
        view.Number.Color = local ? stageGold : new Color(154, 149, 153);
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
        view.Left.Y = view.Right.Y = choice.Stage == LoadoutStage.Character ? 247 : 222;
        if (previous.Stage < LoadoutStage.Weapon) view.BowTime = 0;
        view.WeaponTile.Visible = choice.Stage is LoadoutStage.Weapon or LoadoutStage.Ready;
        view.Weapon.Texture = choice.Weapon == 1 ? peltastIcons[index] : selectionWeapons[choice.Weapon];
        view.Weapon.Color = choice.Weapon == 2 ? ArenaView.ActorColor(index) : Color.White;
        view.WeaponName.Text = PlayerAppearance.Weapons[choice.Weapon];
        view.WeaponName.FontScale = choice.Weapon == 2 ? .40f : choice.Weapon == 1 ? .47f : .70f;
    }

    internal bool PartyPickerVisible => party != null && levelPicker.Visible;
    internal bool PartyHallVisible => party != null && loadoutPage.Visible;
    private MatchLoadout.Cursor? displayedFocus;

    internal void OpenLocalParty()
    {
        loadoutFlow.ReturnToMenu();
        loadoutFlow.LocalParty = new MatchLoadout(0, 1);
        loadoutFlow.LocalParty.Choose(0, new((byte)loadoutFlow.SelectedAppearance.Character, (byte)loadoutFlow.SelectedAppearance.Weapon, LoadoutStage.Character));
        BindParty(loadoutFlow.LocalParty);
    }

    private void BindParty(MatchLoadout roster)
    {
        CancelLevelPicker();
        party = roster;
        displayedFocus = null;
        for (int i = 0; i < previousPads.Length; i++)
            previousPads[i] = GamePad.GetState((PlayerIndex)i);
        RefreshParty();
    }

    private void RefreshOnlineLoadout(CoopLobby flow)
    {
        var roster = flow.Session.Match.SelectingLoadout ? flow.Session.Match.Loadout :
            flow.LocalParty is { IntroFinished: false } local ? local : null;
        if (party != roster) BindParty(roster);
        else RefreshParty();
    }

    private void RefreshParty()
    {
        if (party == null) return;
        for (int i = 1; i < connectedPads.Length; i++)
        {
            bool connected = GamePad.GetState((PlayerIndex)i).IsConnected;
            if (!connected && connectedPads[i]) party.DisconnectPad(i);
            connectedPads[i] = connected;
        }
        if (party.Picking)
        {
            if (levelChosen == null) OpenLevelPicker(level => party.Select(level));
            if (!party.Host && displayedFocus != party.Focus)
            {
                var focus = party.Focus;
                SetPickerGroup(focus.PvP ? PickerGroup.PvP : PickerGroup.PvE);
                int world = Array.IndexOf(levelWorlds, focus.World);
                if (focus.InWorld) OpenWorld(world);
                else ChooseWorld(world);
                ChooseLevel(Array.FindIndex(worldLevels, l => l.Name == focus.Level));
                displayedFocus = focus;
            }
            return;
        }
        displayedFocus = null;
        if (levelChosen != null)
        {
            CancelLevelPicker();
            for (int i = 0; i < previousPads.Length; i++) previousPads[i] = GamePad.GetState((PlayerIndex)i);
        }
        int count = 0;
        for (int peer = 0; peer < party.Peers; peer++)
        {
            for (int pad = 0; pad < 4; pad++)
            {
                var choice = party.Choice(peer, pad);
                if (choice.Stage == LoadoutStage.Empty || count == 4) continue;
                ShowSlot(count++, choice, peer == party.Peer, peer == 0 && pad == 0);
            }
        }
        while (count < 4) ShowSlot(count++, default, false);
        loadoutStep = party.Local(0).Stage;
        loadoutTitle.Text = "Character Selection";
        loadoutNext.IsVisible = !party.Picking && (loadoutStep != LoadoutStage.Ready || party.Host);
        loadoutNext.IsEnabled = loadoutStep != LoadoutStage.Ready || party.AllReady;
        loadoutNext.Text = loadoutStep switch
        {
            LoadoutStage.Character => "Choose archer",
            LoadoutStage.Weapon => "Equip " + PlayerAppearance.Weapons[party.Local(0).Weapon],
            _ => "Choose level  >"
        };
        loadoutBack.Text = loadoutStep == LoadoutStage.Character ? "Leave" : "Back";
        loadoutBack.IsEnabled = !party.Picking;
        loadoutHint.Text = party.Picking ? "Host is choosing the level" : party.Count > 4 ? "Four slots available. One controller must leave." :
            loadoutStep == LoadoutStage.Ready ? party.AllReady ? party.Host ? "Party ready" : "Waiting for host" :
            "Waiting for all archers" : loadoutStep == LoadoutStage.Weapon && party.Local(0).Weapon == 2 ?
            "Hold X / Z or pad X / Y to aim   Release to throw" : "Left / Right to browse   A to choose or join";
    }

    private void CycleLoadout(int pad, int direction)
    {
        if (party == null || party.Picking) return;
        var choice = party.Local(pad);
        if (choice.Stage == LoadoutStage.Character)
            party.Choose(pad, choice with { Character = (byte)((choice.Character + archerPortraits.Length + direction) % archerPortraits.Length) });
        else if (choice.Stage == LoadoutStage.Weapon)
            party.Choose(pad, choice with { Weapon = (byte)((choice.Weapon + selectionWeapons.Length + direction) % selectionWeapons.Length) });
        else return;
        audio.Play("ui-focus", .16f);
        RefreshParty();
    }

    private void ConfirmLoadout() => ConfirmLoadout(0);
    private void ConfirmLoadout(int pad)
    {
        if (party == null || party.Picking) return;
        var choice = party.Local(pad);
        if (choice.Stage == LoadoutStage.Ready)
        {
            if (pad == 0) party.OpenPicker();
        }
        else
            party.Choose(pad, choice with { Stage = choice.Stage + 1 });
        audio.Play("ui-confirm", .24f);
        RefreshParty();
    }

    private void BackLoadout() => BackLoadout(0);
    private void BackLoadout(int pad)
    {
        if (party == null || party.Picking) return;
        var choice = party.Local(pad);
        if (pad == 0 && choice.Stage == LoadoutStage.Character)
        {
            loadoutFlow.ReturnToMenu();
            BindParty(null);
        }
        else if (choice.Stage != LoadoutStage.Empty)
            party.Choose(pad, choice with { Stage = choice.Stage - 1 });
        RefreshParty();
    }

    private bool HandleLoadoutInput(HostInput input)
    {
        for (int i = 0; party != null && i < previousPads.Length; i++)
        {
            var pad = i == 0 ? input.GamePad : GamePad.GetState((PlayerIndex)i);
            var old = previousPads[i];
            previousPads[i] = pad;
            if (!input.IsActive) continue;
            bool Press(Buttons b) => pad.IsButtonDown(b) && old.IsButtonUp(b);
            bool Key(Keys k) => i == 0 && input.Pressed(k);
            if (Press(Buttons.B) || Key(Keys.Back)) BackLoadout(i);
            else if (Press(Buttons.A) || Press(Buttons.Start) || Key(Keys.Enter) || Key(Keys.Space)) ConfirmLoadout(i);
            else if (Press(Buttons.DPadLeft) || Press(Buttons.LeftThumbstickLeft) || Key(Keys.Left)) CycleLoadout(i, -1);
            else if (Press(Buttons.DPadRight) || Press(Buttons.LeftThumbstickRight) || Key(Keys.Right)) CycleLoadout(i, 1);
        }
        return true;
    }
}
