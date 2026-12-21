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
            if (ImGui.Checkbox(Language.SettingsWindowSyncClients, ref syncClients)) {
                _config.SyncClients = syncClients;
                _configSync.Save();
            }
            ImUi.HelpMarker("Allow actions to be executed in broadcast to all clients");

            var saveConfigAfterSync = _config.SaveConfigAfterSync;
            if (ImGui.Checkbox(Language.SettingsWindowSaveConfigAfterSync, ref saveConfigAfterSync)) {
                _config.SaveConfigAfterSync = saveConfigAfterSync;
                _configSync.Save();
            }
            ImUi.HelpMarker("Enable for accounts with individual config file");

            ImGui.SameLine(ImUi.GetWindowContentRegionWidth() - ImGui.GetFrameHeightWithSpacing() - ImUi.CalcIconSize(FontAwesomeIcon.ExchangeAlt).X);
            if (ImUi.IconButtonStyled(FontAwesomeIcon.ExchangeAlt, ImUiTone.Success, "##BtnSyncConfigNow", Language.SettingsWindowSyncConfigNow))
                _configSync.SyncNow();
        }

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.Card("Plugin Window", FontAwesomeIcon.WindowMaximize)) {
            var openOnStartup = _config.OpenOnStartup;
            if (ImGui.Checkbox(Language.SettingsWindowOpenOnStartup, ref openOnStartup)) {
                _config.OpenOnStartup = openOnStartup;
                _configSync.Save();
            }

            var openOnLogin = _config.OpenOnLogin;
            if (ImGui.Checkbox(Language.SettingsWindowOpenLogin, ref openOnLogin)) {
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
