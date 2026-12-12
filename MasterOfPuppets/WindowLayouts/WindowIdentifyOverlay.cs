using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace MasterOfPuppets.WindowLayouts;

/// <summary>
/// "Identify windows": for a few seconds, a big label (the slot number) over this client's game window, with the
/// character name under it, so the player can tell the windows apart while arranging a layout.
/// </summary>
internal sealed class WindowIdentifyOverlay : IDisposable {
    private string _label = string.Empty;
    private string _detail = string.Empty;
    private long _untilMs;

    public WindowIdentifyOverlay() {
        DalamudApi.PluginInterface.UiBuilder.Draw += Draw;
    }

    public void Dispose() {
        DalamudApi.PluginInterface.UiBuilder.Draw -= Draw;
    }

    public void Show(string label, string detail, int durationMs) {
        _label = label;
        _detail = detail;
        _untilMs = Environment.TickCount64 + Math.Clamp(durationMs, 500, 10_000);
    }

    private void Draw() {
        if (Environment.TickCount64 > _untilMs || _label.Length == 0)
            return;

        var viewport = ImGui.GetMainViewport();
        var drawList = ImGui.GetForegroundDrawList(viewport);
        var font = ImGui.GetFont();
        // the default font, scaled: no extra font to load
        var size = MathF.Min(viewport.Size.Y * 0.35f, 260f * ImGuiHelpers.GlobalScale);
        var center = viewport.Pos + viewport.Size * 0.5f;

        var labelSize = ImGui.CalcTextSize(_label) * (size / ImGui.GetFontSize());
        var detailSize = ImGui.CalcTextSize(_detail) * 1.6f;
        var boxSize = new Vector2(MathF.Max(labelSize.X, detailSize.X) + size * 0.4f, labelSize.Y + detailSize.Y + size * 0.25f);
        var boxMin = center - boxSize * 0.5f;
        drawList.AddRectFilled(boxMin, boxMin + boxSize, 0xC0000000, 12f * ImGuiHelpers.GlobalScale);
        drawList.AddRect(boxMin, boxMin + boxSize, 0xFFFFFFFF, 12f * ImGuiHelpers.GlobalScale, ImDrawFlags.None, 2f);

        var labelPos = new Vector2(center.X - labelSize.X * 0.5f, boxMin.Y + size * 0.1f);
        drawList.AddText(font, size, labelPos, 0xFFFFFFFF, _label);
        if (_detail.Length > 0) {
            var detailPos = new Vector2(center.X - detailSize.X * 0.5f, labelPos.Y + labelSize.Y);
            drawList.AddText(font, ImGui.GetFontSize() * 1.6f, detailPos, 0xFFDDDDDD, _detail);
        }
    }
}
