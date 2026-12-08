using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.ImGuiSeStringRenderer;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Util;
using MasterOfPuppets.Util.ImGuiExt;
using MasterOfPuppets.Util.ImGuiExt.AutoComplete;

namespace MasterOfPuppets.Debug;

internal sealed partial class UiElementDebugWidget : Widget {
    private uint _macroIconId = 60042;

    private readonly TextAnimator _textAnimator = new TextAnimator();

    private readonly ImUi.Dialog _dialog = new("##GalleryDialog");

    private readonly ImGuiInputTextMultiline? _inputTextMultiline;
    private static string _inputMacroContent = string.Empty;

    private WindowManager Windows { get; }

    public UiElementDebugWidget(WindowManager windows, CompletionIndex completionIndex) {
        Windows = windows;
        _inputTextMultiline = new ImGuiInputTextMultiline(completionIndex);
    }

    private static readonly ImUiTone[] Tones = Enum.GetValues<ImUiTone>();

    // gallery demo state
    private bool _demoToggleA = true;
    private bool _demoToggleB;
    private bool _demoCardOpen = true;
    private int _demoCount = 3;
    private TimeSpan _demoSeek = TimeSpan.FromSeconds(42);
    private readonly bool[] _demoToggles = [true, true, false, true, false, true];
    private string _demoComboValue = string.Empty;
    private string _demoComboEmpty = string.Empty;
    private static readonly string[] DemoComboOptions = [
        "Adamantoise", "Cactuar", "Faerie", "Gilgamesh", "Jenova", "Midgardsormr", "Sargatanas", "Siren",
        "Behemoth", "Excalibur", "Exodus", "Famfrit", "Hyperion", "Lamia", "Leviathan", "Ultros",
    ];

    public override void Draw() {
        // drawn outside the cards: popups and the content that opens them must share an ID scope
        _dialog.Draw();
        DrawExtraOverlays();

        DrawButtonsGallery();
        DrawTogglesGallery();
        DrawBadgesGallery();
        DrawCardsGallery();
        DrawSectionsGallery();
        DrawFeedbackGallery();
        DrawCombosAndDialogsGallery();
        DrawExtraGalleries();

        using (var misc = ImUi.CollapsibleCard("Misc (legacy demos)", FontAwesomeIcon.Flask, defaultOpen: false)) {
            if (misc.Open) DrawMisc();
        }
    }

    private static void DrawButtonsGallery() {
        using var card = ImUi.Card("Buttons", FontAwesomeIcon.HandPointer, trailing: "ImUi.ButtonStyled / IconButtonStyled");
        foreach (var tone in Tones) {
            ImUi.ButtonStyled($"{tone}##btn{tone}", tone);
            ImGui.SameLine();
        }
        ImGui.NewLine();
        foreach (var tone in Tones) {
            ImUi.IconButtonStyled(FontAwesomeIcon.Star, tone, $"ibtn{tone}", tone.ToString());
            ImGui.SameLine();
        }
        ImGui.NewLine();
        ImUi.DrawCmdButton(FontAwesomeIcon.Running, "Command button", "ImUi.DrawCmdButton", Style.Colors.Orange, 180 * ImUi.Scale);
    }

    private void DrawTogglesGallery() {
        using var card = ImUi.Card("Toggles", FontAwesomeIcon.ToggleOn, trailing: "ImUi.Toggle");
        string[] labels = ["Option 1", "Option 1", "Option 2", "Option 3", "Disabled (off)", "Disabled (on)"];
        using (var table = ImRaii.Table("##toggleTable", 2)) {
            if (table) {
                for (var i = 0; i < labels.Length; i++) {
                    ImGui.TableNextColumn();
                    ImUi.Toggle($"{labels[i]}##toggle{i}", ref _demoToggles[i], enabled: i < 4, tooltip: i < 4 ? null : "enabled: false");
                }
            }
        }
        foreach (var tone in Tones) {
            ImUi.Toggle($"##toneToggle{tone}", ref _demoToggleA, tone, tooltip: tone.ToString());
            ImGui.SameLine();
        }
        ImGui.NewLine();
    }

    private static void DrawBadgesGallery() {
        using var card = ImUi.Card("Badges", FontAwesomeIcon.Tag, trailing: "ImUi.Badge / StatusBadge / CountBadge");
        foreach (var tone in Tones) {
            ImUi.Badge(tone.ToString(), tone);
            ImGui.SameLine();
        }
        ImGui.NewLine();

        ImUi.Badge("Owned", ImUiTone.Success, FontAwesomeIcon.Check);
        ImGui.SameLine();
        ImUi.Badge("Missing", ImUiTone.Danger, FontAwesomeIcon.Times);
        ImGui.SameLine();
        ImUi.Badge("Collectible", ImUiTone.Info, tooltip: "Badge with tooltip");
        ImGui.SameLine();
        ImUi.Badge("Custom", Style.Colors.Violet);
        ImGui.NewLine();

        ImUi.StatusBadge("Running", ImUiTone.Success);
        ImGui.SameLine();
        ImUi.StatusBadge("Waiting", ImUiTone.Warning);
        ImGui.SameLine();
        ImUi.StatusBadge("Offline", ImUiTone.Danger);
        ImGui.SameLine();
        ImUi.StatusBadge("Idle", ImUiTone.Default);
        ImGui.SameLine();
        ImUi.CountBadge(4, ImUiTone.Primary);
        ImGui.SameLine();
        ImUi.CountBadge(12, ImUiTone.Danger);

        // badges in a table, as status columns
        using var table = ImRaii.Table("##badgeTable", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table) return;
        ImGui.TableSetupColumn("Character");
        ImGui.TableSetupColumn("Status A");
        ImGui.TableSetupColumn("Status B");
        ImGui.TableHeadersRow();
        string[] names = ["Character One", "Character Two", "Character Three"];
        for (var i = 0; i < names.Length; i++) {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(names[i]);
            ImGui.TableNextColumn();
            ImUi.Badge(i == 0 ? "Status A" : "Status B", i == 0 ? ImUiTone.Success : ImUiTone.Danger);
            ImGui.TableNextColumn();
            ImUi.Badge("Status A", ImUiTone.Success);
            ImGui.SameLine();
            ImGui.TextUnformatted($"{169 + i * 100}");
        }
    }

    private void DrawCardsGallery() {
        using var card = ImUi.Card("Cards", FontAwesomeIcon.Clone, trailing: "ImUi.Card / CollapsibleCard");

        using (ImUi.Card("Filled card", FontAwesomeIcon.SlidersH, ImUiTone.Warning, trailing: "trailing text")) {
            ImGui.Checkbox("Option A", ref _demoToggleA);
            ImGui.SameLine();
            ImGui.Checkbox("Option B", ref _demoToggleB);
            ImGui.SetNextItemWidth(-1);
            ImGui.SliderInt("##demoCount", ref _demoCount, 0, 20);
            ImGui.TextWrapped("Wrapped text stops at the card padding: Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut labore et dolore magna aliqua.");
        }

        using (ImUi.Card("Outlined card", FontAwesomeIcon.BorderStyle, ImUiTone.Info, style: ImUiCardStyle.Outlined)) {
            ImGui.TextUnformatted("Transparent background, stronger border.");
        }

        using (ImUi.Card("##noHeader")) {
            ImUi.TextMuted("Card without header (title \"##id\").");
        }

        using (var collapsible = ImUi.CollapsibleCard("Collapsible card", FontAwesomeIcon.List, ImUiTone.Success,
                   trailing: $"{_demoCount} tracked", badge: "New", badgeTone: ImUiTone.Info)) {
            if (collapsible.Open) {
                ImGui.TextUnformatted("State kept by ImUi per id.");
                using (ImUi.Card("Nested card", FontAwesomeIcon.LayerGroup)) {
                    ImGui.TextUnformatted("Cards nest freely.");
                    ImGui.Button("Full width button", new Vector2(-1, 0));
                }
            }
        }

        using (var collapsible = ImUi.CollapsibleCard("Collapsible card (ref bool)", ref _demoCardOpen, FontAwesomeIcon.Robot,
                   trailing: _demoCardOpen ? "On" : "Off")) {
            if (collapsible.Open) ImGui.TextUnformatted("State owned by the caller (e.g. configuration).");
        }
    }

    private void DrawSectionsGallery() {
        using var card = ImUi.Card("Sections", FontAwesomeIcon.Stream, trailing: "ImUi.Section / SectionLabel");

        if (ImUi.Section("Movement", count: 3)) {
            ImGui.Checkbox("Follow leader", ref _demoToggleA);
            ImGui.Checkbox("Auto dismount", ref _demoToggleB);
        }
        if (ImUi.Section("Advanced settings##demo", defaultOpen: false)) {
            ImGui.TextUnformatted("Starts closed.");
        }

        ImUi.SectionLabel("Section label");
        ImGui.TextUnformatted("Splits a card without folding.");
        ImUi.SectionLabel("Section label with tone", ImUiTone.Primary);
    }

    private void DrawFeedbackGallery() {
        using var card = ImUi.Card("Feedback", FontAwesomeIcon.CommentDots, trailing: "ToolTip / HelpMarker / Banner / Progress");

        ImGui.TextUnformatted("Help marker");
        ImUi.HelpMarker("ImUi.HelpMarker: tooltip on the info icon.");
        ImUi.TextMuted("ImUi.TextMuted: secondary text.");
        ImUi.DrawColoredBanner("ImUi.DrawColoredBanner", Style.Components.ButtonBlueNormal);

        var progress = (float)(ImGui.GetTime() * 0.2 % 1.0);
        ImUi.ProgressBarThin(progress);
        ImUi.ProgressBarThin(_demoCount / 20f, ImUiTone.Success);
        ImUi.ProgressBarThin(progress, Style.Components.ButtonBlueNormal, height: 3f);

        ImUi.SectionLabel("Labeled progress (tasks)");
        ImUi.ProgressBarLabeled(_demoCount / 20f, $"{_demoCount} / 20");
        ImUi.ProgressBarLabeled(-1f * (float)ImGui.GetTime(), "Loading...", ImUi.ToneColor(ImUiTone.Info));

        ImUi.SectionLabel("Seek bar + time labels");
        var duration = TimeSpan.FromMinutes(3.5);
        if (ImUi.SeekBar("demoSeek", _demoSeek, duration, out var seekTo, "Drag to seek, right click to restart"))
            _demoSeek = seekTo;
        ImUi.TimeLabels(_demoSeek, duration, "Center label", ImUi.ToneColor(ImUiTone.Primary));
    }

    private void DrawCombosAndDialogsGallery() {
        using var card = ImUi.Card("Combos & dialogs", FontAwesomeIcon.WindowRestore, trailing: "ImUi.SearchCombo / ImUi.Dialog");

        ImUi.SectionLabel("Search combo");
        ImGui.SetNextItemWidth(220 * ImUi.Scale);
        if (ImUi.SearchCombo("Server##demoCombo", DemoComboOptions, ref _demoComboValue, "Select a server..."))
            DalamudApi.ShowNotification($"Picked {_demoComboValue}", NotificationType.Info, 2000);
        ImGui.SetNextItemWidth(220 * ImUi.Scale);
        ImUi.SearchCombo("Empty list##demoComboEmpty", Array.Empty<string>(), ref _demoComboEmpty, "Nothing to pick");
        ImUi.TextMuted("Type to filter, Up/Down + Enter to pick, Escape to close.");

        ImUi.SectionLabel("Dialog");
        if (ImUi.ButtonStyled("Message"))
            _dialog.Show("Message", "Plain dialog: a single OK button when none are given.");
        ImGui.SameLine();
        foreach (var tone in new[] { ImUiTone.Info, ImUiTone.Success, ImUiTone.Warning }) {
            if (ImUi.ButtonStyled($"{tone}##dialog{tone}", tone))
                _dialog.Show($"{tone} dialog", $"Dialog with the {tone} icon. Long messages wrap at a fixed width so the dialog never stretches across the screen.", tone);
            ImGui.SameLine();
        }
        if (ImUi.ButtonStyled("Confirm delete", ImUiTone.Danger)) {
            _dialog.Confirm("Delete item?", "This cannot be undone. Enter is ignored on Danger confirmations; Escape cancels.",
                "Delete", () => DalamudApi.ShowNotification("Item deleted", NotificationType.Success, 3000), ImUiTone.Danger);
        }
    }

    private void DrawMisc() {
        DrawSpinner();

        DrawIconPicker();

        DrawConfirmModalDialog();

        DrawMultilineInput();

        ImGuiHelpers.SeStringWrapped(
            _textAnimator.GetAnimatedText("TEST RAINBOW TEXT MASTER OF PUPPETS"),
            new SeStringDrawParams() {
                WrapWidth = 600 * ImGuiHelpers.GlobalScale,
                FontSize = 30,
            }
        );

    }

    private void DrawSpinner() {
        var spinnerLabel = $"##Spinner_{1}";
        // var spinnerRadius = ImGui.GetTextLineHeight() / 4;
        var spinnerRadius = ImGui.GetTextLineHeight();
        var spinnerThickness = 5 * ImGuiHelpers.GlobalScale;
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + spinnerRadius);
        ImUi.Spinner(spinnerLabel, spinnerRadius, spinnerThickness, Style.Colors.Blue);
    }

    private void DrawIconPicker() {
        DalamudApi.TextureProvider.DrawIcon(_macroIconId, ImGuiHelpers.ScaledVector2(50, 50));
        if (ImGui.IsItemClicked()) {
            Windows.Get<IconPickerDialogWindow>().Open(_macroIconId, selectedIconId => {
                _macroIconId = selectedIconId;
                DalamudApi.PluginLog.Warning($"selectedIconId: {selectedIconId}");
            });
        }
    }

    private void DrawConfirmModalDialog() {
        if (ImGui.Button("Delete"))
            ImGui.OpenPopup("##DeleteConfirmPopup");

        var viewport = ImGui.GetMainViewport();
        Vector2 center = viewport.GetCenter();
        ImGui.SetNextWindowPos(center, ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));

        if (ImGui.BeginPopupModal("##DeleteConfirmPopup", ImGuiWindowFlags.AlwaysAutoResize)) {
            ImGui.Text("All those beautiful files will be deleted.\nThis operation cannot be undone!");
            ImGui.Separator();

            bool dontAskNextTime = false;
            using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, Vector2.Zero)) {
                ImGui.Checkbox("Don't ask me next time", ref dontAskNextTime);
            }

            if (ImGui.Button("OK", new Vector2(120, 0)))
                ImGui.CloseCurrentPopup();

            ImGui.SetItemDefaultFocus();
            ImGui.SameLine();
            if (ImGui.Button("Cancel", new Vector2(120, 0)))
                ImGui.CloseCurrentPopup();

            ImGui.EndPopup();
        }
    }

    private void DrawMultilineInput() {
        if (_inputTextMultiline.Draw(
            "###MacroContent",
            ref _inputMacroContent,
            ushort.MaxValue,
            new Vector2(
                MathF.Min(ImGui.GetContentRegionAvail().X, 500f * ImGuiHelpers.GlobalScale),
                ImGui.GetTextLineHeight() * 20
            ),
        ImGuiInputTextFlags.None
        )) {
            // DalamudApi.PluginLog.Warning($"{_inputMacroContent}");
        }
    }
}
