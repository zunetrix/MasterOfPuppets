using System;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

using MasterOfPuppets.Util.ImGuiExt;

namespace MasterOfPuppets;

/// <summary>
/// The own window of a detached page. Closing it only hides it (the page stays detached and reopens here);
/// the title bar "dock" button moves the page back to its host.
/// </summary>
internal sealed class DetachedWidgetWindow : ThemedWindow {
    public WidgetEntry Entry { get; }

    public DetachedWidgetWindow(string ownerId, WidgetEntry entry, Action<WidgetEntry> dock)
        : base($"{entry.Title}###MopPage_{ownerId}_{entry.Id}") {
        Entry = entry;

        Size = entry.WindowSize * ImGuiHelpers.GlobalScale;
        SizeCondition = ImGuiCond.FirstUseEver;

        TitleBarButtons.Add(new TitleBarButton {
            AvailableClickthrough = false,
            Icon = FontAwesomeIcon.SignInAlt,
            ShowTooltip = () => ImGuiUtil.ToolTip("Dock back to the main window"),
            Click = _ => dock(Entry),
        });
    }

    public override void Draw() {
        Entry.Instance.Show();
        Entry.Instance.DrawInternal();
    }

    public override void OnClose() {
        if (Entry.IsCreated)
            Entry.Instance.Hide();
        base.OnClose();
    }
}
