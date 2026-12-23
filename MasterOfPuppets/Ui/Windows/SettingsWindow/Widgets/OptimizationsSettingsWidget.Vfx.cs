using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace MasterOfPuppets;

/// <summary>VFX card: the two block switches, the shared block list and the recorder that finds paths for it.</summary>
internal partial class OptimizationsSettingsWidget {
    private const float MinVfxListHeight = 220f;

    private const ImGuiTableFlags VfxTableFlags = ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersOuter
        | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingFixedFit;

    private string _vfxPathInput = string.Empty;
    private string _vfxFilter = string.Empty;
    private string _vfxRecentFilter = string.Empty;
    // set by the recorder's edit button: opens the Blocked tab, where the path field is
    private bool _showBlockedTab;

    private void DrawVfx() {
        // measured outside the card, whose own height follows its content
        var bottom = ImGui.GetCursorScreenPos().Y + ImGui.GetContentRegionAvail().Y;

        using var card = ImUi.Card("VFX", FontAwesomeIcon.Magic);

        var vfx = _gameVfxManager;
        using (ImRaii.Disabled(!vfx.Available)) {
            var blockAll = vfx.Enabled;
            if (ImGui.Checkbox("Block All VFX", ref blockAll))
                vfx.SetBlocking(blockAll);
        }
        ImUi.HelpMarker("Blocks every VFX (spells, abilities, environment effects) to save GPU resources (turns Block VFX List off)");

        using (ImRaii.Disabled(!vfx.Available)) {
            var blockList = vfx.ListEnabled;
            if (ImGui.Checkbox("Block VFX List", ref blockList))
                vfx.SetListBlocking(blockList);
        }
        ImUi.HelpMarker("Blocks only the VFX in the Blocked tab below (turns Block All VFX off).\nThe list is shared by every client, each client turns it on.");

        ImGui.Spacing();

        using var tabs = ImRaii.TabBar("##VfxTabs");
        if (!tabs) return;

        var selectBlocked = _showBlockedTab ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
        _showBlockedTab = false;
        using (var tab = ImRaii.TabItem($"Blocked ({_config.BlockedVfxPaths.Count})###VfxBlockedTab", selectBlocked)) {
            if (tab) DrawVfxBlocked(bottom);
        }

        var recent = vfx.RecentPaths.ToList();
        var recorderTitle = vfx.Recording ? $"Recorder ({recent.Count}) - REC" : $"Recorder ({recent.Count})";
        using (var tab = ImRaii.TabItem($"{recorderTitle}###VfxRecorderTab")) {
            if (tab) DrawVfxRecorder(recent, bottom);
        }
    }

    private void DrawVfxBlocked(float bottom) {
        ImGui.SetNextItemWidth(300 * ImGuiHelpers.GlobalScale);
        var submit = ImGui.InputTextWithHint("##VfxPathInput", "full path (.avfx) or partial: vfx/common/eff/emt_", ref _vfxPathInput, 256, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        if ((ImUi.IconButton(FontAwesomeIcon.Plus, "##AddVfxPath", "Add") || submit) && AddVfxPaths([_vfxPathInput]))
            _vfxPathInput = string.Empty;
        ImUi.HelpMarker("""
            A path ending in .avfx blocks that file only.
            Anything else blocks every path starting with it (e.g. vfx/common/eff/emt_played).
            """);

        var paths = _config.BlockedVfxPaths;
        var hasPreset = GameVfxManager.PerformanceNotesPreset.All(paths.Contains);
        ImUi.SameLineIfFits(FontAwesomeIcon.Music);
        if (ImUi.IconButtonStyled(FontAwesomeIcon.Music, hasPreset ? ImUiTone.Success : ImUiTone.Default, "##VfxNotesPreset",
                hasPreset ? "Performance music notes: in the list, click to remove" : "Performance music notes: click to add")) {
            if (hasPreset) RemoveVfxPaths(GameVfxManager.PerformanceNotesPreset);
            else AddVfxPaths(GameVfxManager.PerformanceNotesPreset);
        }

        if (paths.Count == 0) {
            ImGui.Spacing();
            ImUi.TextMuted("Nothing blocked yet: type a path, add the music notes, or find paths in the Recorder tab.");
            return;
        }

        DrawVfxFilter("##VfxFilter", ref _vfxFilter);
        ImGui.SameLine();
        if (ImUi.GuardButton("Clear all##VfxClearAll", "Removes every entry, also the ones hidden by the search", ImUiTone.Danger)) {
            paths.Clear();
            SaveVfxList();
            return;
        }

        var shown = FilterVfxPaths(paths, _vfxFilter);
        if (shown.Count == 0) {
            ImUi.TextMuted("No entry matches the search.");
            return;
        }

        string? remove = null;
        using (var table = ImRaii.Table("##VfxBlockedTable", 3, VfxTableFlags, new Vector2(0, VfxListHeight(bottom)))) {
            if (!table) return;

            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Type");
            ImGui.TableSetupColumn("Path", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("##Actions");
            ImGui.TableHeadersRow();

            foreach (var path in shown) {
                var isFile = GameVfxManager.IsFullPath(path);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(isFile ? "File" : "Partial");
                ImUi.ToolTip(isFile ? "Blocks this file only" : "Blocks every path starting with this text");
                DrawVfxPathCell(path);
                ImGui.TableNextColumn();
                if (ImUi.IconButton(FontAwesomeIcon.Trash, $"##RemoveVfx{path}", "Remove"))
                    remove = path;
            }
        }
        if (remove != null) RemoveVfxPaths([remove]);
    }

    private void DrawVfxRecorder(List<string> recent, float bottom) {
        var vfx = _gameVfxManager;
        using (ImRaii.Disabled(!vfx.Available)) {
            if (ImUi.ButtonStyled(vfx.Recording ? "Stop##VfxRecord" : "Record##VfxRecord", vfx.Recording ? ImUiTone.Danger : ImUiTone.Success))
                vfx.Recording = !vfx.Recording;
        }
        ImUi.HelpMarker("Lists the VFX the game loads, most recent first and each one once.\nKeeps recording with this window closed, until stopped.");

        if (recent.Count == 0) {
            ImGui.Spacing();
            ImUi.TextMuted(vfx.Recording ? "Waiting for the game to load a VFX..." : "Press Record, then make the effect appear in the game.");
            return;
        }

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Eraser, "##ClearRecentVfx", "Clear the recorded paths"))
            vfx.ClearRecentPaths();

        DrawVfxFilter("##VfxRecentFilter", ref _vfxRecentFilter);
        var shown = FilterVfxPaths(recent, _vfxRecentFilter);
        var notListed = shown.Where(p => !vfx.IsListed(p)).ToHashSet();
        ImGui.SameLine();
        using (ImRaii.Disabled(notListed.Count == 0)) {
            if (ImUi.GuardButton($"Add all shown ({notListed.Count})###VfxAddShown", "Blocks every path listed below that is not blocked yet")) {
                AddVfxPaths(shown.Where(notListed.Contains));
                return;
            }
        }

        if (shown.Count == 0) {
            ImUi.TextMuted("No path matches the search.");
            return;
        }

        string? add = null;
        using (var table = ImRaii.Table("##VfxRecentTable", 2, VfxTableFlags, new Vector2(0, VfxListHeight(bottom)))) {
            if (!table) return;

            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Path", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("##Actions");
            ImGui.TableHeadersRow();

            foreach (var path in shown) {
                ImGui.TableNextRow();
                DrawVfxPathCell(path);
                ImGui.TableNextColumn();
                if (ImUi.IconButton(FontAwesomeIcon.Pen, $"##EditRecentVfx{path}", "Copy to the path field, to shorten it and block a group")) {
                    _vfxPathInput = path;
                    _showBlockedTab = true;
                }
                ImGui.SameLine();
                if (notListed.Contains(path)) {
                    if (ImUi.IconButton(FontAwesomeIcon.Plus, $"##AddRecentVfx{path}", "Block this file"))
                        add = path;
                } else {
                    // in the list, but nothing is blocked on this client until one of the switches is on
                    var active = vfx.ListEnabled || vfx.Enabled;
                    ImUi.Badge("Blocked", active ? ImUiTone.Danger : ImUiTone.Default,
                        tooltip: active ? "In the Blocked list" : "In the Blocked list, but Block VFX List is off on this client");
                }
            }
        }
        if (add != null) AddVfxPaths([add]);
    }

    /// <summary>The tooltip shows the whole path when the column is too narrow for it.</summary>
    private static void DrawVfxPathCell(string path) {
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        var clipped = ImGui.CalcTextSize(path).X > ImGui.GetContentRegionAvail().X;
        ImGui.TextUnformatted(path);
        if (clipped) ImUi.ToolTip(path);
    }

    private static void DrawVfxFilter(string id, ref string filter) {
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint(id, "Search...", ref filter, 128);
    }

    private static List<string> FilterVfxPaths(IEnumerable<string> paths, string filter) {
        var text = GameVfxManager.NormalizePath(filter);
        return paths.Where(p => p.Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>From the cursor to the end of the page, less the card's bottom edge; the page scrolls when that is too short.</summary>
    private static float VfxListHeight(float bottom) {
        var left = bottom - ImGui.GetCursorScreenPos().Y - ImGui.GetFrameHeightWithSpacing();
        return MathF.Max(left, MinVfxListHeight * ImGuiHelpers.GlobalScale);
    }

    /// <summary>Adds the paths missing from the list (existing entries are kept), saves and syncs once.</summary>
    private bool AddVfxPaths(IEnumerable<string> paths) {
        var added = false;
        foreach (var path in paths) {
            var normalized = GameVfxManager.NormalizePath(path);
            if (normalized.Length == 0 || _config.BlockedVfxPaths.Contains(normalized)) continue;
            _config.BlockedVfxPaths.Add(normalized);
            added = true;
        }
        if (added) SaveVfxList();
        return added;
    }

    private void RemoveVfxPaths(IReadOnlyCollection<string> paths) {
        if (_config.BlockedVfxPaths.RemoveAll(paths.Contains) > 0) SaveVfxList();
    }

    private void SaveVfxList() {
        _gameVfxManager.RefreshBlockList();
        _configSync.Save();
    }
}
