using System;
using System.IO;

using Dalamud.Interface.ImGuiNotification;

namespace MasterOfPuppets.Formations;

internal sealed class FormationManager {
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;

    public FormationManager(Configuration config, ConfigSync configSync) {
        _config = config;
        _configSync = configSync;
    }

    public void BackupFormations() {
        try {
            var dateNow = DateTime.Now.ToString("yyyy-MM-dd_HHmmss");
            var exportFileName = $"mop-formation-backup-{dateNow}.json";
            string filePath = Path.Combine(DalamudApi.PluginInterface.ConfigDirectory.FullName, exportFileName);

            JsonFile.Save(filePath, _config.Formations);
            DalamudApi.ShowNotification($"Formation backup success: {exportFileName}", NotificationType.Success, 5000);
        } catch (Exception e) {
            DalamudApi.PluginLog.Warning(e, "Error while backing up formations");
            DalamudApi.ShowNotification("Error while backing up formations", NotificationType.Error, 5000);
        }
    }

    public BardToolboxFormationImportResult ImportBardToolboxConfigFromFile(
        string filePath,
        MacroImportMode importMode,
        bool includeCharacters,
        bool backupBeforeImport) {
        try {
            if (backupBeforeImport)
                BackupFormations();

            var json = JsonFile.ReadAllTextShared(filePath);
            var import = BardToolboxFormationImporter.ParseConfigJson(json);
            var result = BardToolboxFormationImporter.ImportInto(
                _config.Formations,
                _config.Characters,
                import,
                importMode,
                includeCharacters);

            _configSync.Save();
            DalamudApi.ShowNotification(
                $"Imported {result.FormationsImported} formations, {result.PointsImported} points",
                NotificationType.Success,
                5000);
            return result;
        } catch (Exception e) {
            DalamudApi.PluginLog.Error(e, "Error while importing BardToolbox formations");
            DalamudApi.ShowNotification("Error while importing BardToolbox formations", NotificationType.Error, 5000);
            return new BardToolboxFormationImportResult(0, 0, 0, 0);
        }
    }
}
