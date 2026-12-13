using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Utility;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

/// <summary>
/// Export to a file, import from a file (with a preview of what changes before confirming) and the macro backups
/// (list, restore, delete, how many to keep).
/// </summary>
internal class MacroImportExportWindow : ThemedWindow {
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly FileDialogService _fileDialogService;
    private readonly MacroManager _macroManager;
    private FileDialogManager FileDialogManager => _fileDialogService.FileDialogManager;

    private readonly ImUi.Dialog _dialog = new("##MacroImportExportDialog");
    private MacroImportPreview? _importPreview;

    private static readonly Dictionary<MacroImportMode, string> ImportModeHelp = new() {
        [MacroImportMode.AppendAll] = "Adds every macro from the file. Names you already have get \" (copy)\".",
        [MacroImportMode.AppendNew] = "Adds only the macros whose name you do not have. The others are skipped.",
        [MacroImportMode.Merge] = "Adds new macros and replaces the ones with the same name.",
        [MacroImportMode.ReplaceExisting] = "Replaces the macros with the same name. New macros are skipped.",
        [MacroImportMode.OverwriteAll] = "Deletes ALL your macros and keeps only the ones in the file.",
    };

    public MacroImportExportWindow(Configuration config, ConfigSync configSync, FileDialogService fileDialogService, MacroManager macroManager) : base($"{Language.MacroImportExportTitle}###MopMacroImportExportWindow") {
        _config = config;
        _configSync = configSync;
        _fileDialogService = fileDialogService;
        _macroManager = macroManager;

        Size = ImGuiHelpers.ScaledVector2(460, 640);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw() {
        _dialog.Draw();

        DrawExport();
        DrawImport();
        DrawBackups();
    }

    private string ExportFolder => _config.MacroExportPath.IsNullOrEmpty() || !Directory.Exists(_config.MacroExportPath)
        ? DalamudApi.PluginInterface.ConfigDirectory.FullName
        : _config.MacroExportPath;

    #region Export

    private void DrawExport() {
        using var card = ImUi.Card("Export", FontAwesomeIcon.FileExport);

        ImUi.TextMuted("Folder");
        ImGui.TextUnformatted(ExportFolder.EllipsisPath(50));
        ImUi.ToolTip(ExportFolder);

        if (ImUi.IconButton(FontAwesomeIcon.Folder, "##SetExportFolderBtn", "Choose the export folder")) {
            FileDialogManager.OpenFolderDialog(
                title: "Select Folder",
                startPath: ExportFolder,
                callback: (result, selectedPath) => {
                    if (!result || !Directory.Exists(selectedPath)) return;
                    _config.MacroExportPath = selectedPath;
                    _configSync.Save();
                });
        }
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.FolderOpen, "##OpenExportFolderBtn", "Open the export folder"))
            WindowsApi.OpenFolder(ExportFolder);
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Undo, "##ResetExportFolderBtn", "Reset to the plugin config folder")) {
            _config.MacroExportPath = DalamudApi.PluginInterface.ConfigDirectory.FullName;
            _configSync.Save();
        }

        var includeCidOnExport = _config.IncludeCidOnExport;
        if (ImGui.Checkbox("Include characters (CIDs)##IncludeCidOnExport", ref includeCidOnExport)) {
            _config.IncludeCidOnExport = includeCidOnExport;
            _configSync.Save();
        }
        ImUi.HelpMarker("Turn off to share macros without your characters.");

        ImGui.Spacing();
        if (ImUi.ButtonStyled($"Export all ({_macroManager.GetMacrosCount()})##ExportAll", ImUiTone.Primary))
            SaveExportFile(selectedOnly: false);

        ImGui.SameLine();
        var selectedCount = _macroManager.SelectedCount;
        using (ImRaii.Disabled(selectedCount == 0)) {
            if (ImUi.ButtonStyled($"Export selected ({selectedCount})##ExportSelected", ImUiTone.Primary))
                SaveExportFile(selectedOnly: true);
        }
        if (selectedCount == 0)
            ImUi.ToolTip("Select macros on the Macros page first");
    }

    private void SaveExportFile(bool selectedOnly) {
        var fileName = $"mop-macro-export-{DateTime.Now:yyyy-MM-dd_HHmmss}.json";
        FileDialogManager.SaveFileDialog("Export", ".json", fileName, ".json", (result, selectedPath) => {
            if (!result) return;

            if (selectedOnly) _macroManager.ExportSelectedMacrosToFile(selectedPath, _config.IncludeCidOnExport);
            else _macroManager.ExportMacrosToFile(selectedPath, _config.IncludeCidOnExport);

            _config.MacroExportPath = Path.GetDirectoryName(selectedPath) ?? _config.MacroExportPath;
            _configSync.Save();
        }, ExportFolder);
    }

    #endregion

    #region Import

    private void DrawImport() {
        using var card = ImUi.Card("Import", FontAwesomeIcon.FileImport);

        ImUi.TextMuted("Mode");
        var mode = _config.MacroImportMode;
        ImGui.SetNextItemWidth(-1);
        if (ImUi.EnumCombo("##MacroImportMode", ref mode)) {
            _config.MacroImportMode = mode;
            _configSync.Save();
            _importPreview = null; // computed for the other mode
        }
        using (ImRaii.PushColor(ImGuiCol.Text, Style.Colors.Red, mode == MacroImportMode.OverwriteAll))
            ImGui.TextWrapped(ImportModeHelp[mode]);

        var includeCidOnImport = _config.IncludeCidOnImport;
        if (ImGui.Checkbox("Use characters (CIDs) from the file##IncludeCidOnImport", ref includeCidOnImport)) {
            _config.IncludeCidOnImport = includeCidOnImport;
            _configSync.Save();
            _importPreview = null;
        }
        ImUi.HelpMarker("Off: only commands and actions are imported, without character assignments.");

        var backupBeforeImport = _config.BackupBeforeImport;
        if (ImGui.Checkbox("Back up my macros before importing", ref backupBeforeImport)) {
            _config.BackupBeforeImport = backupBeforeImport;
            _configSync.Save();
        }
        ImUi.HelpMarker("The import stops if the backup fails.");

        ImGui.Spacing();
        if (ImUi.ButtonStyled("Choose file...##ImportFile", ImUiTone.Primary)) {
            FileDialogManager.OpenFileDialog(
                title: "Import",
                filters: ".json",
                startPath: ExportFolder,
                selectionCountMax: 1,
                callback: (result, selectedPaths) => {
                    if (!result || selectedPaths.Count == 0 || !File.Exists(selectedPaths[0])) return;
                    _importPreview = _macroManager.PreviewImport(selectedPaths[0], _config.MacroImportMode, _config.IncludeCidOnImport);
                });
        }

        if (_importPreview != null)
            DrawImportPreview(_importPreview);
    }

    private void DrawImportPreview(MacroImportPreview preview) {
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.TextUnformatted($"{Path.GetFileName(preview.FilePath)}  ·  {preview.IncomingCount} macro(s)  ·  {preview.Mode}");

        DrawNameList("Added", preview.Added, ImUiTone.Success);
        DrawNameList("Replaced", preview.Replaced, ImUiTone.Warning);
        DrawNameList("Removed", preview.Removed, ImUiTone.Danger);
        DrawNameList("Skipped", preview.Skipped, ImUiTone.Default);

        ImGui.Spacing();
        if (!preview.ChangesAnything) {
            ImUi.TextMuted("This import changes nothing.");
            if (ImGui.Button("Close##CloseImportPreview")) _importPreview = null;
            return;
        }

        var overwrite = preview.Mode == MacroImportMode.OverwriteAll;
        if (ImUi.ButtonStyled(overwrite ? "Delete my macros and import##ConfirmImport" : "Import##ConfirmImport",
                overwrite ? ImUiTone.Danger : ImUiTone.Success)) {
            if (overwrite) {
                _dialog.Confirm("Overwrite all macros",
                    $"All your {_macroManager.GetMacrosCount()} macros will be deleted and replaced by the {preview.IncomingCount} in the file." +
                    (_config.BackupBeforeImport ? "\nA backup is made first." : "\nNo backup will be made (the option is off)."),
                    "Overwrite", () => RunImport(preview), ImUiTone.Danger);
            } else {
                RunImport(preview);
            }
        }
        ImGui.SameLine();
        if (ImGui.Button("Cancel##CancelImport")) _importPreview = null;
    }

    private void RunImport(MacroImportPreview preview) {
        if (_macroManager.ApplyImport(preview, _config.BackupBeforeImport))
            _importPreview = null;
    }

    private static void DrawNameList(string label, List<string> names, ImUiTone tone) {
        if (names.Count == 0) return;
        ImUi.CountBadge(names.Count, tone);
        ImGui.SameLine();
        if (ImUi.Section($"{label}##Import{label}", defaultOpen: names.Count <= 5)) {
            foreach (var name in names.Take(100))
                ImGui.BulletText(name);
            if (names.Count > 100)
                ImUi.TextMuted($"... and {names.Count - 100} more");
        }
    }

    #endregion

    #region Backups

    private void DrawBackups() {
        var backups = _macroManager.GetBackups();
        using var card = ImUi.Card("Backups", FontAwesomeIcon.FileArchive, trailing: $"{backups.Count}");

        if (ImUi.ButtonStyled("Back up now##BackupNow", ImUiTone.Primary))
            _macroManager.BackupMacros();
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.FolderOpen, "##OpenBackupFolder", "Open the backup folder"))
            WindowsApi.OpenFolder(MacroManager.BackupDirectory);
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Sync, "##RefreshBackups", "Refresh the list"))
            _macroManager.InvalidateBackups();

        ImGui.SameLine();
        var keep = _config.MacroBackupKeep;
        ImGui.SetNextItemWidth(90 * ImGuiHelpers.GlobalScale);
        if (ImGui.InputInt("Keep##MacroBackupKeep", ref keep, 1, 5)) {
            _config.MacroBackupKeep = Math.Max(0, keep);
            _configSync.Save();
        }
        ImUi.HelpMarker("How many backups to keep. The oldest are deleted after each new backup. 0 keeps all.");

        if (backups.Count == 0) {
            ImUi.TextMuted("No backup yet.");
            return;
        }

        var tableHeight = Math.Min(backups.Count, 8) * ImGui.GetFrameHeightWithSpacing() + ImGui.GetFrameHeight();
        using var table = ImRaii.Table("##MacroBackups", 4,
            ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.NoSavedSettings,
            new System.Numerics.Vector2(-1, tableHeight));
        if (!table) return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Date", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Macros", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("Size", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("##Actions", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableHeadersRow();

        foreach (var backup in backups) {
            using var id = ImRaii.PushId(backup.FileName);
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(backup.CreatedLocal.ToString("yyyy-MM-dd HH:mm:ss"));
            ImUi.ToolTip(backup.FileName);

            ImGui.TableNextColumn();
            ImGui.TextUnformatted(backup.MacroCount?.ToString() ?? "?");

            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{backup.SizeBytes / 1024.0:0.#} KB");

            ImGui.TableNextColumn();
            if (ImUi.IconButton(FontAwesomeIcon.UndoAlt, "##Restore", "Restore: replaces all your macros with this backup")) {
                _dialog.Confirm("Restore backup",
                    $"Replace your {_macroManager.GetMacrosCount()} macros with the {backup.MacroCount?.ToString() ?? "?"} of {backup.CreatedLocal:yyyy-MM-dd HH:mm}?\n" +
                    "Your current macros are backed up first.",
                    "Restore", () => _macroManager.RestoreBackup(backup.FilePath), ImUiTone.Warning);
            }
            ImGui.SameLine();
            if (ImUi.IconButtonStyled(FontAwesomeIcon.Trash, ImUiTone.Danger, "##Delete", "Delete this backup")) {
                _dialog.Confirm("Delete backup", $"Delete the backup of {backup.CreatedLocal:yyyy-MM-dd HH:mm:ss}?",
                    "Delete", () => _macroManager.DeleteBackup(backup.FilePath), ImUiTone.Danger);
            }
        }
    }

    #endregion
}
