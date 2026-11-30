using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace MasterOfPuppets;

/// <summary>Grid of broadcast commands (party, follow, movement, target, macro, hacks, exit).</summary>
public sealed class CommandsWidget : Widget {
    private Plugin Plugin { get; }

    internal CommandsWidget(Plugin plugin) {
        Plugin = plugin;
    }

    public override void Draw() {
        using var scroll = ImRaii.Child("##CommandsSectionScroll", new Vector2(-1, -1), false);

        var (cols, btnW) = CmdGrid.Layout();

        CmdGrid.Section("PARTY ACTIONS", cols, btnW, [
            new(FontAwesomeIcon.UserPlus,                      "Invite To Party",     "/mop invite",            Style.Components.ButtonSuccessNormal, () => Plugin.IpcProvider.RequestInviteAllToParty()),
            new(FontAwesomeIcon.UserMinus,                     "Disband Party",       "/mop disband",           Style.Components.ButtonDangerNormal,  () => Plugin.IpcProvider.RequestDisbandParty()),
            new(FontAwesomeIcon.PersonRays,                    "Get Party Leader",    "/mop getleader",         Style.Components.ButtonBlueNormal,    () => Plugin.IpcProvider.RequestPartyLeader()),
            new(FontAwesomeIcon.PersonWalkingArrowLoopLeft,    "Abandon Duty",        "/mop abandonduty",       Style.Components.ButtonDangerNormal,  () => Plugin.IpcProvider.ExecuteAbandonDuty()),
        ]);

        ImGui.Spacing();

        CmdGrid.Section("FOLLOW", cols, btnW, [
            new(FontAwesomeIcon.PeopleArrows, "Start Follow", "/mop follow",     Style.Components.ButtonSuccessNormal, () => Plugin.IpcProvider.Follow(DalamudApi.PlayerState.EntityId)),
            new(FontAwesomeIcon.HandPaper,    "Stop Follow",  "/mop stopfollow", Style.Components.ButtonDangerNormal,  () => Plugin.IpcProvider.StopFollow()),
            new(FontAwesomeIcon.CarSide,      "Multi Rider Mount",  "Mount and make alts ridepillion. Select which mount to use in the settings",          Style.Components.ButtonBlueNormal,  () => Plugin.IpcProvider.ExecuteRidePillion()),
        ]);

        ImGui.Spacing();

        CmdGrid.Section("MOVEMENT", cols, btnW, [
            new(FontAwesomeIcon.Ban,                               "Stop Movement",     "/mop stopmove",       Style.Components.ButtonDangerNormal,  () => Plugin.IpcProvider.StopMovement()),
            new(FontAwesomeIcon.PersonWalkingArrowRight,           "Move To My Target", "/mop movetomytarget", Style.Components.ButtonBlueNormal,    () => Plugin.IpcProvider.ExecuteMoveToMyTarget()),
            new(FontAwesomeIcon.PersonArrowDownToLine,             "Stack On Me",       "/mop stackonme",      Style.Components.ButtonBlueNormal,    () => Plugin.IpcProvider.ExecuteStackOnMe()),
            new(FontAwesomeIcon.PersonWalkingDashedLineArrowRight, "Toggle Walking",    "/mop togglewalk",     Style.Components.ButtonBlueNormal,    () => Plugin.IpcProvider.ExecuteToggleWalking()),
        ]);

        ImGui.Spacing();

        CmdGrid.Section("TARGET", cols, btnW, [
            new(FontAwesomeIcon.Crosshairs,       "Target My Target",        "/mop targetmytarget",        Style.Components.ButtonBlueNormal,    () => Plugin.IpcProvider.ExecuteTargetMyTarget()),
            new(FontAwesomeIcon.PersonChalkboard, "Interact With My Target", "/mop interactwithmytarget",  Style.Components.ButtonBlueNormal,    () => Plugin.IpcProvider.ExecuteInteractWithMyTarget()),
            new(FontAwesomeIcon.Times,            "Clear Target",            "/mop targetclear",           Style.Components.ButtonDangerNormal,  () => Plugin.IpcProvider.ExecuteTargetClear()),
        ]);

        ImGui.Spacing();

        CmdGrid.Section("MACRO", cols, btnW, [
            new(FontAwesomeIcon.Stop, "Stop All",     "Stops Macro + Movement \n /mop stop", Style.Components.ButtonDangerNormal, () => Plugin.IpcProvider.StopAllExecution()),
            new(FontAwesomeIcon.StopCircle, "Stop Macro",     "/mop stopmacro", Style.Components.ButtonDangerNormal, () => Plugin.IpcProvider.StopMacroExecution()),
        ]);

        ImGui.Spacing();

        CmdGrid.Section("KEY BROADCAST", cols, btnW, [
            new(FontAwesomeIcon.Keyboard, "Enable Key Broadcast",  "/mop keybroadcast on",  Style.Components.ButtonSuccessNormal, () => Plugin.IpcProvider.EnableKeyboardBroadcast()),
            new(FontAwesomeIcon.Keyboard, "Disable Key Broadcast", "/mop keybroadcast off", Style.Components.ButtonDangerNormal,  () => Plugin.IpcProvider.DisableKeyboardBroadcast()),
        ]);

        ImGui.Spacing();

        CmdGrid.Section("RENDER & CAMERA", cols, btnW, [
            new(FontAwesomeIcon.Desktop, "Enable RenderHack",  "/mop renderhack on",  Style.Components.ButtonSuccessNormal, () => Plugin.IpcProvider.EnableRenderHack()),
            new(FontAwesomeIcon.Desktop, "Disable RenderHack", "/mop renderhack off", Style.Components.ButtonDangerNormal,  () => Plugin.IpcProvider.DisableRenderHack()),
            new(FontAwesomeIcon.Magic,   "Enable VfxHack",     "/mop vfxhack on",     Style.Components.ButtonSuccessNormal, () => Plugin.IpcProvider.EnableVfxHack()),
            new(FontAwesomeIcon.Magic,   "Disable VfxHack",    "/mop vfxhack off",    Style.Components.ButtonDangerNormal,  () => Plugin.IpcProvider.DisableVfxHack()),
            new(FontAwesomeIcon.Tv,      "Enable CamHack",     "/mop camhack on",     Style.Components.ButtonSuccessNormal, () => Plugin.IpcProvider.EnableCamHack()),
            new(FontAwesomeIcon.Tv,      "Disable CamHack",    "/mop camhack off",    Style.Components.ButtonDangerNormal,  () => Plugin.IpcProvider.DisableCamHack()),
        ]);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        CmdGrid.Section("EXIT ACTIONS", cols, btnW, [
            new(FontAwesomeIcon.UsersSlash,   "Logout All",      "/mop logout",   Style.Components.ButtonWarningNormal, () => Plugin.IpcProvider.ExecuteLogout(includeSelf: true)),
            new(FontAwesomeIcon.UserAltSlash, "Logout Others",   "/mop logout",   Style.Components.ButtonWarningNormal, () => Plugin.IpcProvider.ExecuteLogout()),
            new(FontAwesomeIcon.UsersSlash,   "Shutdown All",    "/mop shutdown", Style.Components.ButtonDangerNormal,  () => Plugin.IpcProvider.ExecuteShutdown(includeSelf: true)),
            new(FontAwesomeIcon.UserAltSlash, "Shutdown Others", "/mop shutdown", Style.Components.ButtonDangerNormal,  () => Plugin.IpcProvider.ExecuteShutdown()),
        ]);
    }
}
