using System;
using System.IO;
using System.Linq;
using Tower.Session.Configuration;
using Tower.Simulation;
using Tower.Session.Netcode;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    public void OpenLevelPicker(Action<LevelFile> choose, bool solo = false, bool includeStudies = false)
    {
        BeginLoadout(solo);
        editorPicker = false;
        pickerNewLevel.IsVisible = pickerNewWorld.IsVisible = false;
        levelChosen = choose;
        showDiagnostics = showSpawn = false;
        try
        {
            availableLevels = LevelFiles.List(includeStudies: includeStudies);
            pickerMode.IsEnabled = true;
            SetPickerMode(false);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            worldLevels = availableLevels = Array.Empty<LevelFile>();
            levelWorlds = Array.Empty<string>();
            pickerWorld.Text = pickerLevel.Text = pickerContents.Text = "";
            pickerSelect.IsEnabled = worldBack.IsEnabled = worldNext.IsEnabled = levelBack.IsEnabled = levelNext.IsEnabled = false;
            pickerStatus.Text = "Could not read level folders.";
            pickerMode.IsEnabled = false;
            InvalidateLevelPreview();
            Console.Error.WriteLine(failure.Message);
        }
    }

    private void SetPickerMode(bool pvp)
    {
        pickerPvP = pvp;
        pickerMode.Text = pvp ? "PvP" : "PvE";
        levelWorlds = availableLevels.Where(f => f.PvP == pvp).Select(f => f.World)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        levelWorldIndex = 0;
        if (levelWorlds.Length != 0)
        {
            MoveWorld(0);
            return;
        }

        worldLevels = Array.Empty<LevelFile>();
        pickerWorld.Text = pickerLevel.Text = pickerContents.Text = "";
        pickerStatus.Text = "No levels";
        InvalidateLevelPreview();
        pickerSelect.IsEnabled = worldBack.IsEnabled = worldNext.IsEnabled = levelBack.IsEnabled = levelNext.IsEnabled = false;
    }

    public void CancelLevelPicker()
    {
        levelChosen = null;
        soloPicker = false;
        loadoutStep = LoadoutStage.Empty;
    }

    private void BackFromLevelPicker()
    {
        if (soloPicker)
            ShowLoadoutStage(LoadoutStage.Weapon);
        else
            CancelLevelPicker();
    }

    private void MoveWorld(int delta)
    {
        if (levelWorlds.Length == 0)
            return;
        levelWorldIndex = Math.Clamp(levelWorldIndex + delta, 0, levelWorlds.Length - 1);
        string world = levelWorlds[levelWorldIndex];
        pickerWorld.Text = world;
        worldBack.IsEnabled = levelWorldIndex > 0;
        worldNext.IsEnabled = levelWorldIndex + 1 < levelWorlds.Length;
        worldLevels = availableLevels.Where(f => f.PvP == pickerPvP && f.World == world).ToArray();
        worldLevelIndex = 0;
        MoveLevel(0);
    }

    private void MoveLevel(int delta)
    {
        if (worldLevels.Length == 0)
            return;
        worldLevelIndex = Math.Clamp(worldLevelIndex + delta, 0, worldLevels.Length - 1);
        var level = worldLevels[worldLevelIndex];
        pickerLevel.Text = level.Name;
        levelBack.IsEnabled = worldLevelIndex > 0;
        levelNext.IsEnabled = worldLevelIndex + 1 < worldLevels.Length;
        pickerSelect.IsEnabled = level.Arena != null;
        pickerStatus.Text = level.Problem ?? "";
        var pieces = level.Arena == null ? Array.Empty<ArenaPiece>() : level.Arena.Pieces.ToArray();
        pickerContents.Text = string.Join("\n", pieces.GroupBy(piece => piece.Kind).OrderBy(group => group.Key)
            .Select(group => ArenaDefinition.IsEnemySpawn(group.Key)
                ? $"{BrushNames[(int)group.Key]} x{group.Count()}"
                : BrushNames[(int)group.Key]));
        if (level.Arena is { WavesEnabled: true, WaveCount: > 1 } arena)
            pickerContents.Text += $"\n{arena.WaveCount} waves";
        InvalidateLevelPreview();
    }

    private void ConfirmLevel()
    {
        var choose = levelChosen;
        if (choose == null || worldLevels.Length == 0 || worldLevels[worldLevelIndex].Arena == null)
            return;
        CancelLevelPicker();
        choose(worldLevels[worldLevelIndex]);
    }
}
