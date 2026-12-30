using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

internal class GeneralSettingsWidget : Widget {
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;

    public GeneralSettingsWidget(Configuration config, ConfigSync configSync) {
        _config = config;
        _configSync = configSync;
    }

    public override void Draw() {
        using (ImUi.Card(Language.SettingsGeneralTab, FontAwesomeIcon.Cog)) {
            var syncClients = _config.SyncClients;
            if (ImUi.SettingToggle(Language.SettingsWindowSyncClients, ref syncClients,
                    "Allow actions to be executed in broadcast to all clients",
                    action: new ImUiSettingAction(FontAwesomeIcon.ExchangeAlt, Language.SettingsWindowSyncConfigNow, _configSync.SyncNow, ImUiTone.Success))) {
                _config.SyncClients = syncClients;
                _configSync.Save();
            }

            var saveConfigAfterSync = _config.SaveConfigAfterSync;
            if (ImUi.SettingToggle(Language.SettingsWindowSaveConfigAfterSync, ref saveConfigAfterSync, "Enable for accounts with individual config file")) {
                _config.SaveConfigAfterSync = saveConfigAfterSync;
                _configSync.Save();
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.Card("Plugin Window", FontAwesomeIcon.WindowMaximize)) {
            var openOnStartup = _config.OpenOnStartup;
            if (ImUi.SettingToggle(Language.SettingsWindowOpenOnStartup, ref openOnStartup)) {
                _config.OpenOnStartup = openOnStartup;
                _configSync.Save();
            }

            var openOnLogin = _config.OpenOnLogin;
            if (ImUi.SettingToggle(Language.SettingsWindowOpenLogin, ref openOnLogin)) {
                _config.OpenOnLogin = openOnLogin;
                _configSync.Save();
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.Spacing();

        if (ImGui.Button(Language.OpenPluginFolder)) {
            WindowsApi.OpenFolder(DalamudApi.PluginInterface.ConfigDirectory.FullName);
        }

        ImGui.SameLine();
        ImGuiHelpers.ScaledDummy(0, 20);
        ImGui.SameLine();

        if (ImGui.Button(Language.OpenPluginConfigFile)) {
            WindowsApi.OpenFile(DalamudApi.PluginInterface.ConfigFile.FullName);
        }

    }
}
