using System;
using System.Linq;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace MasterOfPuppets.Debug;

/// <summary>Turns the <see cref="ChatLogMessageWatcher"/> on and off and lists what it recorded, newest first.</summary>
internal sealed class LogMessageDebugWidget : Widget {
    private readonly ChatLogMessageWatcher _watcher;
    private string _filter = string.Empty;

    public LogMessageDebugWidget(ChatLogMessageWatcher watcher) {
        _watcher = watcher;
    }

    public override void Draw() {
        var enabled = _watcher.Enabled;
        if (ImGui.Checkbox("Record LogMessage events", ref enabled))
            _watcher.SetEnabled(enabled);

        ImGui.SameLine();
        var format = _watcher.FormatMessages;
        if (ImGui.Checkbox("Formatted text", ref format))
            _watcher.FormatMessages = format;
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Records the message as the game shows it.\nThe formatting can play sounds.");

        ImGui.SameLine();
        if (ImGui.Button("Clear"))
            _watcher.Clear();

        var entries = _watcher.GetEntries();
        ImGui.SetNextItemWidth(250);
        ImGui.InputTextWithHint("##LogMessageFilter", "Filter (id, text, entity, parameter)", ref _filter, 128);
        ImGui.SameLine();
        ImGui.TextDisabled($"{entries.Length} messages");

        var rows = entries.Reverse().Where(Matches).ToList();

        const ImGuiTableFlags flags = ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable
            | ImGuiTableFlags.ScrollY | ImGuiTableFlags.ScrollX | ImGuiTableFlags.SizingFixedFit;
        using var table = ImRaii.Table("##LogMessages", 8, flags);
        if (!table) return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Time");
        ImGui.TableSetupColumn("Id");
        ImGui.TableSetupColumn("Kind");
        ImGui.TableSetupColumn("Source");
        ImGui.TableSetupColumn("Target");
        ImGui.TableSetupColumn("Text", ImGuiTableColumnFlags.WidthFixed, 300);
        ImGui.TableSetupColumn("Parameters");
        ImGui.TableSetupColumn("Formatted", ImGuiTableColumnFlags.WidthFixed, 300);
        ImGui.TableHeadersRow();

        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(rows.Count);
        while (clipper.Step()) {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++) {
                var e = rows[i];
                ImGui.TableNextRow();
                Cell(e.Time.ToString("HH:mm:ss.fff"));
                Cell(e.LogMessageId.ToString());
                Cell(e.LogKind?.ToString() ?? string.Empty);
                Cell(e.Source);
                Cell(e.Target);
                Cell(e.Text);
                Cell(e.Parameters);
                Cell(e.Formatted);
            }
        }
        clipper.End();
        clipper.Destroy();
    }

    private static void Cell(string text) {
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(text);
        if (text.Length > 0 && ImGui.IsItemHovered()) {
            ImGui.SetTooltip($"{text}\n\nRight-click to copy");
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Right))
                ImGui.SetClipboardText(text);
        }
    }

    private bool Matches(ChatLogMessageWatcher.Entry e) {
        if (string.IsNullOrWhiteSpace(_filter)) return true;

        var f = _filter.Trim();
        return e.LogMessageId.ToString() == f
            || e.Text.Contains(f, StringComparison.OrdinalIgnoreCase)
            || e.Source.Contains(f, StringComparison.OrdinalIgnoreCase)
            || e.Target.Contains(f, StringComparison.OrdinalIgnoreCase)
            || e.Parameters.Contains(f, StringComparison.OrdinalIgnoreCase)
            || e.Formatted.Contains(f, StringComparison.OrdinalIgnoreCase);
    }
}
