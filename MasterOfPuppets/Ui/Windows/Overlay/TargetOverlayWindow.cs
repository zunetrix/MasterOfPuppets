using System;

using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Interface;

using MasterOfPuppets.Ipc;

namespace MasterOfPuppets;

/// <summary>
/// Action bar docked to the screen side while this client targets an NPC: broadcasts Interact With My Target
/// (every client, this one included) and Move To My Target (the other clients).
/// </summary>
internal class TargetOverlayWindow : ThemedWindow {
    private sealed record ActionDef(string Id, FontAwesomeIcon Icon, string Label, string Command, Action<IpcProvider> Execute);

    private static readonly ActionDef[] Actions = [
        new("interact", FontAwesomeIcon.PersonChalkboard, "Interact With My Target", "/mop interactwithmytarget", ipc => ipc.ExecuteInteractWithMyTarget()),
        new("moveTo", FontAwesomeIcon.PersonWalkingArrowRight, "Move To My Target", "/mop movetomytarget", ipc => ipc.ExecuteMoveToMyTarget()),
    ];

    private readonly Configuration _config;
    private readonly IpcProvider _ipcProvider;
    private string _targetName = string.Empty;

    public TargetOverlayWindow(Configuration config, IpcProvider ipcProvider) : base("Target###MopTargetOverlay", OverlayBar.BaseFlags) {
        _config = config;
        _ipcProvider = ipcProvider;
        IsOpen = true;
        RespectCloseHotkey = false;
        ShowCloseButton = false;
    }

    public override bool DrawConditions() {
        var config = _config;
        if (!config.ShowTargetOverlay) return false;
        if (!DalamudApi.PlayerState.IsLoaded) return false;
        if (!OverlayBar.IsEnabledForCurrentCharacter(config)) return false;

        var condition = DalamudApi.Condition;
        if (condition[ConditionFlag.InCombat]
            || condition[ConditionFlag.BetweenAreas]
            || condition[ConditionFlag.BetweenAreas51]
            || condition[ConditionFlag.OccupiedInCutSceneEvent]
            || condition[ConditionFlag.WatchingCutscene]) return false;

        var target = DalamudApi.TargetManager.Target;
        if (target == null) return false;
        var kind = target.ObjectKind;
        if (kind != ObjectKind.EventNpc && !(config.TargetOverlayShowObjects && kind == ObjectKind.EventObj)) return false;

        _targetName = target.Name.TextValue;
        return true;
    }

    public override void PreDraw() {
        Flags = OverlayBar.ApplyDock(_config.TargetOverlayDock, _config.TargetOverlayOffsetY);
        base.PreDraw();
    }

    public override void Draw() {
        var iconsOnly = _config.TargetOverlayIconsOnly;
        if (!iconsOnly && _targetName.Length > 0)
            ImUi.TextMuted(_targetName);

        foreach (var action in Actions) {
            if (OverlayBar.DrawButton(action.Id, action.Icon, action.Label, Style.Colors.White, iconsOnly))
                action.Execute(_ipcProvider);
            ImUi.ToolTip(iconsOnly ? $"{action.Label}: {_targetName}\n{action.Command}" : action.Command);
        }
    }
}
