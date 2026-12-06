using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Ipc;
using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

internal class MacroQueueWindow : ThemedWindow {
    private readonly IpcProvider _ipcProvider;
    private readonly MacroHandler _macroHandler;

    private readonly record struct QueueControls(bool IsPaused, Action OnPause, Action OnResume, Action OnStop);

    public MacroQueueWindow(IpcProvider ipcProvider, MacroHandler macroHandler) : base($"{Language.MacroQueueTitle}###MacroQueueWindow") {
        _ipcProvider = ipcProvider;
        _macroHandler = macroHandler;

        Size = ImGuiHelpers.ScaledVector2(660, 360);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw() {
        bool isPaused = _macroHandler.IsPaused;

        if (isPaused) {
            if (ImUi.IconButton(FontAwesomeIcon.Play, "##ResumeMacroExecutionQueueBtn", "Resume"))
                _ipcProvider.ResumeMacroExecution();
        } else {
            if (ImUi.IconButton(FontAwesomeIcon.Pause, "##PauseMacroExecutionQueueBtn", "Pause"))
                _ipcProvider.PauseMacroExecution();
        }

        ImGui.SameLine();
        if (ImUi.IconButtonStyled(FontAwesomeIcon.Stop, ImUiTone.Danger, "##StopMacroExecutionQueueBtn", Language.StopMacroExecutionBtn)) {
            _ipcProvider.StopMacroExecution();
            DalamudApi.ShowNotification("Macro execution queue stopped", NotificationType.Info, 3000);
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        // Snapshot for thread safety
        var macroPending = _macroHandler.MacroPendingQueue.ToList();
        var macroCurrentId = _macroHandler.MacroCurrentId;
        var macroActions = _macroHandler.MacroCurrentActions.ToList();
        var macroIndex = _macroHandler.MacroCurrentIndex;

        var loopPending = _macroHandler.LoopPendingQueue.ToList();
        var loopCurrentId = _macroHandler.LoopCurrentId;
        var loopActions = _macroHandler.LoopCurrentActions.ToList();
        var loopIndex = _macroHandler.LoopCurrentIndex;

        DrawQueuePanel(
            label: "Macro Queue",
            pendingMacros: macroPending, currentMacroId: macroCurrentId,
            currentActions: macroActions, currentIndex: macroIndex,
            controls: new QueueControls(
                _macroHandler.IsMacroQueuePaused,
                _macroHandler.PauseMacroQueue,
                _macroHandler.ResumeMacroQueue,
                _macroHandler.StopMacroQueue),
            childId: "##MacroQueuePane");

        ImGui.SameLine();

        DrawQueuePanel(
            label: "Loop Queue",
            pendingMacros: loopPending, currentMacroId: loopCurrentId,
            currentActions: loopActions, currentIndex: loopIndex,
            controls: new QueueControls(
                _macroHandler.IsLoopQueuePaused,
                _macroHandler.PauseLoopQueue,
                _macroHandler.ResumeLoopQueue,
                _macroHandler.StopLoopQueue),
            childId: "##LoopQueuePane");
    }

    private static void DrawQueuePanel(
        string label,
        List<string> pendingMacros,
        string? currentMacroId,
        List<string> currentActions,
        int currentIndex,
        QueueControls controls,
        string childId) {

        ImGui.BeginChild(childId, ImGuiHelpers.ScaledVector2(316, 280));

        // Controls row
        if (controls.IsPaused) {
            if (ImUi.IconButton(FontAwesomeIcon.Play, $"##Resume{childId}", "Resume"))
                controls.OnResume();
        } else {
            if (ImUi.IconButton(FontAwesomeIcon.Pause, $"##Pause{childId}", "Pause"))
                controls.OnPause();
        }
        ImGui.SameLine();
        if (ImUi.IconButtonStyled(FontAwesomeIcon.Stop, ImUiTone.Danger, $"##Stop{childId}", "Stop"))
            controls.OnStop();
        ImGui.SameLine();
        ImGui.Text(label);

        float subHeight = ImGuiHelpers.GlobalScale * 235f;

        // Left: pending macro names
        ImGui.BeginChild($"##Pending{childId}", new Vector2(ImGuiHelpers.GlobalScale * 110f, subHeight));
        ImGui.TextDisabled($"Queue ({pendingMacros.Count})");
        if (ImGui.BeginListBox($"##PendingList{childId}", new Vector2(-1, -1))) {
            if (pendingMacros.Count == 0) {
                ImGui.TextDisabled("-");
            } else {
                for (int i = 0; i < pendingMacros.Count; i++)
                    ImGui.Selectable($"{pendingMacros[i]}##{childId}_pm{i}");
            }
            ImGui.EndListBox();
        }
        ImGui.EndChild();

        ImGui.SameLine(0, ImGuiHelpers.GlobalScale * 4f);

        // Right: current macro actions
        ImGui.BeginChild($"##Actions{childId}", new Vector2(0, subHeight));
        string rightHeader = currentMacroId != null
            ? $"{currentMacroId} [{Math.Max(currentIndex + 1, 0)}/{currentActions.Count}]"
            : "Idle";
        ImGui.TextDisabled(rightHeader);
        if (ImGui.BeginListBox($"##ActionsList{childId}", new Vector2(-1, -1))) {
            if (currentActions.Count == 0) {
                ImGui.TextDisabled("No actions");
            } else {
                for (int i = 0; i < currentActions.Count; i++) {
                    bool isActive = i == currentIndex;
                    using (ImRaii.PushColor(ImGuiCol.Text, Style.Colors.Green, isActive))
                        ImGui.Selectable($"[{i + 1:000}] {currentActions[i]}##{childId}_a{i}", isActive);
                    if (isActive)
                        ImGui.SetScrollHereY(0.5f);
                }
            }
            ImGui.EndListBox();
        }
        ImGui.EndChild();

        ImGui.EndChild();
    }
}
