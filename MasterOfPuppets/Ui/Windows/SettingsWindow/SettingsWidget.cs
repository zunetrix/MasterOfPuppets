using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

public class SettingsWidget : Widget {
    private readonly WidgetManager _widgetManager;
    // tab to select on the next draw (see Open)
    private static string? _pendingTab;

    /// <summary>Opens the Settings page on the given tab (e.g. <see cref="OverlaySettingsWidget.TabId"/>).</summary>
    public static void Open(WindowManager windows, string tabId) {
        _pendingTab = tabId;
        windows.OpenPage(Pages.Settings);
    }

    private readonly SidebarNav _nav = new("Settings", 150f) { MinWidth = 80f, MaxWidth = 250f, Searchable = false };

    internal SettingsWidget(Plugin plugin) {

        // no WindowManager: the tabs are not detachable (the whole Settings page is, from the main window)
        _widgetManager = new WidgetManager(nameof(SettingsWidget));
        _widgetManager.Add("General", () => Language.SettingsGeneralTab, FontAwesomeIcon.Cog, () => new GeneralSettingsWidget(plugin));
        _widgetManager.Add("Interface", "Interface", FontAwesomeIcon.Desktop, () => new InterfaceSettingsWidget(plugin));
        _widgetManager.Add(OverlaySettingsWidget.TabId, "Overlays", FontAwesomeIcon.LayerGroup, () => new OverlaySettingsWidget(plugin));
        _widgetManager.Add("Appearance", "Appearance", FontAwesomeIcon.PaintBrush, () => new AppearanceSettingsWidget(plugin));
        _widgetManager.Add("Multibox", "Multibox", FontAwesomeIcon.Clone, () => new MultiboxSettingsWidget(plugin));
        _widgetManager.Add("Broadcast", "Broadcast", FontAwesomeIcon.BroadcastTower, () => new BroadcastSettingsWidget(plugin));
        _widgetManager.Add("Macros", "Macros", FontAwesomeIcon.Scroll, () => new MacrosSettingsWidget(plugin));
        _widgetManager.Add("Commands", "Commands", FontAwesomeIcon.Terminal, () => new CommandsSettingsWidget(plugin));
        _widgetManager.Add("RemoteControl", "Remote Control", FontAwesomeIcon.Wifi, () => new RemoteControlSettingsWidget(plugin));
    }

    public override void OnHide() {
        _widgetManager.HideCurrent();
        base.OnHide();
    }

    public override void Draw() {
        if (_pendingTab != null) {
            _widgetManager.Show(_pendingTab);
            _pendingTab = null;
        }

        var clicked = _nav.Draw(_widgetManager.ToNavItems(), _widgetManager.CurrentId);
        if (clicked != null)
            _widgetManager.Show(clicked);

        using var content = ImRaii.Child("##SettingsContent");
        if (content)
            _widgetManager.DrawCurrent();
    }
}
