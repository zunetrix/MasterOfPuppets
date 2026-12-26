using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

using MasterOfPuppets.Bars;

namespace MasterOfPuppets;

/// <summary>Bars page: the bars shared by every client, with their editor. A bar shows on the clients where its condition is true.</summary>
internal class BarsWidget : Widget {
    private readonly MopBars _bars;

    public BarsWidget(MopBars bars) {
        _bars = bars;
    }

    public override string? Subtitle => "Bars of buttons on screen. Every client has the same bars; a condition picks where each one shows.";

    public override void Draw() {
        DrawHiddenNotice();

        if (ImUi.IconButton(FontAwesomeIcon.Edit, "##OpenBarEditor", "Open the bar editor (right-click a button on a bar to edit it there)"))
            _bars.Editor.Open(_bars.Service.Store.Bars.Count > 0 ? _bars.Service.Store.Bars[0] : null);
        ImGui.SameLine();

        _bars.List.Draw();
    }

    /// <summary>The list does not know about /mop bars off: says here why a bar marked as shown is not on screen.</summary>
    private void DrawHiddenNotice() {
        var hidden = _bars.HiddenCount;
        if (_bars.AllVisible && hidden == 0)
            return;

        ImGui.AlignTextToFramePadding();
        ImUi.TextIcon(FontAwesomeIcon.ExclamationTriangle, ImUi.ToneColor(ImUiTone.Warning));
        ImGui.SameLine();
        ImGui.TextUnformatted(_bars.AllVisible
            ? $"{hidden} bar(s) hidden on this client by /mop bars off \"name\"."
            : "All bars are hidden on this client by /mop bars off.");
        ImGui.SameLine();
        if (ImGui.Button("Show all##showHiddenBars"))
            _bars.ShowAll();
    }
}
