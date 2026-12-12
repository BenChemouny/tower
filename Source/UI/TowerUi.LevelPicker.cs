using System;
using System.IO;
using System.Linq;
using Gum.Forms.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Tower.Input;
using Tower.Session.Configuration;
using Tower.Session.Netcode;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    internal enum PickerUse { Play, Playground, Editor }
    private enum PickerGroup { PvE, PvP, Studies }

    private PickerUse pickerUse;
    private PickerGroup pickerGroup;
    private bool pickingLevel;
    private Button pickerFocus;
    private bool DebugPicker => pickerUse != PickerUse.Play;
    private int FirstWorld => levelWorldIndex / banners.Length * banners.Length;
    private int FirstLevel => worldLevelIndex / pickerRows.Length * pickerRows.Length;

    public void OpenLevelPicker(Action<LevelFile> choose, PickerUse use = PickerUse.Play)
    {
        pickerUse = use;
        pickingLevel = false;
        loadoutStep = LoadoutStage.Empty;
        lastLoadoutPad = GamePad.GetState(PlayerIndex.One);
        levelChosen = choose;
        showDiagnostics = showSpawn = false;
        string error = null;
        try { availableLevels = LevelFiles.List(includeStudies: DebugPicker); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            availableLevels = [];
            error = "Could not read level folders.";
            Console.Error.WriteLine(failure.Message);
        }
        SetPickerGroup(PickerGroup.PvE);
        if (error != null) pickerStatus.Text = error;
    }

    private void SetPickerGroup(PickerGroup group)
    {
        pickerGroup = group;
        pickerPvP = group == PickerGroup.PvP;
        pickingLevel = false;
        rodPosition = 0;
        levelWorlds = availableLevels.Where(f => f.PvP == pickerPvP &&
                f.World.StartsWith("visuals_", StringComparison.OrdinalIgnoreCase) == (group == PickerGroup.Studies))
            .Select(f => f.World).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        levelWorldIndex = 0;
        ChooseWorld(0);
    }

    private void ChooseWorld(int index)
    {
        levelWorldIndex = Math.Clamp(index, 0, Math.Max(0, levelWorlds.Length - 1));
        worldLevels = levelWorlds.Length == 0 ? [] : availableLevels
            .Where(f => f.PvP == pickerPvP && f.World == levelWorlds[levelWorldIndex]).ToArray();
        worldLevelIndex = 0;
        ChooseLevel(0);
    }

    private void ChooseLevel(int index)
    {
        worldLevelIndex = Math.Clamp(index, 0, Math.Max(0, worldLevels.Length - 1));
        UpdatePickerView();
        FocusPickerItem();
        if (DebugPicker) InvalidateLevelPreview();
    }

    private void FocusPickerItem()
    {
        pickerFocus = worldLevels.Length == 0 ? groups[(int)pickerGroup] :
            DebugPicker || pickingLevel ? pickerRows[worldLevelIndex - FirstLevel] : banners[levelWorldIndex - FirstWorld];
    }

    private void OpenWorld(int index)
    {
        if (index != levelWorldIndex) ChooseWorld(index);
        pickingLevel = true;
        UpdatePickerView();
        FocusPickerItem();
    }

    private void BackFromPicker()
    {
        if (!DebugPicker && party is { Host: false } or { Prepared: true }) return;
        if (!DebugPicker && pickingLevel)
        {
            pickingLevel = false;
            UpdatePickerView();
            FocusPickerItem();
        }
        else
        {
            if (!DebugPicker && party != null)
            {
                if (!party.Host || party.Prepared) return;
                party.BackToParty();
                RefreshParty();
                return;
            }
            CancelLevelPicker();
            RefreshParty();
        }
    }

    public void CancelLevelPicker()
    {
        levelChosen = null;
        loadoutStep = LoadoutStage.Empty;
        pickerFocus = null;
    }

    private void ConfirmLevel()
    {
        if (worldLevels.Length == 0 || worldLevels[worldLevelIndex].Arena == null) return;
        var choose = levelChosen;
        var level = worldLevels[worldLevelIndex];
        if (DebugPicker || party == null) CancelLevelPicker();
        else if (!party.Host || party.Prepared) return;
        choose?.Invoke(level);
    }

    private bool HandlePickerInput(HostInput input)
    {
        if (!DebugPicker && party is { Host: false } or { Prepared: true }) return true;
        var pad = input.GamePad;
        var previous = lastLoadoutPad;
        lastLoadoutPad = pad;
        if (!input.IsActive) return true;
        bool Press(Buttons b) => pad.IsButtonDown(b) && previous.IsButtonUp(b);
        int horizontal = (input.Pressed(Keys.Right) || Press(Buttons.DPadRight) || Press(Buttons.LeftThumbstickRight) ? 1 : 0)
            - (input.Pressed(Keys.Left) || Press(Buttons.DPadLeft) || Press(Buttons.LeftThumbstickLeft) ? 1 : 0);
        int vertical = (input.Pressed(Keys.Down) || Press(Buttons.DPadDown) || Press(Buttons.LeftThumbstickDown) ? 1 : 0)
            - (input.Pressed(Keys.Up) || Press(Buttons.DPadUp) || Press(Buttons.LeftThumbstickUp) ? 1 : 0);
        if (horizontal != 0 || vertical != 0)
        {
            if ((!DebugPicker && !pickingLevel) || (DebugPicker && horizontal != 0))
                ChooseWorld(levelWorldIndex + (horizontal != 0 ? horizontal : vertical));
            else ChooseLevel(worldLevelIndex + (vertical != 0 ? vertical : horizontal));
            audio.Play("ui-focus", .16f);
            return true;
        }
        if (Press(Buttons.LeftShoulder) || Press(Buttons.RightShoulder))
        {
            int count = DebugPicker ? 3 : 2;
            SetPickerGroup((PickerGroup)(((int)pickerGroup + count + (Press(Buttons.RightShoulder) ? 1 : -1)) % count));
            audio.Play("ui-focus", .16f);
            return true;
        }
        if (menus.Selected is Button selected && Array.IndexOf(pickerRows, selected) >= 0 &&
            (input.Pressed(Keys.Enter) || Press(Buttons.A)))
        {
            audio.Play("ui-confirm", .24f);
            ConfirmLevel();
            return true;
        }
        bool handled = menus.Handle(input, audio, cyclePadFocus: true);
        if ((input.Pressed(Keys.Tab) || Press(Buttons.Y)) && menus.Selected is Button tabbed)
        {
            int row = Array.IndexOf(pickerRows, tabbed);
            int banner = Array.IndexOf(banners, tabbed);
            if (row >= 0) ChooseLevel(FirstLevel + row);
            else if (banner >= 0 && !pickingLevel) ChooseWorld(FirstWorld + banner);
        }
        return handled;
    }
}
