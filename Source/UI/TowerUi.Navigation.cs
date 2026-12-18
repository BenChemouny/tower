using Gum.GueDeriving;
using Tower.App;
using Tower.Input;
using Tower.Presentation;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private void RegisterMenus(CoopLobby flow)
    {
        menus.Register(main, menuControls);
        menus.Register(tools, toolControls, () => flow.OpenSubmenu(MainSubmenu.None));
        menus.Register(settings, settingsControls, () => flow.OpenSubmenu(MainSubmenu.None));
        menus.Register(replayBrowser, browserControls, () => flow.OpenSubmenu(MainSubmenu.Tools));
        menus.Register(levelPicker, levelControls, BackFromPicker);
    }

    public void Refresh(CoopLobby flow)
    {
        if (editorPlaytest && !flow.Session.InPlayground)
        {
            editorPlaytest = false;
            workbench.Resume();
            InvalidateLevelPreview();
        }
        arenaExit.Text = editorPlaytest && !InTutorial ? "EDITOR" : "MENU";
        RefreshOnlineLoadout(flow);
        bool inSolo = flow.Session.InPractice && !LevelScreenActive;
        loadoutPage.Visible = ShowingLoadout;
        levelPicker.Visible = levelChosen != null && !ShowingLoadout;
        RefreshCrown(flow);
        RefreshResults(flow);
        bool normal = !LevelScreenActive;
        main.Visible = normal && !inSolo && flow.MainMenu && flow.Submenu == MainSubmenu.None;
        tools.Visible = normal && flow.MainMenu && flow.Submenu == MainSubmenu.Tools;
        settings.Visible = normal && flow.MainMenu && flow.Submenu == MainSubmenu.Settings;
        if (settings.Visible) scalingTick.Y = (Scaling == ArenaScaling.Integer ? integerScaling : aspectFitScaling).Y + 9;
        replayBrowser.Visible = normal && flow.MainMenu && flow.Submenu == MainSubmenu.Replays;
        if (replayBrowser.Visible)
            replayBrowserPanel.Refresh();
        bool lobby = normal && !inSolo && !flow.MainMenu && !flow.Session.Playing;
        var steam = (lobby && flow.SteamMode) || showDiagnostics ? flow.ReadSteamLobby() : default;
        online.Refresh(lobby, steam);
        rail.Visible = main.Visible || tools.Visible || settings.Visible || lobby;
        RefreshOverlays(flow, normal, inSolo);

        menus.Show(ActiveMenu());
        if (levelPicker.Visible && pickerFocus != null)
        {
            menus.Focus(pickerFocus);
            pickerFocus = null;
        }
        if (online.Active != null) online.Focus();
        else if (rail.Visible) UpdateRailFocus();
        RefreshHud(flow, inSolo, steam);
    }

    private ContainerRuntime ActiveMenu()
    {
        if (ShowingResults) return resultsPage;
        if (navigatingTools && TrainingDock)
            return movementLab.Visible ? movementLab : practice;
        if (levelPicker.Visible) return levelPicker;
        if (main.Visible) return main;
        if (tools.Visible) return tools;
        if (settings.Visible) return settings;
        if (replayBrowser.Visible) return replayBrowser;
        return online.Active;
    }

    public bool HandleMenuKeyboard(HostInput input)
    {
        if (ToolNavigation(input)) return true;
        if (EditingLevel) return workbench.KeyboardInput(input);
        if (ShowingLoadout)
            return HandleLoadoutInput(input);
        if (levelPicker.Visible) return HandlePickerInput(input);
        if (replayBrowser.Visible && replayBrowserPanel.Navigate(input)) return true;
        if (online.Handle(input)) return true;
        return menus.Handle(input, audio, shortcutX: ShowingResults ? replayRound : null);
    }

    public bool HandleMenuBack()
    {
        if (!LevelScreenActive && (trainingFlow.Session.InPlayground || trainingFlow.Session.Lab != null))
        {
            LeaveTraining();
            return true;
        }
        if (replayControls.Visible)
        {
            trainingFlow.ExitArena();
            return true;
        }
        if (ShowingLoadout)
        {
            audio.Play("ui-back", .24f);
            BackLoadout();
            return true;
        }
        return menus.Back(audio);
    }
}
