using System;

namespace MasterOfPuppets;

public partial class MainWindow : ThemedWindow {

    private void DrawSidebar() {
        _navItems.Clear();
        foreach (var cfg in Plugin.Config.MainMenuItems) {
            if (!cfg.Enabled) continue;
            if (!MainMenuRegistry.TryGetDef(cfg.Id, out var def)) continue;

            var entry = _widgetManager.Find(def.Id);
            _navItems.Add(entry != null
                ? _widgetManager.ToNavItem(entry) with { Label = def.Label }
                : new SidebarNav.Item(def.Id, def.Label, def.Icon));
        }

        var clicked = _nav.Draw(_navItems, _selectedSection);
        if (clicked == null || !MainMenuRegistry.TryGetDef(clicked, out var clickedDef))
            return;

        SelectSection(clickedDef.Id);

        // a detached page lives in its own window: clicking it shows that window
        var page = _widgetManager.Find(clickedDef.Id);
        if (page != null && _widgetManager.IsDetached(page))
            _widgetManager.OpenWindow(page);
    }

    private void SelectSection(string sectionId) {
        if (_selectedSection.Equals(sectionId, StringComparison.OrdinalIgnoreCase)) return;

        _selectedSection = sectionId;

        // switching to a section that is not a widget hides the current one (it reloads on show)
        if (!_widgetManager.Show(sectionId))
            _widgetManager.HideCurrent();
    }
}
