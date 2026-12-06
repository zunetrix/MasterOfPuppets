using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace MasterOfPuppets;

internal partial class XivLauncherWidget : Widget {
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly FileDialogService _fileDialogService;
    private readonly XivLauncherManager _xivLauncherManager;

    private float _leftPanelWidth;
    private float _rightPanelWidth;

    private string _searchFilter = string.Empty;
    private int _selEntry = -1;
    private readonly HashSet<XivLaunchEntry> _selectedForLaunch = new();

    private XivLaunchEntry? SelectedEntry {
        get {
            if (_selEntry >= 0 && _selEntry < _config.XivLaunchEntries.Count)
                return _config.XivLaunchEntries[_selEntry];
            return null;
        }
    }

    public XivLauncherWidget(Configuration config, ConfigSync configSync, FileDialogService fileDialogService, XivLauncherManager xivLauncherManager) {
        _config = config;
        _configSync = configSync;
        _fileDialogService = fileDialogService;
        _xivLauncherManager = xivLauncherManager;
    }

    public override void Draw() {
        if (ImGui.BeginTabBar("##xltabs")) {
            if (ImGui.BeginTabItem("Accounts")) {
                DrawAccountsTab();
                ImGui.EndTabItem();
            }
            if (ImGui.BeginTabItem("Settings")) {
                DrawGlobalLaunchSettings();
                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
        }
    }

    private void DrawAccountsTab() {
        float splitterW = 10f * ImGuiHelpers.GlobalScale;
        float minLeftW = 250f * ImGuiHelpers.GlobalScale;
        float minRightW = 280f * ImGuiHelpers.GlobalScale;

        var avail = ImGui.GetContentRegionAvail();

        if (_leftPanelWidth <= 0f) _leftPanelWidth = 260f * ImGuiHelpers.GlobalScale;
        if (_rightPanelWidth <= 0f) _rightPanelWidth = avail.X - _leftPanelWidth - splitterW;

        float maxLeftW = MathF.Max(avail.X - splitterW - minRightW, minLeftW);
        _leftPanelWidth = Math.Clamp(_leftPanelWidth, minLeftW, maxLeftW);
        _rightPanelWidth = MathF.Max(avail.X - _leftPanelWidth - splitterW, minRightW);

        float h = avail.Y;

        // Left panel
        using (ImRaii.Child("##xlleft", new Vector2(_leftPanelWidth, h), true)) {
            DrawLeftPanel();
        }

        ImGui.SameLine(0, 0);

        // Splitter
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, Vector2.Zero)) {
            ImGui.InvisibleButton("##xlsplit", new Vector2(splitterW, h));
            if (ImGui.IsItemHovered()) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
            if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) {
                _leftPanelWidth += ImGui.GetIO().MouseDelta.X;
                _leftPanelWidth = Math.Clamp(_leftPanelWidth, minLeftW, maxLeftW);
            }
        }

        ImGui.SameLine(0, 0);

        // Right panel
        using (ImRaii.Child("##xlright", new Vector2(_rightPanelWidth, h), true)) {
            DrawRightPanel();
        }
    }

    private void DrawGlobalLaunchSettings() {
        ImGui.Text("Launch saved XIVLauncher accounts from the currently running client");

        if (!_config.MultiboxEnabled) {
            ImGui.TextColored(Style.Colors.Yellow,
                "Tip: enable Multibox in MOP Settings when launching enough clients to hit FFXIV's instance limit.");
        }

        ImGui.Spacing();

        using (ImUi.GroupPanel("Settings")) {
            ImGui.Text("XIVLauncher Path:");
            ImGui.Text(_config.XivLauncherPath.EllipsisPath(50));

            ImGui.SameLine();
            ImGuiHelpers.ScaledDummy(5);

            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Folder, "##SetXivLaunchFolderBtn", "Select Launcher Path")) {
                _fileDialogService.FileDialogManager.OpenFileDialog(
                    title: "Open",
                     filters: ".exe",
                    startPath: XivLauncherManager.GetDefaultLauncherDirectory(),
                    selectionCountMax: 1,
                    callback: (result, selectedPaths) => {
                        if (!result || selectedPaths.Count == 0) return;
                        if (!File.Exists(selectedPaths[0])) return;

                        _config.XivLauncherPath = selectedPaths[0];
                        _configSync.Save();
                    }
                );
            }

            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Undo, "##ReseXivLaunchFolderBtn", "Reset to Default")) {
                _config.XivLauncherPath = XivLauncherManager.GetDefaultLauncherPath();
                _configSync.Save();
            }

            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.FolderOpen, "##OpenXivLaunchFolderBtn", "Open Launcher Folder")) {
                WindowsApi.OpenFolder(Path.GetDirectoryName(_config.XivLauncherPath));
            }

            ImGui.Text("Delay between launches (seconds):");
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X * 0.4f);
            var delaySeconds = _config.XivLaunchDelaySeconds;
            if (ImGui.DragInt("##XivLaunchDelay", ref delaySeconds, 1, 0, 120)) {
                _config.XivLaunchDelaySeconds = Math.Clamp(delaySeconds, 0, 120);
            }
            if (ImGui.IsItemDeactivatedAfterEdit()) {
                _configSync.Save();
            }
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
                _config.XivLaunchDelaySeconds = 20;
                _configSync.Save();
            }
            ImUi.ToolTip("Right-click to reset");
        }
    }
}
