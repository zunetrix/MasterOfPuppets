using System.IO;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility;

using MasterOfPuppets.Extensions;
using MasterOfPuppets.Resources;
using MasterOfPuppets.Util;
using MasterOfPuppets.Util.ImGuiExt;

namespace MasterOfPuppets;

public partial class XivLauncherWidget {
    private void DrawRightPanel() {
        var config = Plugin.Config;

        if (_selEntry == -1 || SelectedEntry == null) {
            ImGui.TextDisabled("No account selected.");
            return;
        }

        var entry = SelectedEntry;

        ImGui.TextDisabled($"Account: {entry.Name}");
        ImGui.Separator();
        ImGui.Spacing();

        if (ImGui.BeginTable("##xlentrytbl", 2, ImGuiTableFlags.NoSavedSettings)) {
            ImGui.TableSetupColumn("Label", ImGuiTableColumnFlags.WidthFixed, 100f * ImGuiHelpers.GlobalScale);
            ImGui.TableSetupColumn("Input", ImGuiTableColumnFlags.WidthStretch);

            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.Text("Profile Name");
            ImGui.TableNextColumn();
            var profileName = entry.Name ?? string.Empty;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.InputTextWithHint("##xlprofilename", entry.UserName ?? string.Empty, ref profileName, 64)) {
                entry.Name = profileName;
            }
            if (ImGui.IsItemDeactivatedAfterEdit()) {
                entry.Name = entry.Name?.Trim() ?? string.Empty;
                Plugin.Config.Save();
                Plugin.IpcProvider.SyncConfiguration();
            }

            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.Text("Username");
            ImGui.TableNextColumn();
            var userName = entry.UserName ?? string.Empty;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.InputText("##xlusername", ref userName, 256)) {
                entry.UserName = userName;
            }
            if (ImGui.IsItemDeactivatedAfterEdit()) {
                Plugin.Config.Save();
                Plugin.IpcProvider.SyncConfiguration();
            }

            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.Text("Options");
            ImGui.TableNextColumn();

            var isEnabled = entry.Enabled;
            if (ImGui.Checkbox("Enabled", ref isEnabled)) {
                entry.Enabled = isEnabled;
                Plugin.Config.Save();
                Plugin.IpcProvider.SyncConfiguration();
            }

            var autoLogin = entry.AutoLogin;
            if (ImGui.Checkbox("Auto-login", ref autoLogin)) {
                entry.AutoLogin = autoLogin;
                Plugin.Config.Save();
                Plugin.IpcProvider.SyncConfiguration();
            }

            var steamAccount = entry.UseSteamServiceAccount;
            if (ImGui.Checkbox("Steam account", ref steamAccount)) {
                entry.UseSteamServiceAccount = steamAccount;
                Plugin.Config.Save();
                Plugin.IpcProvider.SyncConfiguration();
            }

            var useOtp = entry.UseOtp;
            if (ImGui.Checkbox("OTP", ref useOtp)) {
                entry.UseOtp = useOtp;
                Plugin.Config.Save();
                Plugin.IpcProvider.SyncConfiguration();
            }

            ImGui.Text("Roaming Directory (optional):");
            ImGui.Text(entry.RoamingPath.EllipsisPath(50));

            ImGui.SameLine();
            ImGuiHelpers.ScaledDummy(5);

            ImGui.SameLine();
            if (ImGuiUtil.IconButton(FontAwesomeIcon.Folder, "##SetXivEntryRoamingPathBtn", "Select Roaming Directory")) {
                _fileDialogManager.OpenFolderDialog(
                    title: "Select Roaming Directory",
                    startPath: DalamudApi.PluginInterface.ConfigDirectory.FullName,
                    callback: (result, selectedPath) => {
                        if (!result) return;
                        if (!Path.Exists(selectedPath)) return;
                        entry.RoamingPath = selectedPath;
                        Plugin.Config.Save();
                        Plugin.IpcProvider.SyncConfiguration();
                    });
            }

            ImGui.SameLine();
            if (ImGuiUtil.IconButton(FontAwesomeIcon.Undo, "##ResetRoamingFolderBtn", "Reset")) {
                entry.RoamingPath = string.Empty;
                Plugin.Config.Save();
                Plugin.IpcProvider.SyncConfiguration();
            }

            ImGui.SameLine();
            if (ImGuiUtil.IconButton(FontAwesomeIcon.FolderOpen, "##OpenRoamingDirectoryBtn", "Open Roaming Directory")) {
                WindowsApi.OpenFolder(entry.RoamingPath);
            }

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            ImGui.Text("Override XIVLauncher Path (optional):");
            ImGui.SameLine();
            ImGuiUtil.HelpMarker("Set if you need use different launcher path for each account");
            ImGui.Text(entry.XivLauncherPath.EllipsisPath(50));

            ImGui.SameLine();
            ImGuiHelpers.ScaledDummy(5);

            ImGui.SameLine();
            if (ImGuiUtil.IconButton(FontAwesomeIcon.Folder, "##SetOverrideXivLaunchFolderBtn", "Select Launcher Path")) {
                _fileDialogManager.OpenFileDialog(
                    title: "Open",
                     filters: ".exe",
                    startPath: XivLauncherManager.GetDefaultLauncherDirectory(),
                    selectionCountMax: 1,
                    callback: (result, selectedPaths) => {
                        if (!result || selectedPaths.Count == 0) return;
                        if (!File.Exists(selectedPaths[0])) return;

                        entry.XivLauncherPath = selectedPaths[0];
                        Plugin.Config.Save();
                        Plugin.IpcProvider.SyncConfiguration();
                    }
                );
            }

            ImGui.SameLine();
            if (ImGuiUtil.IconButton(FontAwesomeIcon.Undo, "##ReseOverrideXivLaunchFolderBtn", "Reset")) {
                entry.XivLauncherPath = string.Empty;
                Plugin.Config.Save();
                Plugin.IpcProvider.SyncConfiguration();
            }

            ImGui.SameLine();
            if (ImGuiUtil.IconButton(FontAwesomeIcon.FolderOpen, "##OpenOverrideXivLaunchFolderBtn", "Open Launcher Folder")) {
                WindowsApi.OpenFolder(Path.GetDirectoryName(entry.XivLauncherPath));
            }

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            ImGui.Text("Extra Arguments (optional):");
            ImGuiUtil.HelpMarker("Appended as-is to the end of the XIVLauncher command line for this account.");
            var extraArguments = entry.ExtraArguments ?? string.Empty;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.InputTextWithHint("##xlextraargs", "e.g. --dalamud-no-plugins", ref extraArguments, 512)) {
                entry.ExtraArguments = extraArguments;
            }
            if (ImGui.IsItemDeactivatedAfterEdit()) {
                Plugin.Config.Save();
                Plugin.IpcProvider.SyncConfiguration();
            }

            ImGui.EndTable();
        }

        ImGui.Spacing();
        DrawLaunchCommandPreview(entry);
    }

    private void DrawLaunchCommandPreview(XivLaunchEntry entry) {
        if (!ImGui.CollapsingHeader("Launch Command##xllaunchcmd")) return;

        var globalLauncherPath = Plugin.Config.XivLauncherPath;
        var command = XivLauncherManager.GenerateLaunchCommand(globalLauncherPath, entry);
        var problem = XivLauncherManager.GetLaunchProblem(globalLauncherPath, entry);

        if (ImGuiUtil.IconButton(FontAwesomeIcon.Copy, "##CopyLaunchCommandBtn", "Copy command")) {
            ImGui.SetClipboardText(command);
            DalamudApi.ShowNotification(Language.ClipboardCopyMessage, NotificationType.Info, 5000);
        }

        if (problem != null) {
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Style.Colors.Red, problem);
        }

        ImGui.PushTextWrapPos();
        if (problem != null) {
            ImGui.TextColored(Style.Colors.Red, command);
        } else {
            ImGui.TextDisabled(command);
        }
        ImGui.PopTextWrapPos();
    }
}
