using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace MasterOfPuppets;

/// <summary>
/// Auto Formation in its own window (<see cref="Formations.AutoFormationSettings.Detached"/>). The same widget as the
/// Formation page's tab; while detached the tab shows a notice instead.
/// </summary>
internal sealed class AutoFormationWindow : ThemedWindow {
    private readonly AutoFormationWidget _widget;

    public AutoFormationWindow(AutoFormationWidget widget) : base($"{Plugin.Name} - Auto Formation###MopAutoFormationWindow") {
        _widget = widget;
        Size = ImGuiHelpers.ScaledVector2(520, 720);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw() => _widget.Draw();

    // closing keeps it detached (as the pages): the tab offers to show it again or dock it back
    public override void OnClose() => _widget.OnHide();
}
