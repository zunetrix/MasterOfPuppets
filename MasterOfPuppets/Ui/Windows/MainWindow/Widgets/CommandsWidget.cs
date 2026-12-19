using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Ipc;
using MasterOfPuppets.Movement;

namespace MasterOfPuppets;

/// <summary>Grid of broadcast commands (party, follow, movement, target, hacks, layouts, exit).</summary>
internal sealed class CommandsWidget : Widget {
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly IpcProvider _ipcProvider;
    private readonly KeyboardBroadcastManager _keyboardBroadcastManager;
    private readonly MovementControl _movementControl;
    private readonly NpcPurchaseMirror _shopMirror;
    private readonly CmdGrid.CollapseState _collapse;

    public CommandsWidget(Configuration config, ConfigSync configSync, IpcProvider ipcProvider, KeyboardBroadcastManager keyboardBroadcastManager, MovementControl movementControl, NpcPurchaseMirror shopMirror) {
        _config = config;
        _configSync = configSync;
        _ipcProvider = ipcProvider;
        _keyboardBroadcastManager = keyboardBroadcastManager;
        _movementControl = movementControl;
        _shopMirror = shopMirror;
        _collapse = new CmdGrid.CollapseState(
            () => _config.CollapsedCommandSections ??= new(),
            () => {
                _configSync.Save();
            });
    }

    public override void Draw() {
        // Fixed stop bar: always reachable without scrolling
        DrawStopBar();
        ImGui.Separator();
        ImGui.Spacing();

        using var scroll = ImRaii.Child("##CommandsSectionScroll", new Vector2(-1, -1), false);

        var (cols, btnW) = CmdGrid.Layout();

        CmdGrid.Section("PARTY ACTIONS", cols, btnW, [
            new(FontAwesomeIcon.UserPlus,                   "Invite To Party",  "/mop invite",       Style.Components.ButtonSuccessNormal, () => _ipcProvider.RequestInviteAllToParty()),
            new(FontAwesomeIcon.UserMinus,                  "Disband Party",    "/mop disband",      Style.Components.ButtonDangerNormal,  () => _ipcProvider.RequestDisbandParty(), CtrlGuard: true),
            new(FontAwesomeIcon.PersonRays,                 "Get Party Leader", "/mop getleader",    Style.Components.ButtonBlueNormal,    () => _ipcProvider.RequestPartyLeader()),
            new(FontAwesomeIcon.PersonWalkingArrowLoopLeft, "Abandon Duty",     "/mop abandonduty",  Style.Components.ButtonDangerNormal,  () => _ipcProvider.ExecuteAbandonDuty(), CtrlGuard: true),
        ], _collapse);

        ImGui.Spacing();

        CmdGrid.Section("FOLLOW", cols, btnW, [
            new(FontAwesomeIcon.PeopleArrows, "Start Follow",      "/mop follow",                                                         Style.Components.ButtonSuccessNormal, () => _ipcProvider.Follow(DalamudApi.PlayerState.EntityId)),
            new(FontAwesomeIcon.CarSide,      "Multi Rider Mount", "Mount and make alts ridepillion. Select which mount to use in the settings", Style.Components.ButtonBlueNormal,    () => _ipcProvider.ExecuteRidePillion()),
        ], _collapse);

        ImGui.Spacing();

        CmdGrid.Section("MOVEMENT", cols, btnW, [
            new(FontAwesomeIcon.PersonArrowDownToLine,             "Stack On Me",       "/mop stackonme",      Style.Components.ButtonBlueNormal, () => _ipcProvider.ExecuteStackOnMe()),
            new(FontAwesomeIcon.PersonWalkingArrowRight,           "Move To My Target", "/mop movetomytarget", Style.Components.ButtonBlueNormal, () => _ipcProvider.ExecuteMoveToMyTarget()),
            new(FontAwesomeIcon.PersonWalkingDashedLineArrowRight, "Toggle Walking",    "/mop togglewalk",     Style.Components.ButtonBlueNormal, () => _ipcProvider.ExecuteToggleWalking()),
        ], _collapse);

        ImGui.Spacing();

        CmdGrid.Section("TARGET", cols, btnW, [
            new(FontAwesomeIcon.PersonChalkboard, "Interact With My Target", "/mop interactwithmytarget", Style.Components.ButtonBlueNormal,   () => _ipcProvider.ExecuteInteractWithMyTarget()),
            new(FontAwesomeIcon.Crosshairs,       "Target My Target",        "/mop targetmytarget",       Style.Components.ButtonBlueNormal,   () => _ipcProvider.ExecuteTargetMyTarget()),
            new(FontAwesomeIcon.Times,            "Clear Target",            "/mop targetclear",          Style.Components.ButtonDangerNormal, () => _ipcProvider.ExecuteTargetClear()),
        ], _collapse);

        ImGui.Spacing();

        CmdGrid.ToggleSection("TOGGLES", [
            new(FontAwesomeIcon.ShoppingCart, "Shop Mirror", "Other clients buy what you buy at NPCs (this client only)\n/mop shopmirror on", "/mop shopmirror off", () => _shopMirror.SetEnabled(true), () => _shopMirror.SetEnabled(false)),
            new(FontAwesomeIcon.Keyboard, "Key Broadcast", "/mop keybroadcast on", "/mop keybroadcast off", () => _keyboardBroadcastManager.EnableBroadcast(), () => _keyboardBroadcastManager.DisableBroadcast()),
            new(FontAwesomeIcon.Desktop,  "RenderHack",    "/mop renderhack on",   "/mop renderhack off",   () => _ipcProvider.EnableRenderHack(),        () => _ipcProvider.DisableRenderHack()),
            new(FontAwesomeIcon.Magic,    "VfxHack",       "/mop vfxhack on",      "/mop vfxhack off",      () => _ipcProvider.EnableVfxHack(),           () => _ipcProvider.DisableVfxHack()),
            new(FontAwesomeIcon.Sun,      "Fixed Weather", "/mop weather on",      "/mop weather off", () => _ipcProvider.EnableFixedWeather(), () => _ipcProvider.DisableFixedWeather()),
            new(FontAwesomeIcon.Tv,       "CamHack",       "/mop camhack on",      "/mop camhack off",      () => _ipcProvider.EnableCamHack(),           () => _ipcProvider.DisableCamHack()),
        ], _collapse);

        ImGui.Spacing();

        DrawWindowLayoutSection(cols, btnW);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        CmdGrid.Section("EXIT ACTIONS", cols, btnW, [
            new(FontAwesomeIcon.UsersSlash,   "Logout All",      "/mop logout",   Style.Components.ButtonWarningNormal, () => _ipcProvider.ExecuteLogout(includeSelf: true),   CtrlGuard: true),
            new(FontAwesomeIcon.UserAltSlash, "Logout Others",   "/mop logout",   Style.Components.ButtonWarningNormal, () => _ipcProvider.ExecuteLogout(),                    CtrlGuard: true),
            new(FontAwesomeIcon.UsersSlash,   "Shutdown All",    "/mop shutdown", Style.Components.ButtonDangerNormal,  () => _ipcProvider.ExecuteShutdown(includeSelf: true), CtrlGuard: true),
            new(FontAwesomeIcon.UserAltSlash, "Shutdown Others", "/mop shutdown", Style.Components.ButtonDangerNormal,  () => _ipcProvider.ExecuteShutdown(),                  CtrlGuard: true),
        ], _collapse);
    }

    private void DrawStopBar() {
        var (cols, btnW) = CmdGrid.Layout(maxCols: 4);
        CmdGrid.Grid("##cmdstopbar", cols, btnW, [
            new(FontAwesomeIcon.Stop,       "Stop All",      "Stops Macro + Movement\n/mop stop", Style.Components.ButtonDangerNormal, () => _ipcProvider.StopAllExecution()),
            new(FontAwesomeIcon.StopCircle, "Stop Macro",    "/mop stopmacro",                    Style.Components.ButtonDangerNormal, () => _ipcProvider.StopMacroExecution()),
            new(FontAwesomeIcon.Ban,        "Stop Movement", "/mop stopmove",                     Style.Components.ButtonDangerNormal, () => _movementControl.StopAll()),
            new(FontAwesomeIcon.HandPaper,  "Stop Follow",   "/mop stopfollow",                   Style.Components.ButtonDangerNormal, () => _ipcProvider.StopFollow()),
        ]);
    }

    /// <summary>Auto-tiled modes + one button per saved layout. Works for clients not logged in too.</summary>
    private void DrawWindowLayoutSection(int cols, float btnW) {
        var entries = new List<CmdGrid.Entry> {
            new(FontAwesomeIcon.ThLarge, "Auto-Tiled",        "Tile all running clients (logged in or not), in launch order",                     Style.Components.ButtonBlueNormal, () => _ipcProvider.ApplyAutoTiledLayout(AutoTileMode.Grid)),
            new(FontAwesomeIcon.Tv,      "Auto-Tiled 16:9",   "Tile all running clients keeping a 16:9 aspect ratio",                             Style.Components.ButtonBlueNormal, () => _ipcProvider.ApplyAutoTiledLayout(AutoTileMode.Grid16x9)),
            new(FontAwesomeIcon.Columns, "Auto-Tiled 4 Cols", "Tile all running clients in 4 columns filling the screen (8 clients = 2 rows of 4)", Style.Components.ButtonBlueNormal, () => _ipcProvider.ApplyAutoTiledLayout(AutoTileMode.FourColumns)),
        };

        // foreach (var layout in _config.WindowLayouts) {
        //     var name = layout.Name;
        //     entries.Add(new(FontAwesomeIcon.WindowRestore, name,
        //         $"Apply layout \"{name}\" to all clients (logged in or not)",
        //         Style.Components.ButtonSuccessNormal, () => _ipcProvider.ApplyWindowLayout(name)));
        // }

        using (ImRaii.Disabled(_ipcProvider.IsDiscoveringInstances))
            CmdGrid.Section("WINDOW LAYOUT", cols, btnW, [.. entries], _collapse);
    }
}
