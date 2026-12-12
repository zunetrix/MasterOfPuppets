using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.WindowLayouts;

namespace MasterOfPuppets;

/// <summary>Slot generator: a pattern on a monitor, for the online clients, a group or a number of windows, with a preview.</summary>
internal partial class WindowLayoutWidget {
    private const string GenerateModalId = "Generate Layout##wlgenmodal";
    private static readonly string[] PatternLabels = ["Grid (tiled)", "Cascade (stacked)", "Title bars (one main window)"];
    private static readonly string[] CountSourceLabels = ["Online clients", "A group", "A number of windows"];

    private readonly WindowLayoutGenSpec _gen = new();
    private int _genMonitor;
    private int _genCountSource;
    private int _genCount = 8;
    private string _genGroup = string.Empty;
    private bool _genNewLayout;

    /// <summary>The characters the generated slots are for, in order (empty slots when generating a number of windows).</summary>
    private List<ulong> GenerateCids() => _genCountSource switch {
        0 => _ipcProvider.GetOnlinePeers().Select(p => p.ContentId).ToList(),
        1 => _config.CidsGroups.FirstOrDefault(g => g.Name == _genGroup)?.Cids.ToList() ?? [],
        _ => [],
    };

    private int GenerateCount(List<ulong> cids) => _genCountSource == 2 ? Math.Clamp(_genCount, 1, 32) : cids.Count;

    private void DrawGenerateModal() {
        using var modal = ImRaii.PopupModal(GenerateModalId, ImGuiWindowFlags.AlwaysAutoResize);
        if (!modal) return;

        var labelWidth = 130f * Scale;
        var controlsWidth = 420f * Scale;
        var previewSize = new Vector2(260f, 170f) * Scale;
        _genMonitor = Math.Clamp(_genMonitor, 0, _monitors.Count - 1);
        var cids = GenerateCids();
        var count = GenerateCount(cids);

        using (ImRaii.Child("##wlgencontrols", new Vector2(controlsWidth, 330f * Scale))) {
            var pattern = (int)_gen.Pattern;
            ShapeControls.Row("Pattern", labelWidth);
            if (ImGui.Combo("##wlgenpattern", ref pattern, PatternLabels, PatternLabels.Length))
                _gen.Pattern = (WindowLayoutPattern)pattern;
            ImUi.HelpMarker("Grid: windows side by side. Cascade: same size, each one offset. Title bars: one main window, the others thin bars below it (to switch to them quickly).");

            if (_monitors.Count > 1) {
                var monitorLabels = _monitors.Select((m, n) => $"Monitor {n + 1}{(m.Primary ? " (primary)" : string.Empty)}  {m.Area.Width}x{m.Area.Height}").ToArray();
                ShapeControls.Row("Monitor", labelWidth);
                ImGui.Combo("##wlgenmonitor", ref _genMonitor, monitorLabels, monitorLabels.Length);
                ImUi.HelpMarker("The monitor the windows go on (its work area, without the taskbar).");
            }

            ShapeControls.Row("Windows", labelWidth);
            ImGui.Combo("##wlgencountsrc", ref _genCountSource, CountSourceLabels, CountSourceLabels.Length);
            ImUi.HelpMarker("Online clients: one slot per running client, each assigned to its character. A group: one slot per character of the group, in order. A number: empty slots.");
            if (_genCountSource == 1) {
                ShapeControls.Row("Group", labelWidth);
                ImUi.SearchCombo("##wlgengroup", _config.CidsGroups.Select(g => g.Name).ToList(), ref _genGroup, "Choose a group");
                ImUi.HelpMarker("Slot 1 gets the group's first character, and so on.");
            } else if (_genCountSource == 2) {
                ShapeControls.SliderI(new ShapeLayout(labelWidth, "wlgen"), "Count", "How many slots.", ref _genCount, 1, 32, 8);
            }

            var layout = new ShapeLayout(labelWidth, "wlgen");
            var margin = _gen.Margin;
            if (ShapeControls.SliderI(layout, "Margin", "Empty border around the windows, in pixels.", ref margin, 0, 200, 0, "%d px"))
                _gen.Margin = margin;

            switch (_gen.Pattern) {
                case WindowLayoutPattern.Grid: {
                    var columns = _gen.Columns;
                    if (ShapeControls.SliderI(layout, "Columns", "0: automatic (about square).", ref columns, 0, 8, 0, columns == 0 ? "Auto" : "%d"))
                        _gen.Columns = columns;
                    var gap = _gen.Gap;
                    if (ShapeControls.SliderI(layout, "Gap", "Space between the windows, in pixels.", ref gap, 0, 100, 0, "%d px"))
                        _gen.Gap = gap;
                    var keepAspect = _gen.KeepAspect;
                    ShapeControls.Indent(labelWidth);
                    if (ImGui.Checkbox("Keep 16:9##wlgenaspect", ref keepAspect))
                        _gen.KeepAspect = keepAspect;
                    break;
                }
                case WindowLayoutPattern.Cascade:
                    SizeRow("Window size", labelWidth, "cascade", () => _gen.CascadeWidth, v => _gen.CascadeWidth = v, () => _gen.CascadeHeight, v => _gen.CascadeHeight = v);
                    SizeRow("Offset", labelWidth, "cascadeoff", () => _gen.CascadeOffsetX, v => _gen.CascadeOffsetX = v, () => _gen.CascadeOffsetY, v => _gen.CascadeOffsetY = v);
                    break;
                case WindowLayoutPattern.Titlebar:
                    SizeRow("Main window", labelWidth, "main", () => _gen.MainWidth, v => _gen.MainWidth = v, () => _gen.MainHeight, v => _gen.MainHeight = v);
                    SizeRow("Title bars", labelWidth, "bars", () => _gen.BarWidth, v => _gen.BarWidth = v, () => _gen.BarHeight, v => _gen.BarHeight = v);
                    break;
            }

            ShapeControls.Indent(labelWidth);
            using (ImRaii.Disabled(SelectedLayout == null)) {
                var newLayout = _genNewLayout || SelectedLayout == null;
                if (ImGui.Checkbox("Into a new layout##wlgennew", ref newLayout))
                    _genNewLayout = newLayout;
            }
            if (SelectedLayout != null && !_genNewLayout) {
                ShapeControls.Indent(labelWidth);
                ImUi.TextMuted($"Replaces the {SelectedLayout.Slots.Count} slot(s) of \"{SelectedLayout.Name}\"");
            }
        }

        ImGui.SameLine();
        var rects = WindowLayoutGenerator.Generate(_gen, _monitors[_genMonitor].Work, count);
        DrawGeneratePreview(_monitors[_genMonitor], rects, previewSize);

        ImGui.Separator();
        using (ImRaii.Disabled(count == 0)) {
            if (ImUi.ButtonStyled($"Generate {count} slot(s)##wlgenapply", ImUiTone.Primary, new Vector2(160 * Scale, 0))) {
                ApplyGenerate(rects, cids);
                ImGui.CloseCurrentPopup();
            }
        }
        if (count == 0)
            ImUi.ToolTip(_genCountSource == 0 ? "No client online" : "The group is empty");
        ImGui.SameLine();
        if (ImGui.Button("Cancel##wlgencancel", new Vector2(100 * Scale, 0)))
            ImGui.CloseCurrentPopup();
    }

    private static void SizeRow(string label, float labelWidth, string id, Func<int> getW, Action<int> setW, Func<int> getH, Action<int> setH) {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        ImGui.SameLine(labelWidth);
        var half = (ImGui.GetContentRegionAvail().X - ShapeControls.HelpWidth - ImGui.GetStyle().ItemSpacing.X) / 2f;
        var w = getW();
        ImGui.SetNextItemWidth(half);
        if (ImGui.InputInt($"##wlgen{id}w", ref w, 10, 100)) setW(Math.Max(1, w));
        ImGui.SameLine();
        var h = getH();
        ImGui.SetNextItemWidth(half);
        if (ImGui.InputInt($"##wlgen{id}h", ref h, 10, 100)) setH(Math.Max(1, h));
        ImUi.HelpMarker("Width and height (or X and Y offset), in pixels.");
    }

    private void DrawGeneratePreview(ScreenMonitor monitor, List<ScreenRect> rects, Vector2 size) {
        var area = monitor.Area;
        var scale = MathF.Min(size.X / area.Width, size.Y / area.Height);
        var canvas = new Vector2(area.Width, area.Height) * scale;
        var origin = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(origin, origin + canvas, 0xFF141414);
        dl.AddRect(origin, origin + canvas, 0xFF666666);
        Vector2 P(int x, int y) => origin + new Vector2(x - area.X, y - area.Y) * scale;
        for (var i = 0; i < rects.Count; i++) {
            var color = SlotColors[i % SlotColors.Length];
            var min = P(rects[i].X, rects[i].Y);
            var max = P(rects[i].Right, rects[i].Bottom);
            dl.AddRectFilled(min, max, (color & 0x00FFFFFF) | 0x88000000);
            dl.AddRect(min, max, color);
            if (max.Y - min.Y > ImGui.GetTextLineHeight())
                dl.AddText(min + new Vector2(3, 1), 0xFFFFFFFF, $"{i + 1}");
        }
    }

    private void ApplyGenerate(List<ScreenRect> rects, List<ulong> cids) {
        var layout = _genNewLayout ? null : SelectedLayout;
        if (layout == null) {
            var name = MakeUniqueName(_gen.Pattern switch {
                WindowLayoutPattern.Grid => "Tiled",
                WindowLayoutPattern.Cascade => "Stacked",
                _ => "Titlebar",
            });
            _config.WindowLayouts.Add(new WindowLayout { Name = name });
            SelectLayout(_config.WindowLayouts.Count - 1);
            layout = SelectedLayout!;
        }

        layout.Slots.Clear();
        for (var i = 0; i < rects.Count; i++) {
            var slot = new WindowLayoutSlot();
            WindowLayoutTransforms.SetRect(slot, rects[i]);
            if (i < cids.Count && cids[i] != 0)
                slot.Cids.Add(cids[i]);
            layout.Slots.Add(slot);
        }
        _selSlot = -1;
        _configSync.Save();
    }
}
