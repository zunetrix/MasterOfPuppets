using System;

using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Resources;

using Microsoft.Extensions.DependencyInjection;

namespace MasterOfPuppets;

internal class SettingsWidget : Widget {
    private readonly WidgetManager _widgetManager;
    // tab to select on the next draw (see Open)
    private static string? _pendingTab;

    /// <summary>Opens the Settings page on the given tab (e.g. <see cref="OverlaySettingsWidget.TabId"/>).</summary>
    public static void Open(WindowManager windows, string tabId) {
        _pendingTab = tabId;
        windows.OpenPage(Pages.Settings);
    }

    private readonly SidebarNav _nav = new("Settings", 150f) { MinWidth = 80f, MaxWidth = 250f, Searchable = false };

    // sidebar groups, in tab order
    private static string GroupOf(string tabId) => tabId switch {
        "Multibox" or OptimizationsSettingsWidget.TabId or "Broadcast" => "Multibox",
        "Macros" or "Commands" or "RemoteControl" => "Automation",
        _ => "General",
    };

    public SettingsWidget(IServiceProvider services) {

        // no WindowManager: the tabs are not detachable (the whole Settings page is, from the main window)
        _widgetManager = new WidgetManager(nameof(SettingsWidget));
        _widgetManager.Add("General", () => Language.SettingsGeneralTab, FontAwesomeIcon.Cog, () => ActivatorUtilities.CreateInstance<GeneralSettingsWidget>(services));
        _widgetManager.Add("Interface", "Interface", FontAwesomeIcon.Desktop, () => ActivatorUtilities.CreateInstance<InterfaceSettingsWidget>(services));
        _widgetManager.Add(OverlaySettingsWidget.TabId, "Overlays", FontAwesomeIcon.LayerGroup, () => ActivatorUtilities.CreateInstance<OverlaySettingsWidget>(services));
        _widgetManager.Add("Appearance", "Appearance", FontAwesomeIcon.PaintBrush, () => ActivatorUtilities.CreateInstance<AppearanceSettingsWidget>(services));
        _widgetManager.Add("Multibox", "Multibox", FontAwesomeIcon.Clone, () => ActivatorUtilities.CreateInstance<MultiboxSettingsWidget>(services));
        _widgetManager.Add(OptimizationsSettingsWidget.TabId, "Optimizations", FontAwesomeIcon.Leaf, () => ActivatorUtilities.CreateInstance<OptimizationsSettingsWidget>(services));
        _widgetManager.Add("Broadcast", "Broadcast", FontAwesomeIcon.BroadcastTower, () => ActivatorUtilities.CreateInstance<BroadcastSettingsWidget>(services));
        _widgetManager.Add("Macros", "Macros", FontAwesomeIcon.Scroll, () => ActivatorUtilities.CreateInstance<MacrosSettingsWidget>(services));
        _widgetManager.Add("Commands", "Commands", FontAwesomeIcon.Terminal, () => ActivatorUtilities.CreateInstance<CommandsSettingsWidget>(services));
        _widgetManager.Add("RemoteControl", "Remote Control", FontAwesomeIcon.Wifi, () => ActivatorUtilities.CreateInstance<RemoteControlSettingsWidget>(services));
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

        var items = _widgetManager.ToNavItems();
        for (var i = 0; i < items.Count; i++)
            items[i] = items[i] with { Group = GroupOf(items[i].Id) };

        var clicked = _nav.Draw(items, _widgetManager.CurrentId);
        if (clicked != null)
            _widgetManager.Show(clicked);

        using var content = ImRaii.Child("##SettingsContent");
        if (content)
            _widgetManager.DrawCurrent();
    }
}
