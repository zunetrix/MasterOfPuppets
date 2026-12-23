using System;
using System.Linq;
using System.Text;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

using FFXIVClientStructs.FFXIV.Client.UI;

namespace MasterOfPuppets.Debug;

/// <summary>Shows what <see cref="PerformanceUiMonitor"/> reads, and records its changes. The options are in Settings.</summary>
internal sealed class PerformanceUiDebugWidget : Widget {
    private static readonly string[] Columns =
        ["Time", "Performing", "Flags", "Missing", "Block", "Lock A/B", "Chat menu", "Hidden UI", "ContextMenu", "Forced", "Target"];

    private readonly PerformanceUiManager _performanceUi;
    private readonly PerformanceUiMonitor _monitor;

    public PerformanceUiDebugWidget(PerformanceUiManager performanceUi, PerformanceUiMonitor monitor) {
        _performanceUi = performanceUi;
        _monitor = monitor;
    }

    public override void Draw() {
        if (!_performanceUi.ChatMenuAvailable)
            ImGui.TextColored(Style.Colors.Red, "Chat menu signature not found: the game code changed, the option does nothing.");
        if (!_performanceUi.TargetAvailable)
            ImGui.TextColored(Style.Colors.Red, "Target lock signature not found: the game code changed, the option does nothing.");
        ImGui.TextDisabled("Options: Settings > Multibox > Performance");

        var recording = _monitor.Recording;
        if (ImGui.Checkbox("Record changes", ref recording))
            _monitor.Recording = recording;
        ImUi.ToolTip("Adds a row to the log each time a value changes, even with this window closed.");

        ImGui.SameLine();
        if (ImGui.Button("Clear"))
            _monitor.Clear();
        ImGui.SameLine();
        if (ImGui.Button("Copy log"))
            ImGui.SetClipboardText(FormatLog());

        ImGui.Separator();
        if (_monitor.Read() is { } state)
            DrawState(state);
        else
            ImGui.TextDisabled("UI not loaded");

        ImGui.Separator();
        DrawLog();
    }

    private void DrawState(PerformanceUiMonitor.Snapshot s) {
        using var table = ImRaii.Table("##PerformanceUiState", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit);
        if (!table) return;

        Row("Performing", s.Performing.ToString(), null);
        Row("Chat menu allowed", s.ChatMenuAllowed ? "yes" : "NO", s.ChatMenuAllowed);
        Row("Input flags", $"0x{s.InputFlags:X4} (needs 0x{PerformanceUiManager.RequiredMask:X2})", s.MissingFlags == 0);
        foreach (var bit in new[] { 0x04, 0x20, 0x80 })
            Row($"    bit 0x{bit:X2}", (_performanceUi.ForcedBits & bit) != 0 ? "forced" : (s.InputFlags & bit) != 0 ? "set" : "missing", (s.InputFlags & bit) != 0);
        Row("Input block", $"0x{s.InputBlock:X2} (bit 0 must be clear)", (s.InputBlock & 1) == 0);
        Row("UI lock A / B", $"{s.LockStateA} / {s.LockStateB}", s.LockPass);
        Row("Target lock", $"{(_performanceUi.TargetUnlocked ? "forced off" : s.TargetLocked ? "on" : "off")} (flags 0x{s.TargetFlags:X2}, bit 0x20)", !s.TargetLocked);
        Row("Hidden UI groups", FormatGroups(s.HiddenUi), null);
        Row("Nameplates", _performanceUi.NameplatesShown ? "shown by MoP" : s.NameplatesHidden ? "hidden" : "visible", null);
        Row("ContextMenu addon", FormatMenu(s), null);
    }

    private static void Row(string name, string value, bool? ok) {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(name);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(value);
        ImGui.TableNextColumn();
        if (ok is { } pass)
            ImGui.TextColored(pass ? Style.Colors.Green : Style.Colors.Red, pass ? "OK" : "BLOCKS");
    }

    private void DrawLog() {
        const ImGuiTableFlags flags = ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable
            | ImGuiTableFlags.ScrollY | ImGuiTableFlags.ScrollX | ImGuiTableFlags.SizingFixedFit;
        using var table = ImRaii.Table("##PerformanceUiLog", Columns.Length, flags);
        if (!table) return;

        ImGui.TableSetupScrollFreeze(0, 1);
        foreach (var column in Columns)
            ImGui.TableSetupColumn(column);
        ImGui.TableHeadersRow();

        foreach (var entry in _monitor.Entries.Reverse()) {
            ImGui.TableNextRow();
            foreach (var cell in Cells(entry)) {
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(cell);
            }
        }
    }

    private string FormatLog() {
        var text = new StringBuilder().AppendLine(string.Join('\t', Columns));
        foreach (var entry in _monitor.Entries)
            text.AppendLine(string.Join('\t', Cells(entry)));
        return text.ToString();
    }

    private static string[] Cells(PerformanceUiMonitor.Entry entry) {
        var s = entry.State;
        return [
            entry.Time.ToString("HH:mm:ss.fff"),
            s.Performing ? "yes" : "no",
            $"0x{s.InputFlags:X4}",
            $"0x{s.MissingFlags:X2}",
            $"0x{s.InputBlock:X2}",
            $"{s.LockStateA}/{s.LockStateB}",
            s.ChatMenuAllowed ? "allowed" : "blocked",
            FormatGroups(s.HiddenUi),
            FormatMenu(s),
            entry.Forced ? "yes" : "no",
            entry.TargetForced ? "forced off" : s.TargetLocked ? "locked" : "free",
        ];
    }

    private static string FormatGroups(uint groups) => $"0x{groups:X2} ({(UiFlags)groups})";

    private static string FormatMenu(PerformanceUiMonitor.Snapshot s) => s.MenuExists
        ? $"{(s.MenuVisible ? "visible" : "hidden")}, groups {FormatGroups(s.MenuUiFlags)}, hide count {s.MenuHideCount}"
        : "not open";
}
