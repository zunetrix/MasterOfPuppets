using System;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Actions;
using MasterOfPuppets.Resources;
using MasterOfPuppets.Util.ImGuiExt;

namespace MasterOfPuppets;

public class ActionsBroadcastWindow : ThemedWindow {
    private Plugin Plugin { get; }

    private readonly WidgetManager _widgetManager;
    private readonly SidebarNav _nav = new("ActionsBroadcast", 200f);

    public ActionsBroadcastWindow(Plugin plugin, WindowManager windows) : base($"{Plugin.Name}###ActionsBroadcastWindow") {
        Plugin = plugin;

        Size = ImGuiHelpers.ScaledVector2(550, 450);
        SizeCondition = ImGuiCond.FirstUseEver;

        _widgetManager = new WidgetManager(nameof(ActionsBroadcastWindow), windows);
        _widgetManager.Add("Emotes", "Emotes", FontAwesomeIcon.SmileWink, () => new EmotesWidget(plugin.IpcProvider, plugin.Config));
        _widgetManager.Add("FashionAccessories", "Fashion Accessories", FontAwesomeIcon.Umbrella, () => new FashionAccessoriesWidget(plugin.IpcProvider, plugin.Config));
        _widgetManager.Add("Facewear", "Facewear", FontAwesomeIcon.Glasses, () => new FacewearWidget(plugin.IpcProvider, plugin.Config));
        _widgetManager.Add("Mounts", "Mounts", FontAwesomeIcon.Horse, () => new MountsWidget(plugin.IpcProvider, plugin.Config));
        _widgetManager.Add("Minions", "Minions", FontAwesomeIcon.Cat, () => new MinionsWidget(plugin.IpcProvider, plugin.Config));
        _widgetManager.Add("Items", "Items", FontAwesomeIcon.ShoppingBag, () => new ItemsWidget(plugin.IpcProvider, plugin.Config));
    }

    public override void OnClose() {
        _widgetManager.HideCurrent();
        base.OnClose();
    }

    public override void Draw() {
        DrawHeader();

        if (Plugin.Config.ShowPanelActionsBroadcast) {
            var clicked = _nav.Draw(_widgetManager.ToNavItems(), _widgetManager.CurrentId);
            if (clicked != null)
                _widgetManager.Show(clicked);
        }

        using var content = ImRaii.Child("##ActionsBroadcastContent", default, false, ImGuiWindowFlags.HorizontalScrollbar);
        if (content)
            _widgetManager.DrawCurrent();
    }

    private void DrawHeader() {
        ImGui.Spacing();

        if (ImGuiUtil.IconButton(FontAwesomeIcon.Bars, $"##ToggleActionsBroadcastPanelBtn", Language.TogglePanelBtn)) {
            Plugin.Config.ShowPanelActionsBroadcast = !Plugin.Config.ShowPanelActionsBroadcast;
            Plugin.IpcProvider.SyncConfiguration();
        }

        ImGui.SameLine();
        ImGui.Text("Icon Size:");

        ImGui.SameLine();
        int actionsIconSize = (int)Plugin.Config.ActionIconSize;
        ImGui.SetNextItemWidth(100);
        if (ImGui.DragInt("##ActionIconSizeDrag", ref actionsIconSize, 1, 20, 150)) {
            actionsIconSize = Math.Clamp(actionsIconSize, 20, 150);
            Plugin.Config.ActionIconSize = actionsIconSize;
            Plugin.IpcProvider.SyncConfiguration();
        }
        ImGuiUtil.ToolTip("Drag or double-click to type");

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
    }
}
