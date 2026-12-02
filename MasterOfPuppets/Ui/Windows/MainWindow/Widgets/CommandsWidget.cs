using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace MasterOfPuppets;

/// <summary>Grid of broadcast commands (party, follow, movement, target, hacks, layouts, exit).</summary>
public sealed class CommandsWidget : Widget {
    private Plugin Plugin { get; }
    private readonly CmdGrid.CollapseState _collapse;

    internal CommandsWidget(Plugin plugin) {
        Plugin = plugin;
        _collapse = new CmdGrid.CollapseState(
            () => Plugin.Config.CollapsedCommandSections ??= new(),
            () => {
                Plugin.Config.Save();
                Plugin.IpcProvider.SyncConfiguration();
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
            new(FontAwesomeIcon.UserPlus,                   "Invite To Party",  "/mop invite",       Style.Components.ButtonSuccessNormal, () => Plugin.IpcProvider.RequestInviteAllToParty()),
            new(FontAwesomeIcon.UserMinus,                  "Disband Party",    "/mop disband",      Style.Components.ButtonDangerNormal,  () => Plugin.IpcProvider.RequestDisbandParty(), CtrlGuard: true),
            new(FontAwesomeIcon.PersonRays,                 "Get Party Leader", "/mop getleader",    Style.Components.ButtonBlueNormal,    () => Plugin.IpcProvider.RequestPartyLeader()),
            new(FontAwesomeIcon.PersonWalkingArrowLoopLeft, "Abandon Duty",     "/mop abandonduty",  Style.Components.ButtonDangerNormal,  () => Plugin.IpcProvider.ExecuteAbandonDuty(), CtrlGuard: true),
        ], _collapse);

        ImGui.Spacing();

        CmdGrid.Section("FOLLOW", cols, btnW, [
            new(FontAwesomeIcon.PeopleArrows, "Start Follow",      "/mop follow",                                                         Style.Components.ButtonSuccessNormal, () => Plugin.IpcProvider.Follow(DalamudApi.PlayerState.EntityId)),
            new(FontAwesomeIcon.CarSide,      "Multi Rider Mount", "Mount and make alts ridepillion. Select which mount to use in the settings", Style.Components.ButtonBlueNormal,    () => Plugin.IpcProvider.ExecuteRidePillion()),
        ], _collapse);

        ImGui.Spacing();

        CmdGrid.Section("MOVEMENT", cols, btnW, [
            new(FontAwesomeIcon.PersonArrowDownToLine,             "Stack On Me",       "/mop stackonme",      Style.Components.ButtonBlueNormal, () => Plugin.IpcProvider.ExecuteStackOnMe()),
            new(FontAwesomeIcon.PersonWalkingArrowRight,           "Move To My Target", "/mop movetomytarget", Style.Components.ButtonBlueNormal, () => Plugin.IpcProvider.ExecuteMoveToMyTarget()),
            new(FontAwesomeIcon.PersonWalkingDashedLineArrowRight, "Toggle Walking",    "/mop togglewalk",     Style.Components.ButtonBlueNormal, () => Plugin.IpcProvider.ExecuteToggleWalking()),
        ], _collapse);

        ImGui.Spacing();

        CmdGrid.Section("TARGET", cols, btnW, [
            new(FontAwesomeIcon.PersonChalkboard, "Interact With My Target", "/mop interactwithmytarget", Style.Components.ButtonBlueNormal,   () => Plugin.IpcProvider.ExecuteInteractWithMyTarget()),
            new(FontAwesomeIcon.Crosshairs,       "Target My Target",        "/mop targetmytarget",       Style.Components.ButtonBlueNormal,   () => Plugin.IpcProvider.ExecuteTargetMyTarget()),
            new(FontAwesomeIcon.Times,            "Clear Target",            "/mop targetclear",          Style.Components.ButtonDangerNormal, () => Plugin.IpcProvider.ExecuteTargetClear()),
        ], _collapse);

        ImGui.Spacing();

        CmdGrid.ToggleSection("TOGGLES", [
            new(FontAwesomeIcon.Keyboard, "Key Broadcast", "/mop keybroadcast on", "/mop keybroadcast off", () => Plugin.IpcProvider.EnableKeyboardBroadcast(), () => Plugin.IpcProvider.DisableKeyboardBroadcast()),
            new(FontAwesomeIcon.Desktop,  "RenderHack",    "/mop renderhack on",   "/mop renderhack off",   () => Plugin.IpcProvider.EnableRenderHack(),        () => Plugin.IpcProvider.DisableRenderHack()),
            new(FontAwesomeIcon.Magic,    "VfxHack",       "/mop vfxhack on",      "/mop vfxhack off",      () => Plugin.IpcProvider.EnableVfxHack(),           () => Plugin.IpcProvider.DisableVfxHack()),
            new(FontAwesomeIcon.Tv,       "CamHack",       "/mop camhack on",      "/mop camhack off",      () => Plugin.IpcProvider.EnableCamHack(),           () => Plugin.IpcProvider.DisableCamHack()),
        ], _collapse);

        ImGui.Spacing();

        DrawWindowLayoutSection(cols, btnW);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        CmdGrid.Section("EXIT ACTIONS", cols, btnW, [
            new(FontAwesomeIcon.UsersSlash,   "Logout All",      "/mop logout",   Style.Components.ButtonWarningNormal, () => Plugin.IpcProvider.ExecuteLogout(includeSelf: true),   CtrlGuard: true),
            new(FontAwesomeIcon.UserAltSlash, "Logout Others",   "/mop logout",   Style.Components.ButtonWarningNormal, () => Plugin.IpcProvider.ExecuteLogout(),                    CtrlGuard: true),
            new(FontAwesomeIcon.UsersSlash,   "Shutdown All",    "/mop shutdown", Style.Components.ButtonDangerNormal,  () => Plugin.IpcProvider.ExecuteShutdown(includeSelf: true), CtrlGuard: true),
            new(FontAwesomeIcon.UserAltSlash, "Shutdown Others", "/mop shutdown", Style.Components.ButtonDangerNormal,  () => Plugin.IpcProvider.ExecuteShutdown(),                  CtrlGuard: true),
        ], _collapse);
    }

    private void DrawStopBar() {
        var (cols, btnW) = CmdGrid.Layout(maxCols: 4);
        CmdGrid.Grid("##cmdstopbar", cols, btnW, [
            new(FontAwesomeIcon.Stop,       "Stop All",      "Stops Macro + Movement\n/mop stop", Style.Components.ButtonDangerNormal, () => Plugin.IpcProvider.StopAllExecution()),
            new(FontAwesomeIcon.StopCircle, "Stop Macro",    "/mop stopmacro",                    Style.Components.ButtonDangerNormal, () => Plugin.IpcProvider.StopMacroExecution()),
            new(FontAwesomeIcon.Ban,        "Stop Movement", "/mop stopmove",                     Style.Components.ButtonDangerNormal, () => Plugin.IpcProvider.StopMovement()),
            new(FontAwesomeIcon.HandPaper,  "Stop Follow",   "/mop stopfollow",                   Style.Components.ButtonDangerNormal, () => Plugin.IpcProvider.StopFollow()),
        ]);
    }

    /// <summary>Auto-tiled modes + one button per saved layout. Works for clients not logged in too.</summary>
    private void DrawWindowLayoutSection(int cols, float btnW) {
        var entries = new List<CmdGrid.Entry> {
            new(FontAwesomeIcon.ThLarge, "Auto-Tiled",        "Tile all running clients (logged in or not), in launch order",                     Style.Components.ButtonBlueNormal, () => Plugin.IpcProvider.ApplyAutoTiledLayout(AutoTileMode.Grid)),
            new(FontAwesomeIcon.Tv,      "Auto-Tiled 16:9",   "Tile all running clients keeping a 16:9 aspect ratio",                             Style.Components.ButtonBlueNormal, () => Plugin.IpcProvider.ApplyAutoTiledLayout(AutoTileMode.Grid16x9)),
            new(FontAwesomeIcon.Columns, "Auto-Tiled 4 Cols", "Tile all running clients in 4 columns filling the screen (8 clients = 2 rows of 4)", Style.Components.ButtonBlueNormal, () => Plugin.IpcProvider.ApplyAutoTiledLayout(AutoTileMode.FourColumns)),
        };

        // foreach (var layout in Plugin.Config.WindowLayouts) {
        //     var name = layout.Name;
        //     entries.Add(new(FontAwesomeIcon.WindowRestore, name,
        //         $"Apply layout \"{name}\" to all clients (logged in or not)",
        //         Style.Components.ButtonSuccessNormal, () => Plugin.IpcProvider.ApplyWindowLayout(name)));
        // }

        using (ImRaii.Disabled(Plugin.IpcProvider.IsDiscoveringInstances))
            CmdGrid.Section("WINDOW LAYOUT", cols, btnW, [.. entries], _collapse);
    }
}
