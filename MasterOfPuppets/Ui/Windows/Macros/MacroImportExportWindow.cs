using System;
using System.IO;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Utility;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

internal class MacroImportExportWindow : ThemedWindow {
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly FileDialogService _fileDialogService;
    private readonly MacroManager _macroManager;
    private FileDialogManager FileDialogManager => _fileDialogService.FileDialogManager;

    public MacroImportExportWindow(Configuration config, ConfigSync configSync, FileDialogService fileDialogService, MacroManager macroManager) : base($"{Language.MacroImportExportTitle}###MacroImportExportWindow") {
        _config = config;
        _configSync = configSync;
        _fileDialogService = fileDialogService;
        _macroManager = macroManager;

        Size = ImGuiHelpers.ScaledVector2(350, 320);
        SizeCondition = ImGuiCond.FirstUseEver;
        // SizeCondition = ImGuiCond.Always;
        // Flags = ImGuiWindowFlags.NoResize;
    }

    public override void Draw() {
        using (ImUi.GroupPanel("Macro Export")) {
            ImGui.Text("Export Directory:");
            ImGui.Text(_config.MacroExportPath.EllipsisPath(50));

            ImGui.SameLine();
            ImGuiHelpers.ScaledDummy(5);

            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Folder, "##SetExportFolderBtn", "Set Export Folder")) {
                FileDialogManager.OpenFolderDialog(
                    title: "Select Folder",
                    startPath: _config.MacroExportPath,
                    callback: (result, selectedPath) => {
                        if (!result) return;
                        if (!Path.Exists(_config.MacroExportPath)) return;
                        _config.MacroExportPath = selectedPath;
                        _configSync.Save();
                    });
            }

            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Undo, "##ReseExportFolderBtn", "Reset")) {
                _config.MacroExportPath = DalamudApi.PluginInterface.ConfigDirectory.FullName;
                _configSync.Save();
            }

            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.FolderOpen, "##OpenExportFolderBtn", "Open Export Folder")) {
                WindowsApi.OpenFolder(_config.MacroExportPath);
            }

            var includeCidOnExport = _config.IncludeCidOnExport;
            if (ImGui.Checkbox("Include CIDs##IncludeCidOnExport", ref includeCidOnExport)) {
                _config.IncludeCidOnExport = includeCidOnExport;
                _configSync.Save();
            }
            ImUi.HelpMarker("""
        Include assigned characters cids data in the exported file
        (disable if you want to share the macro with someone without your character data)
        """);

            ImGui.Spacing();
            ImGui.Spacing();
            ImGui.Spacing();
            ImGui.Spacing();

            using (ImRaii.PushColor(ImGuiCol.Button, Style.Components.ButtonBlueNormal)
            .Push(ImGuiCol.ButtonHovered, Style.Components.ButtonBlueHovered)
            .Push(ImGuiCol.ButtonActive, Style.Components.ButtonBlueActive)) {
                if (ImGui.Button("Export All Macros")) {
                    var exportFolder = _config.MacroExportPath.IsNullOrEmpty() ?
                                DalamudApi.PluginInterface.ConfigDirectory.FullName : _config.MacroExportPath;

                    var dateNow = DateTime.Now.ToString("yyyy-MM-dd_HHmmss");
                    var exportFileName = $"mop-macro-export-{dateNow}.json";

                    FileDialogManager.SaveFileDialog("Export", ".json", exportFileName, ".json", (result, selectedPath) => {
                        if (!result) return;

                        _macroManager.ExportMacrosToFile(selectedPath, _config.IncludeCidOnExport);

                        _config.MacroExportPath = Path.GetDirectoryName(selectedPath);
                        _configSync.Save();
                    }, exportFolder);
                    // ImGui.SetNextWindowFocus();
                }
            }

            ImGui.SameLine();
            ImGuiHelpers.ScaledDummy(10);

            ImGui.SameLine();
            using (ImRaii.PushColor(ImGuiCol.Button, Style.Components.ButtonBlueNormal)
            .Push(ImGuiCol.ButtonHovered, Style.Components.ButtonBlueHovered)
            .Push(ImGuiCol.ButtonActive, Style.Components.ButtonBlueActive)) {
                if (ImGui.Button("Export Selected Macros")) {
                    if (_macroManager.SelectedMacrosIndexes.Count == 0) {
                        Chat.PrintError("No macros selected to export");
                        return;
                    }

                    var exportFolder = _config.MacroExportPath.IsNullOrEmpty() ?
                                DalamudApi.PluginInterface.ConfigDirectory.FullName : _config.MacroExportPath;

                    var dateNow = DateTime.Now.ToString("yyyy-MM-dd_HHmmss");
                    var exportFileName = $"mop-macro-export-{dateNow}.json";

                    FileDialogManager.SaveFileDialog("Export", ".json", exportFileName, ".json", (result, selectedPath) => {
                        if (!result) return;

                        _macroManager.ExportSelectedMacrosToFile(selectedPath, _config.IncludeCidOnExport);

                        _config.MacroExportPath = Path.GetDirectoryName(selectedPath);
                        _configSync.Save();
                    }, exportFolder);
                }
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();
        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.GroupPanel("Macro Import")) {
            ImGui.Text("Import Mode:");
            var macroImportMode = _config.MacroImportMode;
            if (ImUi.EnumCombo("##MacroImportMode", ref macroImportMode)) {
                _config.MacroImportMode = macroImportMode;
                _configSync.Save();
            }
            ImUi.HelpMarker("""
        AppendAll:
            Imports all macros from the source.
            Macros with the same name will be duplicated with appended (copy) in the name.

        AppendNew:
            Imports only macros that don't already exist in your list.
            Macros with the same name are ignored.

        Merge:
            Adds new macros (those with names not in your list) and replaces existing ones with the same name.

        ReplaceExisting:
            Replaces macros in your list that have the same name, but ignores any new ones from the import source.

        OverwriteAll:
            Deletes all your current macros and imports everything from the import source.
        """);

            ImGui.Spacing();
            ImGui.Spacing();

            var includeCidOnImport = _config.IncludeCidOnImport;
            if (ImGui.Checkbox("Use CIDs##IncludeCidOnImport", ref includeCidOnImport)) {
                _config.IncludeCidOnImport = includeCidOnImport;
                _configSync.Save();
            }
            ImUi.HelpMarker("""
        Import macros with assigned characters cids data
        (if disabled only commands and actions will be imported)
        """);

            ImGui.Spacing();
            ImGui.Spacing();

            var backupBeforeImport = _config.BackupBeforeImport;
            if (ImGui.Checkbox("Backup before import", ref backupBeforeImport)) {
                _config.BackupBeforeImport = backupBeforeImport;
                _configSync.Save();
            }
            ImUi.HelpMarker("""
        Auto create a backup file with your current macros before import process
        """);

            ImGui.Spacing();
            ImGui.Spacing();
            ImGui.Spacing();
            ImGui.Spacing();

            using (ImRaii.PushColor(ImGuiCol.Button, Style.Components.ButtonBlueNormal)
            .Push(ImGuiCol.ButtonHovered, Style.Components.ButtonBlueHovered)
            .Push(ImGuiCol.ButtonActive, Style.Components.ButtonBlueActive)) {
                if (ImGui.Button("Import File")) {
                    FileDialogManager.OpenFileDialog(
                        title: "Import",
                        filters: ".json",
                        startPath: _config.MacroExportPath,
                        selectionCountMax: 1,
                        callback: (result, selectedPaths) => {
                            if (!result || selectedPaths.Count == 0) return;
                            if (!File.Exists(selectedPaths[0])) return;

                            _macroManager.ImportMacrosFromFile(selectedPaths[0], _config.MacroImportMode, _config.IncludeCidOnImport, backupBeforeImport);
                        }
                    );
                }
            }
        }
    }
}


