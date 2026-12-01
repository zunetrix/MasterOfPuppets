using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

using MasterOfPuppets.Debug;
using MasterOfPuppets.Util;
using MasterOfPuppets.Util.ImGuiExt;

namespace MasterOfPuppets;

public partial class MainWindow : ThemedWindow {
    private Plugin Plugin { get; }
    private WindowManager Windows { get; }

    private static readonly Version Version = typeof(MainWindow).Assembly.GetName().Version;

    private string _selectedSection = Pages.Commands;
    private readonly SidebarNav _nav = new("MainWindow", 200f);
    private readonly List<SidebarNav.Item> _navItems = new();

    // one page per MainMenuRegistry entry (same ids)
    private readonly WidgetManager _widgetManager;

    internal MainWindow(Plugin plugin, WindowManager windows) : base($"{Plugin.Name} {Version}###MopMainWindow") {
        Plugin = plugin;
        Windows = windows;

        Size = ImGuiHelpers.ScaledVector2(750, 500);
        SizeCondition = ImGuiCond.FirstUseEver;

        _widgetManager = new WidgetManager(nameof(MainWindow), windows);
        foreach (var def in MainMenuRegistry.AllItems) {
            var create = def.Create;
            _widgetManager.Add(def.Id, def.Label, def.Icon, () => create(plugin, windows), def.WindowSize);
        }
        windows.SetPageHandler(ShowPage);
        windows.SetPageWindowHandler(TogglePageWindow);

        UpdateWindowConfig();
    }

    public override void PreDraw() {
        Flags = ImGuiWindowFlags.None;
        if (!Plugin.Config.AllowMovement) Flags |= ImGuiWindowFlags.NoMove;
        if (!Plugin.Config.AllowResize) Flags |= ImGuiWindowFlags.NoResize;
        EnsureValidSelectedSection();
        base.PreDraw();
    }

    public override void OnClose() {
        _widgetManager.HideCurrent();
        base.OnClose();
    }

    public override void Draw() {
        DrawSidebar();
        DrawContent();
    }

    private void DrawContent() {
        using var content = ImRaii.Child("##MopHubContent", new Vector2(0, -1), false);
        if (!content) return;

        if (_widgetManager.Show(_selectedSection))
            _widgetManager.DrawCurrent();
    }

    /// <summary>
    /// <see cref="WindowManager.OpenPage"/> / <see cref="WindowManager.TogglePage"/>: a detached page (or one hidden from the
    /// menu) opens in its own window, any other selects it in this window.
    /// </summary>
    private bool ShowPage(string pageId, bool toggle) {
        var entry = _widgetManager.Find(pageId);
        if (entry == null)
            return false;

        var inMenu = Plugin.Config.MainMenuItems.Exists(i => i.Enabled && i.Id.Equals(pageId, StringComparison.OrdinalIgnoreCase));
        if (_widgetManager.IsDetached(entry) || !inMenu) {
            if (toggle && _widgetManager.IsWindowOpen(entry))
                _widgetManager.CloseWindow(entry);
            else
                _widgetManager.OpenWindow(entry);
            return true;
        }

        if (toggle && IsOpen && _selectedSection.Equals(pageId, StringComparison.OrdinalIgnoreCase)) {
            IsOpen = false;
            return true;
        }

        SelectSection(pageId);
        IsOpen = true;
        BringToFront();
        return true;
    }

    /// <summary><see cref="WindowManager.TogglePageWindow"/>: detaches the page (saved) and opens its window, or closes the window if open.</summary>
    private bool TogglePageWindow(string pageId) {
        var entry = _widgetManager.Find(pageId);
        if (entry == null)
            return false;

        if (!_widgetManager.IsDetached(entry))
            _widgetManager.Detach(entry);
        else if (_widgetManager.IsWindowOpen(entry))
            _widgetManager.CloseWindow(entry);
        else
            _widgetManager.OpenWindow(entry);
        return true;
    }

    private void EnsureValidSelectedSection() {
        var items = Plugin.Config.MainMenuItems;
        var currentItem = items.Find(i => i.Id.Equals(_selectedSection, StringComparison.OrdinalIgnoreCase));
        if (currentItem == null || !currentItem.Enabled) {
            var firstEnabled = items.Find(i => i.Enabled && MainMenuRegistry.TryGetDef(i.Id, out _));
            if (firstEnabled != null) {
                SelectSection(firstEnabled.Id);
            }
        }
    }

    internal void UpdateWindowConfig() {
        RespectCloseHotkey = Plugin.Config.AllowCloseWithEscape;

        TitleBarButtons.Clear();
        if (Plugin.Config.ShowSettingsButton) {
            TitleBarButtons.Add(new TitleBarButton() {
                AvailableClickthrough = false,
                Icon = FontAwesomeIcon.Cog,
                ShowTooltip = () => ImGuiUtil.ToolTip("Settings"),
                Click = _ => Windows.OpenPage(Pages.Settings)
            });

            TitleBarButtons.Add(new TitleBarButton() {
                AvailableClickthrough = false,
                Icon = FontAwesomeIcon.Heart,
                IconColor = Style.Colors.Red,
                ShowTooltip = () => ImGuiUtil.ToolTip("Discord"),
                Click = _ => WindowsApi.OpenUrl("https://discord.gg/BTsHyBzGsN")
            });

#if DEBUG
            TitleBarButtons.Add(new TitleBarButton() {
                AvailableClickthrough = false,
                Icon = FontAwesomeIcon.Bug,
                IconColor = Style.Colors.Green,
                ShowTooltip = () => ImGuiUtil.ToolTip("Debug"),
                Click = _ => Windows.Toggle<DebugWindow>()
            });
#endif
        }
    }
}
