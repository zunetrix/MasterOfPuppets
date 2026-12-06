using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Ipc;

namespace MasterOfPuppets;

/// <summary>
/// Shared drawing of the three aetheryte travel categories (Aethernet / Residential / World Visit).
/// Used by the main window teleport section and by <see cref="AetheryteOverlayWindow"/>.
/// Every button broadcasts through IPC so all clients run the same travel.
/// </summary>
internal static class AetheryteTravelPanel {

    /// <summary>Width argument meaning "fill available width".</summary>
    public const float FillWidth = -1f;

    /// <summary>ImGui frame of the last travel button click (lets hosts such as the overlay submenu close itself).</summary>
    public static int LastActionFrame { get; private set; } = -1;

    public static bool ActionTriggeredThisFrame => LastActionFrame == ImGui.GetFrameCount();

    private static void MarkActionTriggered() => LastActionFrame = ImGui.GetFrameCount();

    /// <summary>Aethernet destination hovered during the last <see cref="DrawAethernet"/> call (null = none).</summary>
    public static AethernetCatalog.AethernetEntry? HoveredAethernet { get; private set; }

    // Aethernet

    /// <summary>
    /// Draws the aethernet destinations. With a <paramref name="ctx"/> the current shard is disabled;
    /// without it, the current territory's city aethernet is listed.
    /// </summary>
    public static void DrawAethernet(IpcProvider ipcProvider, AethernetCatalog.AetheryteContext? ctx, float buttonWidth = FillWidth) {
        HoveredAethernet = null;
        var entries = ctx?.Aethernet ?? AethernetCatalog.GetGroupForCurrentTerritory();
        if (entries.Count == 0) {
            ImGui.TextDisabled("No aethernet in this zone");
            return;
        }

        if (buttonWidth > 0) {
            var padding = ImGui.GetStyle().FramePadding.X * 2;
            foreach (var entry in entries)
                buttonWidth = Math.Max(buttonWidth, ImGui.CalcTextSize(GetAethernetLabel(entry)).X + padding);
        }

        // residential: main district and subdivision
        if (entries.Any(e => e.IsSubdivision)) {
            var spacing = ImGui.GetStyle().ItemSpacing.X;
            var columnWidth = buttonWidth > 0 ? buttonWidth : (ImGui.GetContentRegionAvail().X - spacing) / 2f;

            ImGui.BeginGroup();
            DrawAethernetColumn(ipcProvider, ctx, entries.Where(e => !e.IsSubdivision), columnWidth, "Main");
            ImGui.EndGroup();

            ImGui.SameLine();

            ImGui.BeginGroup();
            DrawAethernetColumn(ipcProvider, ctx, entries.Where(e => e.IsSubdivision), columnWidth, "Subdivision");
            ImGui.EndGroup();
            return;
        }

        foreach (var entry in entries)
            DrawAethernetButton(ipcProvider, ctx, entry, buttonWidth);
    }

    private static void DrawAethernetColumn(IpcProvider ipcProvider, AethernetCatalog.AetheryteContext? ctx, IEnumerable<AethernetCatalog.AethernetEntry> entries, float width, string header) {
        ImGui.TextDisabled(header);
        foreach (var entry in entries)
            DrawAethernetButton(ipcProvider, ctx, entry, width);
    }

    private static void DrawAethernetButton(IpcProvider ipcProvider, AethernetCatalog.AetheryteContext? ctx, AethernetCatalog.AethernetEntry entry, float width) {
        // never disabled: the click is broadcast and other clients may be elsewhere;
        // AethernetTeleportManager skips the travel on clients already at the destination
        var isCurrent = ctx?.CurrentRowId == entry.RowId && !entry.IsHousing;
        using (PushCurrentLocationColors(isCurrent)) {
            var label = $"{GetAethernetLabel(entry)}##Aethernet{(entry.IsHousing ? "H" : "")}{entry.RowId}";
            if (ImGui.Button(label, new Vector2(width, 0))) {
                ipcProvider.ExecuteTeleportToAethernet(entry.Name);
                MarkActionTriggered();
            }
        }
        if (ImGui.IsItemHovered()) HoveredAethernet = entry;
        var command = $"/mop aethernet \"{entry.Name}\"";
        ImUi.ToolTip(isCurrent ? $"Current location\n{command}" : command);
    }

    private static string GetAethernetLabel(AethernetCatalog.AethernetEntry entry) =>
        $"{(entry.IsMaster ? "* " : "")}{entry.Name}";

    // Residential
    public static void DrawResidential(IpcProvider ipcProvider, int columns, float buttonWidth = FillWidth) {
        columns = Math.Max(1, columns);
        var currentWard = GameDoorManager.GetCurrentWard();

        // fixed width (overlay): plain grid, no table (nested tables clip inside auto-fit parents)
        if (buttonWidth > 0) {
            for (var ward = 1; ward <= 30; ward++) {
                DrawWardButton(ipcProvider, ward, currentWard, buttonWidth);
                if (ward % columns != 0) ImGui.SameLine();
            }
            return;
        }

        using var table = ImRaii.Table("##AetheryteWardTable", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings);
        if (!table) return;

        for (var ward = 1; ward <= 30; ward++) {
            ImGui.TableNextColumn();
            DrawWardButton(ipcProvider, ward, currentWard, buttonWidth);
        }
    }

    private static void DrawWardButton(IpcProvider ipcProvider, int ward, int? currentWard, float buttonWidth) {
        // never disabled: the click is broadcast and other clients may be in another ward
        var isCurrent = ward == currentWard;
        using (PushCurrentLocationColors(isCurrent)) {
            if (ImGui.Button($"{ward:D2}##Ward{ward}", new Vector2(buttonWidth, 0))) {
                ipcProvider.ExecuteTeleportToWard(ward);
                MarkActionTriggered();
            }
        }
        var command = $"/mop ward {ward}";
        ImUi.ToolTip(isCurrent ? $"Current ward\n{command}" : command);
    }

    // World Visit
    /// <summary>
    /// Draws the worlds reachable from the current logical DC, one column per display DC
    /// (keeps Elemental / Gaia / Mana / Meteor apart even though JP is a single logical DC).
    /// </summary>
    public static void DrawWorldVisit(IpcProvider ipcProvider, float buttonWidth = FillWidth) {
        var ps = DalamudApi.PlayerState;
        var current = ps.IsLoaded ? ps.CurrentWorld.ValueNullable : null;
        if (current == null) {
            ImGui.TextDisabled("Not logged in");
            return;
        }

        var homeWorldId = ps.HomeWorld.RowId;
        var groups = WorldCatalog.GetWorldVisitGroups(WorldCatalog.GetLogicalDataCenterId(current.Value));
        if (groups.Count == 0) {
            ImGui.TextDisabled("No worlds available");
            return;
        }

        var currentDisplayDc = WorldCatalog.GetDisplayDataCenterId(current.Value);

        var columns = groups
            .SelectMany(g => g.Worlds.Chunk(WorldsPerColumn).Select((worlds, index) => new WorldColumn(g, worlds, index)))
            .ToList();

        // fixed width (overlay): one ImGui group per column side by side, no table
        if (buttonWidth > 0) {
            // grow to the longest label so names are never clipped
            var padding = ImGui.GetStyle().FramePadding.X * 2;
            foreach (var group in groups)
                foreach (var world in group.Worlds)
                    buttonWidth = Math.Max(buttonWidth, ImGui.CalcTextSize(GetWorldLabel(world)).X + padding);

            // no SameLine: it carries the previous group's text baseline (button FramePadding) into the next header,
            // drawing it lower and pushing that column's buttons down. Every column is placed explicitly instead.
            var origin = ImGui.GetCursorPos();
            var x = origin.X;
            foreach (var column in columns) {
                ImGui.SetCursorPos(origin with { X = x });
                using (ImRaii.Group()) {
                    var header = column.Group.Id == currentDisplayDc ? $"> {column.Group.Name}" : column.Group.Name;
                    if (column.Index > 0) {
                        // same header text, invisible: identical line height (CJK glyphs) keeps buttons aligned with the first column
                        using (ImRaii.PushColor(ImGuiCol.Text, 0u))
                            ImGui.TextUnformatted(header);
                    } else if (column.Group.Id == currentDisplayDc)
                        ImGui.TextUnformatted(header);
                    else
                        ImGui.TextDisabled(header);
                    DrawWorldButtons(ipcProvider, column.Worlds, current.Value.RowId, homeWorldId, buttonWidth);
                }
                // real group width: a DC name wider than the buttons never overlaps the next column
                x += ImGui.GetItemRectSize().X + ImGui.GetStyle().ItemSpacing.X;
            }
            return;
        }

        using var table = ImRaii.Table("##AetheryteWorldVisitTable", columns.Count,
            ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.NoSavedSettings);
        if (!table) return;

        foreach (var column in columns) {
            var header = column.Index > 0 ? string.Empty : $"{(column.Group.Id == currentDisplayDc ? "> " : "")}{column.Group.Name}";
            ImGui.TableSetupColumn($"{header}##dc{column.Group.Id}_{column.Index}");
        }
        ImGui.TableHeadersRow();
        ImGui.TableNextRow();

        foreach (var column in columns) {
            ImGui.TableNextColumn();
            DrawWorldButtons(ipcProvider, column.Worlds, current.Value.RowId, homeWorldId, buttonWidth);
        }
    }

    /// <summary>Max worlds per World Visit column (same as a regular DC).</summary>
    private const int WorldsPerColumn = 8;

    /// <summary>A World Visit column: <paramref name="Index"/>-th chunk of <paramref name="Group"/>.</summary>
    private readonly record struct WorldColumn(WorldCatalog.DataCenterGroup Group, IReadOnlyList<Lumina.Excel.Sheets.World> Worlds, int Index);

    // current world = button color, home world = border (no text markers)
    private static string GetWorldLabel(Lumina.Excel.Sheets.World world) => world.Name.ExtractText();

    private static void DrawWorldButtons(IpcProvider ipcProvider, IReadOnlyList<Lumina.Excel.Sheets.World> worlds, uint currentWorldId, uint homeWorldId, float buttonWidth) {
        foreach (var world in worlds) {
            var name = world.Name.ExtractText();
            var isCurrent = world.RowId == currentWorldId;
            var isHome = world.RowId == homeWorldId;

            // never disabled: the click is broadcast and other clients may be on another world;
            // WorldTravelManager skips the travel on clients already on the destination
            using (PushCurrentLocationColors(isCurrent))
            using (PushHomeWorldBorder(isHome)) {
                var label = $"{GetWorldLabel(world)}##World{world.RowId}";
                if (ImGui.Button(label, new Vector2(buttonWidth, 0))) {
                    ipcProvider.ExecuteTravelToWorld(name);
                    MarkActionTriggered();
                }
            }

            var tooltip = $"/mop world {name}";
            if (isHome) tooltip = $"Home world\n{tooltip}";
            if (isCurrent) tooltip = $"Current world\n{tooltip}";
            ImUi.ToolTip(tooltip);
        }
    }

    // Location styles
    private static IDisposable PushCurrentLocationColors(bool isCurrent) =>
        ImRaii.PushColor(ImGuiCol.Button, Style.Components.ButtonSuccessNormal, isCurrent)
            .Push(ImGuiCol.ButtonHovered, Style.Components.ButtonSuccessHovered, isCurrent)
            .Push(ImGuiCol.ButtonActive, Style.Components.ButtonSuccessActive, isCurrent);

    private static HomeWorldBorder PushHomeWorldBorder(bool isHome) => new(isHome);

    private readonly struct HomeWorldBorder : IDisposable {
        private readonly IDisposable _color;
        private readonly IDisposable _style;

        public HomeWorldBorder(bool isHome) {
            _color = ImRaii.PushColor(ImGuiCol.Border, Style.Components.TooltipBorderColor, isHome);
            _style = ImRaii.PushStyle(ImGuiStyleVar.FrameBorderSize, 1.5f * ImGuiHelpers.GlobalScale, isHome);
        }

        public void Dispose() {
            _style.Dispose();
            _color.Dispose();
        }
    }
}
