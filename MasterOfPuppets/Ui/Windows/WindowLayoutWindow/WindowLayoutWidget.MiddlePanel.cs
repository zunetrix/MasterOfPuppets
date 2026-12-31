using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.WindowLayouts;

namespace MasterOfPuppets;

internal partial class WindowLayoutWidget {
    private static readonly uint[] SlotColors = [
        0xFF4CAF83, 0xFF4C83AF, 0xFFAF834C, 0xFFAF4C83,
        0xFF83AF4C, 0xFF4C4CAF, 0xFFAF4C4C, 0xFF4CAFAF,
    ];

    /// <summary>Snap distance on the canvas, in canvas pixels.</summary>
    private const float SnapCanvasPixels = 10f;

    private void DrawMiddlePanel() {
        var layout = SelectedLayout;
        DrawToolbar(layout);
        ImGui.Separator();

        if (layout == null) {
            ImUi.TextMuted("Select or create a layout on the left");
            return;
        }

        _selectedMonitorTab = Math.Clamp(_selectedMonitorTab, 0, _monitors.Count - 1);
        if (_monitors.Count > 1) {
            using var bar = ImRaii.TabBar("##wlmonitortabs");
            if (!bar) return;
            for (var m = 0; m < _monitors.Count; m++) {
                var area = _monitors[m].Area;
                var label = _monitors[m].Primary
                    ? $"Monitor {m + 1} (Primary)  {area.Width}x{area.Height}##wlmontab{m}"
                    : $"Monitor {m + 1}  {area.Width}x{area.Height}##wlmontab{m}";
                using var tab = ImRaii.TabItem(label);
                if (!tab) continue;
                _selectedMonitorTab = m;
                DrawMonitorCanvas(layout, _monitors[m]);
            }
        } else {
            DrawMonitorCanvas(layout, _monitors[0]);
        }
    }

    private void DrawToolbar(WindowLayout? layout) {
        using (ImRaii.Disabled(layout == null)) {
            if (ImUi.IconButtonStyled(FontAwesomeIcon.Plus, ImUiTone.Primary, "##wladdslot", "Add slot") && layout != null) {
                var work = _monitors[Math.Clamp(_selectedMonitorTab, 0, _monitors.Count - 1)].Work;
                layout.Slots.Add(new WindowLayoutSlot { X = work.X, Y = work.Y, Width = Math.Min(960, work.Width), Height = Math.Min(540, work.Height) });
                _selSlot = layout.Slots.Count - 1;
                _configSync.Save();
            }
        }

        ImGui.SameLine();
        using (ImRaii.PushColor(ImGuiCol.Button, new Vector4(0.6f, 0.4f, 0f, 1f), _captureInProgress)) {
            if (ImUi.IconButton(FontAwesomeIcon.Camera, "##wlcapture", _captureInProgress
                    ? $"Capturing... ({CaptureTimeoutSeconds - _captureElapsed:F1}s)"
                    : "Capture from the screen: asks every client where its window is") && !_captureInProgress)
                ImGui.OpenPopup("##wlcapturemenu");
        }
        using (var popup = ImUi.Popup("##wlcapturemenu")) {
            if (popup) {
                if (ImGui.MenuItem("Update this layout's slots", string.Empty, false, layout != null))
                    BeginCapture(CaptureMode.Update);
                ImUi.ToolTip("Each window updates the slot of its character; characters without a slot get a new one.\nWhen several running characters share a slot (a group), one keeps it, your party first, and the others get a new one");
                if (ImGui.MenuItem("Into a new layout"))
                    BeginCapture(CaptureMode.NewLayout);
                if (ImGui.MenuItem("Selected slot only", string.Empty, false, SelectedSlot != null))
                    BeginCapture(CaptureMode.SelectedSlot);
            }
        }

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.ThLarge, "##wlgenerate", "Generate slots: grid, cascade or title bars"))
            ImGui.OpenPopup(GenerateModalId);
        DrawGenerateModal();

        ImGui.SameLine();
        using (ImRaii.Disabled(_ipcProvider.IsDiscoveringInstances)) {
            if (ImUi.IconButton(FontAwesomeIcon.Magic, "##wlapplynow", "Arrange every running client now, without a saved layout"))
                ImGui.OpenPopup("##wlapplynowmenu");
        }
        using (var popup = ImUi.Popup("##wlapplynowmenu")) {
            if (popup) {
                ImUi.TextMuted("Arrange every running client now");
                if (ImGui.MenuItem("Tiled"))
                    _ipcProvider.ApplyAutoTiledLayout(AutoTileMode.Grid);
                if (ImGui.MenuItem("Tiled 16:9"))
                    _ipcProvider.ApplyAutoTiledLayout(AutoTileMode.Grid16x9);
                if (ImGui.MenuItem("Tiled, 4 columns"))
                    _ipcProvider.ApplyAutoTiledLayout(AutoTileMode.FourColumns);
            }
        }

        ImGui.SameLine();
        using (ImRaii.Disabled(layout == null)) {
            if (ImUi.IconButton(FontAwesomeIcon.Eye, "##wlidentify", "Identify windows: shows the slot number over every client's window for 3 seconds") && layout != null)
                Identify(layout);

            ImGui.SameLine();
            using (ImRaii.Disabled(_history.UndoCount == 0)) {
                if (ImUi.IconButton(FontAwesomeIcon.Undo, "##wlundo", $"Undo (Ctrl+Z) {_history.UndoCount}"))
                    Undo();
            }
            ImGui.SameLine();
            using (ImRaii.Disabled(_history.RedoCount == 0)) {
                if (ImUi.IconButton(FontAwesomeIcon.Redo, "##wlredo", $"Redo (Ctrl+Y / Ctrl+Shift+Z) {_history.RedoCount}"))
                    Redo();
            }
        }

        ImGui.SameLine();
        ImGui.Checkbox("Current##wlshowcurrent", ref _showCurrentPositions);
        ImUi.ToolTip(_lastCapture.Count == 0
            ? "Outline where each window is now (after a capture)"
            : $"Outline where each window was at the last capture ({_lastCapture.Count})");

        ImGui.SameLine();
        ImUi.HelpMarker("""
            Drag a slot to move it, its corner to resize it. Edges snap to the monitor and the other slots (hold Shift to place freely).
            Arrow keys move the selected slot 1 px (Shift: 10 px). Right click a slot for more.
            Ctrl+Z / Ctrl+Y: undo / redo.
            """);
    }

    private void DrawMonitorCanvas(WindowLayout layout, ScreenMonitor monitor) {
        var area = monitor.Area;
        var work = monitor.Work.Width > 0 && monitor.Work.Height > 0 ? monitor.Work : area;
        var screenW = area.Width > 0 ? area.Width : 1920;
        var screenH = area.Height > 0 ? area.Height : 1080;

        var avail = ImGui.GetContentRegionAvail();
        var aspect = (float)screenW / screenH;
        var canvasW = avail.X;
        var canvasH = canvasW / aspect;
        if (canvasH > avail.Y - 2) {
            canvasH = avail.Y - 2;
            canvasW = canvasH * aspect;
        }
        var scaleX = canvasW / screenW;
        var scaleY = canvasH / screenH;

        var canvasPos = ImGui.GetCursorScreenPos();
        var drawList = ImGui.GetWindowDrawList();
        Vector2 ToCanvas(int x, int y) => canvasPos + new Vector2((x - area.X) * scaleX, (y - area.Y) * scaleY);

        drawList.AddRectFilled(canvasPos, canvasPos + new Vector2(canvasW, canvasH), 0xFF141414);
        drawList.AddRect(canvasPos, canvasPos + new Vector2(canvasW, canvasH), 0xFF666666);
        // work area (without the taskbar)
        if (!work.SameAs(area))
            drawList.AddRect(ToCanvas(work.X, work.Y), ToCanvas(work.Right, work.Bottom), 0x40FFFFFF);
        drawList.AddText(canvasPos + new Vector2(4, 2), 0xFF808080, $"{screenW}x{screenH}");

        drawList.PushClipRect(canvasPos, canvasPos + new Vector2(canvasW, canvasH), true);
        ImGui.Dummy(new Vector2(canvasW, canvasH));
        if (ImGui.IsWindowHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Left) && !ImGui.IsAnyItemHovered())
            _selSlot = -1;

        if (_showCurrentPositions)
            DrawCurrentPositions(drawList, ToCanvas);

        var snapThreshold = Math.Max(1, (int)(SnapCanvasPixels / scaleX));
        var snap = !ImGui.GetIO().KeyShift;

        for (var i = 0; i < layout.Slots.Count; i++) {
            var slot = layout.Slots[i];
            if (!Intersects(slot, area)) continue;

            var color = SlotColors[i % SlotColors.Length];
            var selected = i == _selSlot;
            var slotMin = ToCanvas(slot.X, slot.Y);
            var slotMax = ToCanvas(slot.X + slot.Width, slot.Y + slot.Height);
            var sw = slotMax.X - slotMin.X;
            var sh = slotMax.Y - slotMin.Y;

            drawList.AddRectFilled(slotMin, slotMax, selected ? color : (color & 0x00FFFFFF) | 0x88000000);
            var border = selected ? 0xFFFFFFFF : color;
            drawList.AddRect(slotMin, slotMax, border, 0, ImDrawFlags.None, selected ? 2f : 1f);

            // number, who, and whether the client is running
            var lineHeight = ImGui.GetTextLineHeight();
            if (sw > 24 && sh > lineHeight) {
                var online = SlotOnline(slot);
                var dot = slotMin + new Vector2(8, 3 + lineHeight * 0.5f);
                drawList.AddCircleFilled(dot, 3.5f, online ? 0xFF50D050 : 0xFF707070);
                drawList.AddText(slotMin + new Vector2(15, 3), 0xFFFFFFFF, $"{i + 1}");
                if (sh > lineHeight * 2.2f)
                    drawList.AddText(slotMin + new Vector2(6, 3 + lineHeight), 0xFFE0E0E0, SlotWho(slot));
            }

            var handleSize = new Vector2(8f * Scale);
            var handleMin = slotMax - handleSize;
            drawList.AddRectFilled(handleMin, slotMax, border);

            // move
            ImGui.SetCursorScreenPos(slotMin);
            using (ImRaii.PushId(i * 2)) {
                ImGui.InvisibleButton("##wlslot", new Vector2(MathF.Max(sw - handleSize.X, 1), MathF.Max(sh, 1)));
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip($"{SlotLabel(layout, i)}\n{slot.X}, {slot.Y}{(SlotOnline(slot) ? string.Empty : "\nclient not running")}");
                if (ImGui.IsItemActivated()) {
                    _selSlot = i;
                    _dragStartX = slot.X;
                    _dragStartY = slot.Y;
                }
                if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
                    _selSlot = i;

                if (selected && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) {
                    var delta = ImGui.GetMouseDragDelta(ImGuiMouseButton.Left, 0f);
                    var x = _dragStartX + (int)(delta.X / scaleX);
                    var y = _dragStartY + (int)(delta.Y / scaleY);
                    if (snap) {
                        x = WindowLayoutTransforms.SnapSpan(x, slot.Width, EdgesX(layout, i, work), snapThreshold);
                        y = WindowLayoutTransforms.SnapSpan(y, slot.Height, EdgesY(layout, i, work), snapThreshold);
                    }
                    slot.X = Math.Clamp(x, work.X, Math.Max(work.X, work.Right - slot.Width));
                    slot.Y = Math.Clamp(y, work.Y, Math.Max(work.Y, work.Bottom - slot.Height));
                }
                if (ImGui.IsItemDeactivated())
                    _configSync.Save();

                using (var menu = ImUi.ContextMenu($"##wlslotmenu{i}")) {
                    if (menu) DrawSlotMenu(layout, i, work);
                }
            }

            // resize
            ImGui.SetCursorScreenPos(handleMin);
            using (ImRaii.PushId(i * 2 + 1)) {
                ImGui.InvisibleButton("##wlresize", handleSize);
                if (ImGui.IsItemHovered()) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
                if (ImGui.IsItemActivated()) {
                    _selSlot = i;
                    _dragStartW = slot.Width;
                    _dragStartH = slot.Height;
                }
                if (selected && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) {
                    var delta = ImGui.GetMouseDragDelta(ImGuiMouseButton.Left, 0f);
                    var right = slot.X + _dragStartW + (int)(delta.X / scaleX);
                    var bottom = slot.Y + _dragStartH + (int)(delta.Y / scaleY);
                    if (snap) {
                        right = WindowLayoutTransforms.SnapEdge(right, EdgesX(layout, i, work), snapThreshold);
                        bottom = WindowLayoutTransforms.SnapEdge(bottom, EdgesY(layout, i, work), snapThreshold);
                    }
                    slot.Width = Math.Clamp(right - slot.X, WindowLayoutGenerator.MinWidth, Math.Max(WindowLayoutGenerator.MinWidth, work.Right - slot.X));
                    slot.Height = Math.Clamp(bottom - slot.Y, 8, Math.Max(8, work.Bottom - slot.Y));
                }
                if (ImGui.IsItemDeactivated())
                    _configSync.Save();
            }
        }

        drawList.PopClipRect();
        HandleNudge(layout);
    }

    /// <summary>Dashed outline where each character's window was at the last capture.</summary>
    private void DrawCurrentPositions(ImDrawListPtr drawList, Func<int, int, Vector2> toCanvas) {
        foreach (var (cid, rect) in _lastCapture) {
            var min = toCanvas(rect.X, rect.Y);
            var max = toCanvas(rect.Right, rect.Bottom);
            DashedRect(drawList, min, max, 0xB0FFFFFF);
            drawList.AddText(new Vector2(min.X + 4, max.Y - ImGui.GetTextLineHeight() - 2), 0xB0FFFFFF, CharacterName(cid));
        }
    }

    private static void DashedRect(ImDrawListPtr drawList, Vector2 min, Vector2 max, uint color) {
        void Dashed(Vector2 a, Vector2 b) {
            var length = Vector2.Distance(a, b);
            if (length < 1) return;
            var dir = (b - a) / length;
            for (var t = 0f; t < length; t += 9f)
                drawList.AddLine(a + dir * t, a + dir * MathF.Min(t + 5f, length), color, 1.2f);
        }
        Dashed(min, new Vector2(max.X, min.Y));
        Dashed(new Vector2(max.X, min.Y), max);
        Dashed(max, new Vector2(min.X, max.Y));
        Dashed(new Vector2(min.X, max.Y), min);
    }

    private static bool Intersects(WindowLayoutSlot slot, ScreenRect area) =>
        slot.X < area.Right && slot.X + slot.Width > area.X && slot.Y < area.Bottom && slot.Y + slot.Height > area.Y;

    private static IEnumerable<int> EdgesX(WindowLayout layout, int except, ScreenRect work) {
        yield return work.X;
        yield return work.Right;
        yield return work.X + work.Width / 2;
        for (var j = 0; j < layout.Slots.Count; j++) {
            if (j == except) continue;
            yield return layout.Slots[j].X;
            yield return layout.Slots[j].X + layout.Slots[j].Width;
        }
    }

    private static IEnumerable<int> EdgesY(WindowLayout layout, int except, ScreenRect work) {
        yield return work.Y;
        yield return work.Bottom;
        yield return work.Y + work.Height / 2;
        for (var j = 0; j < layout.Slots.Count; j++) {
            if (j == except) continue;
            yield return layout.Slots[j].Y;
            yield return layout.Slots[j].Y + layout.Slots[j].Height;
        }
    }

    /// <summary>Arrow keys move the selected slot (1 px, Shift: 10 px) while the editor has focus.</summary>
    private void HandleNudge(WindowLayout layout) {
        if (SelectedSlot is not { } slot || ImGui.GetIO().WantTextInput || ImGui.IsAnyItemActive()
            || !ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows))
            return;
        var step = ImGui.GetIO().KeyShift ? 10 : 1;
        int dx = 0, dy = 0;
        if (ImGui.IsKeyPressed(ImGuiKey.LeftArrow)) dx -= step;
        if (ImGui.IsKeyPressed(ImGuiKey.RightArrow)) dx += step;
        if (ImGui.IsKeyPressed(ImGuiKey.UpArrow)) dy -= step;
        if (ImGui.IsKeyPressed(ImGuiKey.DownArrow)) dy += step;
        if (dx == 0 && dy == 0) return;
        slot.X += dx;
        slot.Y += dy;
        _configSync.Save();
    }

    private void DrawSlotMenu(WindowLayout layout, int index, ScreenRect work) {
        var slot = layout.Slots[index];
        ImUi.TextMuted(SlotLabel(layout, index));
        ImGui.Separator();

        void Place(int x, int y, int w, int h) {
            WindowLayoutTransforms.SetRect(slot, new ScreenRect(x, y, w, h));
            _configSync.Save();
        }
        int halfW = work.Width / 2, halfH = work.Height / 2;
        if (ImGui.MenuItem("Fill the monitor")) Place(work.X, work.Y, work.Width, work.Height);
        if (ImGui.MenuItem("Left half")) Place(work.X, work.Y, halfW, work.Height);
        if (ImGui.MenuItem("Right half")) Place(work.X + halfW, work.Y, work.Width - halfW, work.Height);
        if (ImGui.MenuItem("Top half")) Place(work.X, work.Y, work.Width, halfH);
        if (ImGui.MenuItem("Bottom half")) Place(work.X, work.Y + halfH, work.Width, work.Height - halfH);
        ImGui.Separator();
        if (ImGui.MenuItem("Duplicate")) {
            var copy = slot.Clone();
            copy.Cids = [];
            copy.GroupIds = [];
            copy.X += 30;
            copy.Y += 30;
            layout.Slots.Insert(index + 1, copy);
            _selSlot = index + 1;
            _configSync.Save();
        }
        if (ImGui.MenuItem("Delete")) {
            layout.Slots.RemoveAt(index);
            _selSlot = Math.Min(_selSlot, layout.Slots.Count - 1);
            _configSync.Save();
        }
    }
}
