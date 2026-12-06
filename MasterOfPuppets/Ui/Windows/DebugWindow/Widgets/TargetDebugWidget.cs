using Dalamud.Bindings.ImGui;

using MasterOfPuppets.Ipc;

namespace MasterOfPuppets.Debug;

internal sealed class TargetDebugWidget : Widget {
    private static string _targetName = string.Empty;

    private IpcProvider IpcProvider { get; }

    public TargetDebugWidget(IpcProvider ipcProvider) {
        IpcProvider = ipcProvider;
    }

    public override void Draw() {
        ImGui.InputTextWithHint("##TargetNameDebugInput", "Target name", ref _targetName, 255, ImGuiInputTextFlags.AutoSelectAll);
        ImGui.SameLine();
        if (ImGui.Button("Target")) {
            GameTargetManager.TargetObject(_targetName);
        }

        ImGui.SameLine();
        if (ImGui.Button("Target Clear")) {
            GameTargetManager.TargetClear();
        }

        if (ImGui.Button("Target Clear Broadcast")) {
            IpcProvider.ExecuteTargetClear();
        }

        if (ImGui.Button("Target My Target")) {
            IpcProvider.ExecuteTargetMyTarget();
        }

        if (ImGui.Button("Target My Minion")) {
            GameTargetManager.TargetMyMinion();
        }

        ImGui.Separator();

        var target = DalamudApi.ObjectTable.LocalPlayer.TargetObject;
        if (target != null) {
            ImGui.Text($"ObjectKind: {target.ObjectKind}");
            ImGui.Text($"Name: {target.Name}");
            ImGui.Text($"GameObjectId: {target.GameObjectId}");
            ImGui.Text($"BaseId: {target.BaseId}");
            ImGui.Text($"EntityId: {target.EntityId}");
            ImGui.Text($"IsTargetable: {target.IsTargetable}");
            ImGui.Text($"Position: {target.Position}");
            ImGui.Text($"Rotation: {target.Rotation}");
            ImGui.Text($"Address: {target.Address}");
        }
    }
}

