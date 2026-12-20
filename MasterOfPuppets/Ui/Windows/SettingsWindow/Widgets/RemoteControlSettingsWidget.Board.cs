using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.RemoteControl;

using ZuneCommon.Util;

namespace MasterOfPuppets;

/// <summary>
/// Public board (<c>/board</c>): the buttons anyone with the link can press without the token. The quick settings
/// are here; the layout builder, per-category columns and per-button icon/text live in the web controller's
/// "Public board" tab (same data, through <c>PUT /api/v1/board</c>).
/// </summary>
internal partial class RemoteControlSettingsWidget {
    private static readonly string[] ColumnLabels = ["Auto-fit", "4", "6", "8", "10", "12"];
    private static readonly string[] DensityLabels = ["Compact", "Standard", "Large"];
    private static readonly string[] DisplayModeLabels = ["Icon and text", "Text only", "Icon only"];

    private string _boardNewName = string.Empty;
    private string _boardNewCommand = string.Empty;
    private string _boardNewCategory = string.Empty;
    private string _boardFilter = string.Empty;

    private void DrawBoardSection(Configuration cfg) {
        var board = cfg.PublicBoard;
        using var card = ImUi.CollapsibleCard($"Public Board ({board.Actions.Count(a => a.Enabled)})###RCBoardHeader", FontAwesomeIcon.ThLarge, defaultOpen: false);
        if (!card.Open) return;

        ImGui.TextWrapped(
            "A page anyone with the link can use, without the token: each button broadcasts its command to every client, " +
            "remote clients included. Visitors only send the button's id, so they can run nothing else.");
        ImGui.Spacing();

        var enabled = board.Enabled;
        if (ImGui.Checkbox("Enable public board##BoardEnabled", ref enabled)) {
            board.Enabled = enabled;
            cfg.Save();
        }
        ImGui.SameLine();
        if (!cfg.RemoteControlEnabled) {
            ImGui.TextDisabled(EnableServerFirstHint);
        } else {
            if (ImGui.SmallButton("Open layout editor in browser##BoardEditor"))
                WindowsApi.OpenUrl(ControllerUrl(cfg, "board"));
            ImUi.ToolTip("Layout builder (sections, columns, blocks), per-category columns and per-button icon/text");
        }

        ImGui.AlignTextToFramePadding();
        ImGui.Text("Title");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(250 * ImGuiHelpers.GlobalScale);
        var title = board.Title;
        if (ImGui.InputText("##BoardTitle", ref title, 60))
            board.Title = title;
        if (ImGui.IsItemDeactivatedAfterEdit())
            cfg.Save();

        DrawBoardAppearance(cfg);
        DrawBoardEmbed(cfg);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        DrawBoardAddRow(cfg);
        ImGui.Spacing();
        DrawBoardToolbar(cfg);
        ImGui.Spacing();
        DrawBoardTable(cfg);
        ImGui.Spacing();
    }

    // Defaults for visitors: each one can still change columns and size on their own page
    private static void DrawBoardAppearance(Configuration cfg) {
        var board = cfg.PublicBoard;
        var width = 120 * ImGuiHelpers.GlobalScale;

        ImGui.AlignTextToFramePadding();
        ImGui.Text("Columns");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(width);
        var columns = Math.Max(0, Array.IndexOf(PublicBoard.ColumnChoices, board.Columns));
        if (ImGui.Combo("##BoardColumns", ref columns, ColumnLabels, ColumnLabels.Length)) {
            board.Columns = PublicBoard.ColumnChoices[columns];
            cfg.Save();
        }

        ImGui.SameLine();
        ImGui.Text("Size");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(width);
        var density = Math.Max(0, Array.IndexOf(PublicBoard.DensityChoices, board.Density));
        if (ImGui.Combo("##BoardDensity", ref density, DensityLabels, DensityLabels.Length)) {
            board.Density = PublicBoard.DensityChoices[density];
            cfg.Save();
        }

        ImGui.SameLine();
        ImGui.Text("Buttons");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(width);
        var mode = Math.Max(0, Array.IndexOf(PublicBoard.DisplayModeChoices, board.DisplayMode));
        if (ImGui.Combo("##BoardDisplayMode", ref mode, DisplayModeLabels, DisplayModeLabels.Length)) {
            board.DisplayMode = PublicBoard.DisplayModeChoices[mode];
            cfg.Save();
        }
        ImUi.HelpMarker("What visitors see first. Each visitor can still change columns and size on their page.");

        var layout = board.Layout;
        using (ImRaii.Disabled(layout.Sections.Count == 0)) {
            var layoutOn = layout.Enabled;
            if (ImGui.Checkbox("Show the custom layout tab##BoardLayoutOn", ref layoutOn)) {
                layout.Enabled = layoutOn;
                cfg.Save();
            }
            ImGui.SameLine();
            var defaultView = layout.DefaultView;
            if (ImGui.Checkbox("Open on it##BoardLayoutDefault", ref defaultView)) {
                layout.DefaultView = defaultView;
                cfg.Save();
            }
        }
        ImGui.SameLine();
        ImGui.TextDisabled(layout.Sections.Count == 0 ? "(no layout yet: build one in the browser)" : $"({layout.Sections.Count} sections)");
    }

    // Like MidiBard's song request page: only /board can be framed, and only by these sites
    private static void DrawBoardEmbed(Configuration cfg) {
        var board = cfg.PublicBoard;
        ImGui.AlignTextToFramePadding();
        ImGui.Text("Embed on");
        ImUi.HelpMarker(
            "Sites that may show the public /board page inside an iframe, e.g. https://example.com\n" +
            "Separate several sites with spaces or commas. Leave empty to block every iframe.\n" +
            "Only /board is affected: the controller and token pages can never be embedded.\n" +
            "https only (http is accepted for localhost). A wildcard such as https://*.example.com lets\n" +
            "every site under that domain embed the page - prefer the exact address.");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        var origins = board.EmbedOrigins;
        if (ImGui.InputTextWithHint("##BoardEmbedOrigins", "https://example.com (empty: no site may embed the board)", ref origins, 1024))
            board.EmbedOrigins = origins;
        if (ImGui.IsItemDeactivatedAfterEdit())
            cfg.Save();

        if (string.IsNullOrWhiteSpace(board.EmbedOrigins))
            return;
        // what is actually sent, so typos and rejected entries are visible
        var policy = FrameAncestorsPolicy.Build(board.EmbedOrigins);
        if (policy == FrameAncestorsPolicy.None)
            ImGui.TextColored(Style.Colors.Red, "No valid site - iframes stay blocked.");
        else
            ImGui.TextDisabled("frame-ancestors " + policy);
    }

    private void DrawBoardAddRow(Configuration cfg) {
        var width = 150 * ImGuiHelpers.GlobalScale;
        ImGui.SetNextItemWidth(width);
        ImGui.InputTextWithHint("##BoardNewName", "Name", ref _boardNewName, 60);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(width * 1.5f);
        ImGui.InputTextWithHint("##BoardNewCommand", "/command", ref _boardNewCommand, PublicBoard.MaxCommandLength);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(width);
        ImGui.InputTextWithHint("##BoardNewCategory", PublicBoard.DefaultCategory, ref _boardNewCategory, 40);
        ImGui.SameLine();
        using (ImRaii.Disabled(string.IsNullOrWhiteSpace(_boardNewCommand))) {
            if (ImUi.IconButton(FontAwesomeIcon.Plus, "##BoardAdd", "Add button")) {
                var name = string.IsNullOrWhiteSpace(_boardNewName) ? _boardNewCommand : _boardNewName;
                _board.Add(name, _boardNewCommand, _boardNewCategory, 0);
                cfg.Save();
                _boardNewName = _boardNewCommand = string.Empty;
            }
        }
        ImUi.HelpMarker(
            "Any text command, sent to every client like /mopbr:\n" +
            "/clap, /gearset change 1, /visor, /mop formation \"name\"...\n" +
            "An icon id (game icon) can be set in the table; 0 = text-only button.");
    }

    private void DrawBoardToolbar(Configuration cfg) {
        if (ImGui.Button("Import unlocked emotes##BoardImport")) {
            var added = _board.ImportUnlockedEmotes();
            cfg.Save();
            DalamudApi.ShowNotification(added > 0 ? $"Added {added} emotes to the board" : "Every unlocked emote is already on the board",
                added > 0 ? NotificationType.Success : NotificationType.Info, 4000);
        }
        ImUi.ToolTip("Adds this character's unlocked emotes that are not on the board yet");

        ImGui.SameLine();
        if (ImGui.Button("Enable all##BoardEnableAll")) SetAllEnabled(cfg, true);
        ImGui.SameLine();
        if (ImGui.Button("Disable all##BoardDisableAll")) SetAllEnabled(cfg, false);

        ImGui.SameLine();
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        ImGui.InputTextWithHint("##BoardFilter", "Filter by name, command or category", ref _boardFilter, 100);
    }

    private void SetAllEnabled(Configuration cfg, bool enabled) {
        foreach (var action in FilteredActions(cfg)) action.Enabled = enabled;
        cfg.Save();
    }

    private List<PublicBoardAction> FilteredActions(Configuration cfg) {
        var filter = _boardFilter.Trim();
        return filter.Length == 0
            ? cfg.PublicBoard.Actions
            : cfg.PublicBoard.Actions.Where(a =>
                a.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                a.Command.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                a.Category.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private void DrawBoardTable(Configuration cfg) {
        var board = cfg.PublicBoard;
        var actions = FilteredActions(cfg);
        if (board.Actions.Count == 0) {
            ImGui.TextDisabled("No buttons yet: add a command above or import your unlocked emotes.");
            return;
        }

        var scale = ImGuiHelpers.GlobalScale;
        var iconSize = ImGui.GetFrameHeight();
        var height = Math.Min(actions.Count * (iconSize + ImGui.GetStyle().CellPadding.Y * 2) + iconSize * 1.5f, 360 * scale);
        using var table = ImRaii.Table("##BoardActions", 8,
            ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingFixedFit,
            new Vector2(0, height));
        if (!table) return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("On", ImGuiTableColumnFlags.WidthFixed, iconSize);
        ImGui.TableSetupColumn("Fav", ImGuiTableColumnFlags.WidthFixed, iconSize);
        ImGui.TableSetupColumn("##icon", ImGuiTableColumnFlags.WidthFixed, iconSize);
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch, 1f);
        ImGui.TableSetupColumn("Command", ImGuiTableColumnFlags.WidthStretch, 1.4f);
        ImGui.TableSetupColumn("Category", ImGuiTableColumnFlags.WidthStretch, 0.8f);
        ImGui.TableSetupColumn("Icon id", ImGuiTableColumnFlags.WidthFixed, 80 * scale);
        ImGui.TableSetupColumn("##del", ImGuiTableColumnFlags.WidthFixed, iconSize);
        ImGui.TableHeadersRow();

        PublicBoardAction? remove = null;
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(actions.Count);
        while (clipper.Step()) {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++) {
                var action = actions[i];
                using var id = ImRaii.PushId(action.Id);
                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                var on = action.Enabled;
                if (ImGui.Checkbox("##on", ref on)) {
                    action.Enabled = on;
                    cfg.Save();
                }

                ImGui.TableNextColumn();
                var fav = board.Favorites.Contains(action.Id);
                if (ImUi.IconButton(FontAwesomeIcon.Star, "##fav", fav ? "On the Favorites tab" : "Add to the Favorites tab",
                        fav ? Style.Colors.Yellow : ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled])) {
                    if (fav) board.Favorites.Remove(action.Id); else board.Favorites.Add(action.Id);
                    cfg.Save();
                }

                ImGui.TableNextColumn();
                if (action.IconId != 0)
                    DalamudApi.TextureProvider.DrawIcon(action.IconId, new Vector2(iconSize));

                ImGui.TableNextColumn();
                BoardTextCell(cfg, "##name", action.Name, 60, v => action.Name = v);

                ImGui.TableNextColumn();
                BoardTextCell(cfg, "##cmd", action.Command, PublicBoard.MaxCommandLength, v => action.Command = v);

                ImGui.TableNextColumn();
                BoardTextCell(cfg, "##cat", action.Category, 40,
                    v => action.Category = string.IsNullOrWhiteSpace(v) ? PublicBoard.DefaultCategory : v);

                ImGui.TableNextColumn();
                ImGui.SetNextItemWidth(-1);
                var icon = (int)action.IconId;
                if (ImGui.InputInt("##icon", ref icon, 0))
                    action.IconId = (uint)Math.Max(0, icon);
                if (ImGui.IsItemDeactivatedAfterEdit())
                    cfg.Save();

                ImGui.TableNextColumn();
                if (ImUi.GuardIconButton(FontAwesomeIcon.Trash, "##del"))
                    remove = action;
            }
        }
        clipper.End();

        if (remove != null) {
            _board.Remove(remove);
            cfg.Save();
        }
    }

    // edited in place, saved when the field loses focus
    private static void BoardTextCell(Configuration cfg, string id, string value, int maxLength, Action<string> set) {
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputText(id, ref value, maxLength))
            set(value);
        if (ImGui.IsItemDeactivatedAfterEdit())
            cfg.Save();
    }

    /// <summary>The local controller with the token in the hash, opened on <paramref name="tab"/>.</summary>
    private static string ControllerUrl(Configuration cfg, string tab) {
        var url = $"http://localhost:{cfg.RemoteControlPort}/#tab={tab}";
        return string.IsNullOrWhiteSpace(cfg.RemoteControlToken)
            ? url
            : url + "&token=" + Uri.EscapeDataString(cfg.RemoteControlToken);
    }
}
