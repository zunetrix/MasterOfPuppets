using System;
using System.Collections.Generic;

using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface;

using MasterOfPuppets.Ipc;

namespace MasterOfPuppets;

/// <summary>
/// Action bar docked to the screen side while standing near a house entrance (residential districts)
/// near the exit inside a house, or near the inn room exit. Every button broadcasts, so all clients enter / leave through their nearest door.
/// </summary>
internal class HousingOverlayWindow : ThemedWindow {
    private sealed record ActionDef(string Id, FontAwesomeIcon Icon, string Label, string Command, Action<IpcProvider> Execute);

    private static readonly ActionDef EnterHouse =
        new("enterHouse", FontAwesomeIcon.HouseCircleCheck, "Enter House", "/mop enterhouse", ipc => ipc.ExecuteEnterHouse());
    private static readonly ActionDef ExitHouse =
        new("exitHouse", FontAwesomeIcon.HouseCircleXmark, "Exit House", "/mop exithouse", ipc => ipc.ExecuteExitHouse());
    private static readonly ActionDef FrontDoor =
        new("frontDoor", FontAwesomeIcon.DoorClosed, "Front Door", "/mop movefrontdoor", ipc => ipc.ExecuteMoveToFrontDoor());
    private static readonly ActionDef ExitInn =
        new("exitInn", FontAwesomeIcon.DoorOpen, "Exit Inn Room", "/mop exitinn", ipc => ipc.ExecuteExitInn());

    private readonly Configuration _config;
    private readonly IpcProvider _ipcProvider;
    private readonly List<ActionDef> _actions = new(2);

    public HousingOverlayWindow(Configuration config, IpcProvider ipcProvider) : base("Housing###MopHousingOverlay", OverlayBar.BaseFlags) {
        _config = config;
        _ipcProvider = ipcProvider;
        IsOpen = true;
        RespectCloseHotkey = false;
        ShowCloseButton = false;
    }

    public override bool DrawConditions() {
        _actions.Clear();
        var config = _config;
        if (!config.ShowHousingOverlay) return false;
        if (!DalamudApi.PlayerState.IsLoaded) return false;
        if (!OverlayBar.IsEnabledForCurrentCharacter(config)) return false;

        var condition = DalamudApi.Condition;
        if (condition[ConditionFlag.InCombat]
            || condition[ConditionFlag.BetweenAreas]
            || condition[ConditionFlag.BetweenAreas51]
            || condition[ConditionFlag.OccupiedInCutSceneEvent]
            || condition[ConditionFlag.WatchingCutscene]) return false;

        var range = Math.Max(1f, config.HousingOverlayRange);

        if (GameDoorManager.IsInnTerritory()) {
            if (config.HousingOverlayShowInnExit
                && GameDoorManager.FindNearestDoor(range, out _, out _, DoorKind.InnExit) != null)
                _actions.Add(ExitInn);
            return _actions.Count > 0;
        }

        // doors only exist in housing / inn territories: skip the object scan everywhere else
        if (!GameDoorManager.IsHousingTerritory(out var indoor)) return false;

        if (!indoor) {
            var door = GameDoorManager.FindNearestDoor(range, out _, out _, DoorKind.HouseEntrance);
            if (door != null)
                _actions.Add(EnterHouse);
        } else if (GameDoorManager.IsInsideHouse()) {
            var exit = GameDoorManager.FindNearestDoor(range, out _, out _, DoorKind.HouseExit);
            if (exit != null) {
                _actions.Add(ExitHouse);
            } else if (config.HousingOverlayShowAnywhereInside) {
                // the exit flow moves to the front door by itself when the exit is out of range
                _actions.Add(ExitHouse);
                _actions.Add(FrontDoor);
            }
        }

        return _actions.Count > 0;
    }

    public override void PreDraw() {
        Flags = OverlayBar.ApplyDock(_config.HousingOverlayDock, _config.HousingOverlayOffsetY);
        base.PreDraw();
    }

    public override void Draw() {
        var iconsOnly = _config.HousingOverlayIconsOnly;
        foreach (var action in _actions) {
            if (OverlayBar.DrawButton(action.Id, action.Icon, action.Label, Style.Colors.White, iconsOnly))
                action.Execute(_ipcProvider);
            ImUi.ToolTip(iconsOnly ? $"{action.Label}\n{action.Command}" : action.Command);
        }
    }
}
