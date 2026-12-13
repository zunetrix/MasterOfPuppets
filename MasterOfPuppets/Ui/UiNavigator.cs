namespace MasterOfPuppets;

/// <summary>Opens and closes the plugin's windows for services that must not depend on the window classes.</summary>
internal interface IUiNavigator {
    void OpenMainWindow(bool focus = true);
    void CloseMainWindow();
    void ToggleMainWindow();
    void ToggleSettings();
    void TogglePage(string pageId);
    void OpenChangelog(bool focus = true);
    void CloseChangelog();
}

internal sealed class UiNavigator(WindowManager windows) : IUiNavigator {
    public void OpenMainWindow(bool focus = true) => windows.Open<MainWindow>(focus);
    public void CloseMainWindow() => windows.Close<MainWindow>();
    public void ToggleMainWindow() => windows.Toggle<MainWindow>();
    public void ToggleSettings() => windows.TogglePage(Pages.Settings);
    public void TogglePage(string pageId) => windows.TogglePage(pageId);
    public void OpenChangelog(bool focus = true) => windows.Open<ChangelogWindow>(focus);
    public void CloseChangelog() => windows.Close<ChangelogWindow>();
}
