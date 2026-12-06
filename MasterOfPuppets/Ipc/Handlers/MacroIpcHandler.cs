using System;
using System.Linq;

using MasterOfPuppets.Movement;
using MasterOfPuppets.Util;

namespace MasterOfPuppets.Ipc;

/// <summary>Applies the macro messages: running, queueing and stopping macros and their variables.</summary>
[AutoConstruct]
internal sealed partial class MacroIpcHandler : IIpcHandler {
    private readonly MacroHandler _macroHandler;
    private readonly Configuration _config;
    private readonly MovementControl _movementControl;

    [IpcHandle(IpcMessageType.UpdateMacroVariables)]
    private void HandleUpdateMacroVariables(IpcMessage message) {
        if (message.StringData is not { Length: > 0 })
            return;

        var variables = ArgumentParser.ParseInlineVars(message.StringData[0]);
        if (variables.Count > 0)
            _macroHandler.UpdateActiveMacroVariables(variables);
    }

    [IpcHandle(IpcMessageType.RunMacro)]
    private void HandleRunMacro(IpcMessage message) {
        if (message.StringData is not { Length: > 0 } || !int.TryParse(message.StringData[0], out int macroIndex))
            return;
        var inlineVars = message.StringData.Length > 1
            ? ArgumentParser.ParseInlineVars(message.StringData[1])
            : null;
        _macroHandler.ExecuteMacro(macroIndex, inlineVars);
    }

    [IpcHandle(IpcMessageType.EnqueueMacroActions)]
    private void HandleEnqueueMacroActions(IpcMessage message) {
        _macroHandler.EnqueueMacroActions("#mop-inline-macro", actions: [message.StringData[0]], delayBetweenActions: 0);
    }

    [IpcHandle(IpcMessageType.EnqueueCharacterMacroActions)]
    private void HandleEnqueueCharacterMacroActions(IpcMessage message) {
        if (message.StringData.Length < 2) return;
        var textCommand = message.StringData[0];
        var characterName = message.StringData[1];
        DalamudApi.Framework.RunOnTick(() => {
            var localPlayerName = $"{DalamudApi.PlayerState.CharacterName}@{DalamudApi.PlayerState.HomeWorld.Value.Name}";
            if (!localPlayerName.Contains(characterName, StringComparison.InvariantCultureIgnoreCase)) return;
            _macroHandler.EnqueueMacroActions("#mop-inline-macro-char", actions: [textCommand], delayBetweenActions: 0);
        });
    }

    [IpcHandle(IpcMessageType.EnqueueGroupMacroActions)]
    private void HandleEnqueueGroupMacroActions(IpcMessage message) {
        if (message.StringData.Length < 2) return;
        var textCommand = message.StringData[0];
        var groupName = message.StringData[1];

        DalamudApi.Framework.RunOnTick(() => {
            bool groupHasCid = _config.CidsGroups.Any(group =>
                group.Name.Equals(groupName, StringComparison.InvariantCultureIgnoreCase) &&
                group.Cids.Contains(DalamudApi.PlayerState.ContentId)
            );
            if (!groupHasCid) return;
            _macroHandler.EnqueueMacroActions("#mop-inline-macro-group", actions: [textCommand], delayBetweenActions: 0);
        });
    }

    [IpcHandle(IpcMessageType.StopAllExecution)]
    private void HandleStopAllExecution(IpcMessage message) {
        _movementControl.StopAllLocal();
        _macroHandler.StopMacroQueueExecution();
    }

    [IpcHandle(IpcMessageType.StopMacroExecution)]
    private void HandleStopMacroExecution(IpcMessage message) {
        _macroHandler.StopMacroQueueExecution();
    }

    [IpcHandle(IpcMessageType.PauseMacroExecution)]
    private void HandlePauseMacroExecution(IpcMessage message) {
        _macroHandler.Pause();
    }

    [IpcHandle(IpcMessageType.ResumeMacroExecution)]
    private void HandleResumeMacroExecution(IpcMessage message) {
        _macroHandler.Resume();
    }
}
