using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    public void RunMacro(int macroIndex, Dictionary<string, string>? inlineVars = null, bool includeSelf = true) {
        DalamudApi.PluginLog.Debug($"[Run Macro] {macroIndex + 1}");
        var originVars = AddMacroOriginVariables(inlineVars);
        if (originVars.Count > 0) {
            var varsToken = "-var=" + string.Join(";", originVars.Select(kv => $"${kv.Key}={FormatInlineVarValue(kv.Value)}"));
            BroadCast(IpcMessage.Create(IpcMessageType.RunMacro, macroIndex.ToString(), varsToken).Serialize(), includeSelf);
        } else {
            BroadCast(IpcMessage.Create(IpcMessageType.RunMacro, macroIndex.ToString()).Serialize(), includeSelf);
        }
    }

    private static Dictionary<string, string> AddMacroOriginVariables(Dictionary<string, string>? inlineVars) {
        var result = inlineVars == null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(inlineVars, StringComparer.OrdinalIgnoreCase);
        var runtime = MacroRuntimeVariables.FromCurrentGameState();
        result["mop_origin"] = runtime.MopOrigin;
        result["mop_origin_name"] = runtime.MopOriginName;
        result["mop_origin_target"] = runtime.MopOriginTarget;
        result["mop_origin_ftarget"] = runtime.MopOriginFocusTarget;
        return result;
    }

    private static string FormatInlineVarValue(string value) =>
        string.IsNullOrEmpty(value) ? "\"\"" : value;

    public void UpdateMacroVariables(IReadOnlyDictionary<string, string> variables) {
        if (variables.Count == 0)
            return;

        var varsToken = "-var=" + string.Join(";", variables.Select(kv => $"${kv.Key}={FormatInlineVarValue(kv.Value)}"));
        BroadCast(IpcMessage.Create(IpcMessageType.UpdateMacroVariables, varsToken).Serialize(), includeSelf: true);
    }

    public void EnqueueMacroActions(string textCommand, bool includeSelf) {
        BroadCast(IpcMessage.Create(IpcMessageType.EnqueueMacroActions, textCommand).Serialize(), includeSelf);
    }

    public void EnqueueCharacterMacroActions(string textCommand, string characterName) {
        BroadCast(IpcMessage.Create(IpcMessageType.EnqueueCharacterMacroActions, textCommand, characterName).Serialize(), includeSelf: true);
    }

    public void EnqueueGroupMacroActions(string textCommand, string groupName) {
        BroadCast(IpcMessage.Create(IpcMessageType.EnqueueGroupMacroActions, textCommand, groupName).Serialize(), includeSelf: true);
    }

    public void StopAllExecution() {
        BroadCast(IpcMessage.Create(IpcMessageType.StopAllExecution).Serialize(), includeSelf: true);
    }

    public void StopMacroExecution() {
        BroadCast(IpcMessage.Create(IpcMessageType.StopMacroExecution).Serialize(), includeSelf: true);
    }

    public void PauseMacroExecution() {
        BroadCast(IpcMessage.Create(IpcMessageType.PauseMacroExecution).Serialize(), includeSelf: true);
    }

    public void ResumeMacroExecution() {
        BroadCast(IpcMessage.Create(IpcMessageType.ResumeMacroExecution).Serialize(), includeSelf: true);
    }
}
