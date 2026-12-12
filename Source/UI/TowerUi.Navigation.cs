using Gum.GueDeriving;
using Tower.App;
using Tower.Input;
using Tower.Presentation;

namespace Tower.UI;

internal sealed partial class TowerUi
{
    private void RegisterMenus(CoopLobby flow)
    {
        foreach (var page in new[] { replayBrowser, steamPanel, udp })
            WidenMenu(page);
        menus.Register(main, menuControls);
        menus.Register(tools, toolControls, () => flow.OpenSubmenu(MainSubmenu.None));
        menus.Register(settings, settingsControls, () => flow.OpenSubmenu(MainSubmenu.None));
        menus.Register(replayBrowser, browserControls, () => flow.OpenSubmenu(MainSubmenu.Tools));
        menus.Register(quit, quitControls, () => flow.OpenSubmenu(MainSubmenu.None));
        menus.Register(udp, udpControls, flow.ReturnToMenu, ownKeyboard: false);
        menus.Register(steamPanel, steamControls, flow.ReturnToMenu);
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
        arenaExit.Text = editorPlaytest ? "EDITOR" : "MENU";
        RefreshOnlineLoadout(flow);
        bool inSolo = flow.Session.InPractice && !LevelScreenActive;
        loadoutPage.Visible = ShowingLoadout;
        levelPicker.Visible = levelChosen != null && !ShowingLoadout;
        diagnosticsToggle.IsVisible = !LevelScreenActive;
        bool normal = !LevelScreenActive;
        main.Visible = normal && !inSolo && flow.MainMenu && flow.Submenu == MainSubmenu.None;
        tools.Visible = normal && flow.MainMenu && flow.Submenu == MainSubmenu.Tools;
        settings.Visible = normal && flow.MainMenu && flow.Submenu == MainSubmenu.Settings;
        quit.Visible = normal && flow.MainMenu && flow.Submenu == MainSubmenu.Quit;
        rail.Visible = main.Visible || tools.Visible || settings.Visible || quit.Visible;
        if (settings.Visible)
        {
            integerScaling.Text = Scaling == ArenaScaling.Integer ? "INTEGER / ACTIVE" : "INTEGER";
            aspectFitScaling.Text = Scaling == ArenaScaling.AspectFit ? "ASPECT FIT / ACTIVE" : "ASPECT FIT";
        }
        replayBrowser.Visible = normal && flow.MainMenu && flow.Submenu == MainSubmenu.Replays;
        if (replayBrowser.Visible)
            replayBrowserPanel.Refresh();
        steamPanel.Visible = normal && !inSolo && !flow.MainMenu && !flow.Session.Playing && flow.SteamMode;
        udp.Visible = normal && !inSolo && !flow.MainMenu && !flow.Session.Playing && !flow.SteamMode;
        RefreshOverlays(flow, normal, inSolo);
        var steam = steamPanel.Visible || showDiagnostics ? flow.ReadSteamLobby() : default;
        if (steamPanel.Visible)
            RefreshSteamLobby(flow, steam);
        if (udp.Visible)
            RefreshUdpLobby(flow);

        menus.Show(ActiveMenu());
        if (levelPicker.Visible && pickerFocus != null)
        {
            menus.Focus(pickerFocus);
            pickerFocus = null;
        }
        if (rail.Visible) UpdateRailFocus();
        RefreshHud(flow, inSolo, steam);
    }

    private ContainerRuntime ActiveMenu()
    {
        if (navigatingTools && TrainingDock)
            return movementLab.Visible ? movementLab : practice;
        if (levelPicker.Visible) return levelPicker;
        if (main.Visible) return main;
        if (tools.Visible) return tools;
        if (settings.Visible) return settings;
        if (quit.Visible) return quit;
        if (replayBrowser.Visible) return replayBrowser;
        if (steamPanel.Visible) return steamPanel;
        if (udp.Visible) return udp;
        return null;
    }

    // Direct UDP already uses Tab to cycle its editable fields.
    public bool HandleMenuKeyboard(HostInput input)
    {
        if (ToolNavigation(input)) return true;
        if (EditingLevel) return workbench.KeyboardInput(input);
        if (ShowingLoadout)
            return HandleLoadoutInput(input);
        if (levelPicker.Visible) return HandlePickerInput(input);
        return menus.Handle(input, audio);
    }

    public bool HandleMenuBack()
    {
        if (!LevelScreenActive && (trainingFlow.Session.InPlayground || trainingFlow.Session.Lab != null))
        {
            LeaveTraining();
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
