using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Resources;

using ZuneCommon.Ui.Anim;

namespace MasterOfPuppets;

internal class InterfaceSettingsWidget : Widget {
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly WindowManager _windows;
    private readonly SeasonalAnimator _seasonal;

    public InterfaceSettingsWidget(Configuration config, ConfigSync configSync, WindowManager windows, SeasonalAnimator seasonal) {
        _config = config;
        _configSync = configSync;
        _windows = windows;
        _seasonal = seasonal;
    }

    public override void Draw() {
        if (ImUi.Section("Main Window Menu Options##MainWindowMenuOptions", defaultOpen: false)) {
            ImGui.TextDisabled("Drag items to reorder the sidebar menu. Check or uncheck to display or hide options.");
            ImGui.Spacing();

            if (ImUi.ButtonStyled("Reset to Default Order##ResetMainMenu", ImUiTone.Default)) {
                _config.ResetMainMenuItems();
                _configSync.Save();
            }

            ImGui.Spacing();

            var items = _config.MainMenuItems;
            var tableFlags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.BordersOuterH | ImGuiTableFlags.PadOuterX;

            using var table = ImRaii.Table("##MainMenuCustomizationTable", 4, tableFlags);
            if (table) {
                ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 30f * ImGuiHelpers.GlobalScale);
                ImGui.TableSetupColumn("Opens in", ImGuiTableColumnFlags.WidthFixed, 65f * ImGuiHelpers.GlobalScale);
                ImGui.TableSetupColumn("Category", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("Show", ImGuiTableColumnFlags.WidthFixed, 45f * ImGuiHelpers.GlobalScale);
                ImGui.TableHeadersRow();

                for (int i = 0; i < items.Count; i++) {
                    var item = items[i];
                    if (!MainMenuRegistry.TryGetDef(item.Id, out var def)) continue;

                    ImGui.TableNextRow();

                    // Col 0: Order index (#)
                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextDisabled($"{i + 1}");

                    // Col 1: where the page opens (detached = its own window)
                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();
                    if (_config.DetachedPages.Contains($"{nameof(MainWindow)}/{def.Id}")) {
                        ImGui.TextColored(new Vector4(1f, 0.75f, 0.3f, 1f), "Window");
                        ImUi.ToolTip("Opens in its own window (use the dock button to bring it back)");
                    } else {
                        ImGui.TextColored(new Vector4(0.4f, 0.8f, 1f, 1f), "Panel");
                        ImUi.ToolTip("Opens in the main window panel");
                    }

                    // Col 2: Category (Icon + Label) with Selectable & DND
                    ImGui.TableNextColumn();
                    ImGui.AlignTextToFramePadding();

                    ImGui.Selectable($"{def.Label}##MenuSelectable_{item.Id}", false, ImGuiSelectableFlags.None);
                    ImUi.ToolTip("Drag to reorder");

                    if (ImGui.BeginDragDropSource()) {
                        unsafe {
                            int draggedIdx = i;
                            ImGui.SetDragDropPayload("DND_MAIN_MENU_ITEM", new ReadOnlySpan<byte>(&draggedIdx, sizeof(int)), ImGuiCond.None);
                            ImGui.Button($"({i + 1}) {def.Label}");
                        }
                        ImGui.EndDragDropSource();
                    }

                    using (ImRaii.PushColor(ImGuiCol.DragDropTarget, Style.Components.DragDropTarget)) {
                        if (ImGui.BeginDragDropTarget()) {
                            var dragDropPayload = ImGui.AcceptDragDropPayload("DND_MAIN_MENU_ITEM");
                            bool isDropping = false;
                            unsafe { isDropping = !dragDropPayload.IsNull; }
                            if (isDropping && dragDropPayload.IsDelivery()) {
                                unsafe {
                                    int originalIndex = *(int*)dragDropPayload.Data;
                                    if (originalIndex != i && originalIndex >= 0 && originalIndex < items.Count) {
                                        _config.MoveMainMenuItemToIndex(originalIndex, i);
                                        _configSync.Save();
                                    }
                                }
                            }
                            ImGui.EndDragDropTarget();
                        }
                    }

                    // Col 3: Show checkbox
                    ImGui.TableNextColumn();
                    bool enabled = item.Enabled;
                    if (ImGui.Checkbox($"##Show_{item.Id}", ref enabled)) {
                        item.Enabled = enabled;
                        _configSync.Save();
                    }
                }
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.Card("Window Behavior", FontAwesomeIcon.WindowRestore)) {
            var allowCloseWithEscape = _config.AllowCloseWithEscape;
            if (ImGui.Checkbox(Language.SettingsWindowAllowCloseWithEscape, ref allowCloseWithEscape)) {
                _config.AllowCloseWithEscape = allowCloseWithEscape;
                _configSync.Save();
                _windows.Get<MainWindow>().UpdateWindowConfig();
            }

            // var allowMovement = _config.AllowMovement;
            // if (ImGui.Checkbox("Allow Window Movement", ref allowMovement)) {
            //     _config.AllowMovement = allowMovement;
            //     _configSync.Save();
            // }

            // var allowResize = _config.AllowResize;
            // if (ImGui.Checkbox("Allow Window Resize", ref allowResize)) {
            //     _config.AllowResize = allowResize;
            //     _configSync.Save();
            // }

            var showSettingsButton = _config.ShowSettingsButton;
            if (ImGui.Checkbox("Show Settings Title Bar Button", ref showSettingsButton)) {
                _config.ShowSettingsButton = showSettingsButton;
                _configSync.Save();
                _windows.Get<MainWindow>().UpdateWindowConfig();
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();

        using (ImUi.Card("Server Info Bar", FontAwesomeIcon.Bars)) {
            // the entry follows the config through Configuration.OnConfigurationChanged
            var showServerBarEntry = _config.ShowServerBarEntry;
            if (ImGui.Checkbox("Show MoP in the server info bar", ref showServerBarEntry)) {
                _config.ShowServerBarEntry = showServerBarEntry;
                _configSync.Save();
            }
            ImUi.HelpMarker("""
                Click: quick toggles
                Right click: main window
                The letters turn green while key broadcast or shop mirror is on.
                """);
        }

        ImGui.Spacing();

        // Synced: Save sends the change to the other clients.
        SeasonalAnimationSettingsUi.Draw(_config.SeasonalAnimations, _configSync.Save, _seasonal);
    }
}
