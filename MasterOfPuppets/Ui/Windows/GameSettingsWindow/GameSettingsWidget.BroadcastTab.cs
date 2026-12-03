using Dalamud.Bindings.ImGui;

namespace MasterOfPuppets;

public partial class GameSettingsWidget {

    private void DrawBroadcastTab() {
        ImGui.Text("Game Settings Broadcast");
        ImUi.HelpMarker("Broadcast changes for all clients");
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.Text("Object Quantity Limit");
        if (ImUi.EnumCombo("##GscBcastObjectQuantity", ref _objectQuantityType)) {
            Plugin.IpcProvider.SetGameSettingsObjectQuantity(_objectQuantityType);
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.Text("Keep game pad enabled when client is inactive");
        ImGui.Spacing();
        if (ImUi.ButtonStyled("Enable##GscAlwaysInputEnable",
                ImUiTone.Success)) {
            Plugin.IpcProvider.SetGameSettingsAlwaysInput(1);
        }
        ImGui.SameLine();
        if (ImUi.ButtonStyled("Disable##GscAlwaysInputDisable",
                ImUiTone.Danger)) {
            Plugin.IpcProvider.SetGameSettingsAlwaysInput(0);
        }
    }
}
