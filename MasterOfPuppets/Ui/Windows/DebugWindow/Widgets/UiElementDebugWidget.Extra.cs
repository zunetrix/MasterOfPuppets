using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Util;

namespace MasterOfPuppets.Debug;

// Gallery of the ZuneCommon components not shown in UiElementDebugWidget.cs: guards, toolbars, segments, corner badges,
// title bar pill, drag order, inputs, layout helpers and the stand-alone components (SidebarNav, PageHeader, ...).
internal sealed partial class UiElementDebugWidget {
    private sealed class DemoItem {
        public string Name = "Item";
        public int Amount = 1;
    }

    private const string PillWindowName = "Title bar pill demo###MopPillDemo";

    private int _demoDeleted;
    private float _demoToolbarWidth = 320f;
    private bool _segFlag;
    private bool _segAlert;
    private bool _segTeleport;
    private int _segMode;
    private int _demoBadgeCount = 3;
    private bool _pillWindowOpen;
    private bool _pillRunning = true;
    private readonly List<string> _demoOrder = ["Leader", "Healer", "Tank", "Melee", "Ranged", "Caster"];
    private readonly DragOrder<string> _dragOrder = new();
    private ImUiTone _demoEnum = ImUiTone.Info;
    private ImUiTone _demoRadio = ImUiTone.Success;
    private List<ImUiTone> _demoEnumList = [ImUiTone.Danger];
    private int _demoInt = 10;
    private readonly bool[] _demoMulti = new bool[DemoComboOptions.Length];
    private readonly MessageBanner _banner = new(4000);
    private readonly SidebarNav _demoNav = new("GalleryNav", 140f) { MinWidth = 90f, MaxWidth = 220f };
    private string _demoNavSelected = "Macros";
    private readonly ModalEditor<DemoItem> _modal = new("##GalleryModal");
    private uint _demoIcon = 60042;

    private static readonly SidebarNav.Item[] DemoNavItems = [
        new("Macros", "Macros", FontAwesomeIcon.Scroll, Group: "Main"),
        new("Characters", "Characters", FontAwesomeIcon.Users, Group: "Main"),
        new("Formation", "Formation", FontAwesomeIcon.ArrowsDownToPeople, FontAwesomeIcon.ExternalLinkAlt, "Main"),
        new("Settings", "Settings", FontAwesomeIcon.Cog, Group: "Setup"),
        new("Debug", "Debug", FontAwesomeIcon.Bug, Group: "Setup"),
    ];

    private static readonly IconPickerItem[] DemoIcons = Enumerable.Range(0, 12)
        .Select(i => new IconPickerItem((uint)(60042 + i), (uint)(60042 + i), $"Icon {60042 + i}", BreakAfter: i == 5))
        .ToArray();

    // drawn outside the cards (popups / own windows)
    private void DrawExtraOverlays() {
        _modal.Draw();

        if (!_pillWindowOpen) return;
        ImGui.SetNextWindowSize(new Vector2(380, 110) * ImUi.Scale, ImGuiCond.FirstUseEver);
        if (ImGui.Begin(PillWindowName, ref _pillWindowOpen)) {
            ImUi.TitleBarPill(PillWindowName, _pillRunning ? "Running" : "Idle", _pillRunning ? ImUiTone.Success : ImUiTone.Default, pulse: _pillRunning);
            ImGui.Checkbox("Running", ref _pillRunning);
            ImUi.TextMuted("ImUi.TitleBarPill(windowName, text, tone, pulse)");
        }
        ImGui.End();
    }

    private void DrawExtraGalleries() {
        DrawGuardsGallery();
        DrawIconButtonsGallery();
        DrawToolbarGallery();
        DrawDragOrderGallery();
        DrawInputsGallery();
        DrawLayoutGallery();
        DrawComponentsGallery();
    }

    private void DrawGuardsGallery() {
        using var card = ImUi.Card("Guarded controls", FontAwesomeIcon.ShieldAlt, trailing: "ImUi.GuardIconButton / GuardButton / GuardMenuItem");
        ImUi.TextMuted("Disabled until the guard key is held (CTRL by default); the tooltip says why.");

        if (ImUi.GuardIconButton(FontAwesomeIcon.Trash, "ctrlIcon", "Delete item", ImUiTone.Danger)) _demoDeleted++;
        ImGui.SameLine();
        if (ImUi.GuardIconButton(FontAwesomeIcon.Eraser, "ctrlIcon2", "Clear")) _demoDeleted++;
        ImGui.SameLine();
        if (ImUi.GuardButton("Clear all##ctrlBtn", "Removes every item", ImUiTone.Danger)) _demoDeleted++;
        ImGui.SameLine();
        ImGui.Button("Right click me##ctrlCtx");
        using (var popup = ImRaii.ContextPopupItem("##ctrlCtxPopup")) {
            if (popup) {
                ImGui.MenuItem("Rename");
                if (ImUi.GuardMenuItem("Delete", "Delete this item")) _demoDeleted++;
            }
        }
        ImGui.SameLine();
        ImUi.TextMuted($"{_demoDeleted} deleted");

        ImUi.SectionLabel("Other keys and hint override");
        if (ImUi.GuardIconButton(FontAwesomeIcon.Trash, "shiftIcon", "Delete (SHIFT)", ImUiTone.Danger, key: ImUiGuardKey.Shift)) _demoDeleted++;
        ImGui.SameLine();
        if (ImUi.GuardButton("Reset everything##ctrlShiftBtn", "Needs CTRL+SHIFT", ImUiTone.Danger, key: ImUiGuardKey.Ctrl | ImUiGuardKey.Shift)) _demoDeleted++;
        ImGui.SameLine();
        if (ImUi.GuardIconButton(FontAwesomeIcon.Eraser, "hintIcon", "Clear", hint: "Custom hint for this button (hold CTRL)")) _demoDeleted++;
    }

    private void DrawIconButtonsGallery() {
        using var card = ImUi.Card("Icon buttons, badges & segments", FontAwesomeIcon.Square,
            trailing: "IconButton / IconToggleButton / CornerBadge / SegmentGroup");

        ImUi.SectionLabel("Icon buttons");
        ImUi.IconButton(FontAwesomeIcon.Cog, "plainIcon", "ImUi.IconButton");
        ImGui.SameLine();
        ImUi.IconToggleButton("iconToggle", ref _demoToggleA, FontAwesomeIcon.Eye, FontAwesomeIcon.EyeSlash, "ImUi.IconToggleButton");
        ImGui.SameLine();
        ImUi.IconButtonWithText(FontAwesomeIcon.Plus, "Icon button with text", new Vector2(0, 0));

        ImUi.SectionLabel("Corner badge (on the last item)");
        if (ImUi.IconButton(FontAwesomeIcon.Bell, "badgeBell", "Click to add one")) _demoBadgeCount++;
        ImUi.CornerBadge(_demoBadgeCount > 0 ? _demoBadgeCount.ToString() : null);
        ImGui.SameLine(0, 12 * ImUi.Scale);
        ImUi.IconButton(FontAwesomeIcon.ListOl, "badgeQueue", "Queue");
        ImUi.CornerBadge("12", ImUiTone.Primary);
        ImGui.SameLine(0, 12 * ImUi.Scale);
        ImUi.IconButton(FontAwesomeIcon.ExclamationTriangle, "badgeWarn", "Warnings", ImUi.ToneColor(ImUiTone.Warning));
        ImUi.CornerBadge("!", ImUiTone.Warning);
        ImGui.SameLine(0, 12 * ImUi.Scale);
        ImUi.IconButton(FontAwesomeIcon.Check, "badgeOk", "Done");
        ImUi.CornerBadge("99+", ImUiTone.Success);
        ImGui.SameLine(0, 12 * ImUi.Scale);
        if (ImUi.ButtonStyled("Reset##badgeReset")) _demoBadgeCount = 0;

        ImUi.SectionLabel("Segment group (toggles, armed border when any is on)");
        using (ImUi.SegmentGroup(_segFlag || _segAlert || _segTeleport)) {
            ImUi.SegmentToggle(FontAwesomeIcon.FlagCheckered, ref _segFlag, "Stop after this macro: on", "Stop after this macro: off", "segFlag");
            ImGui.SameLine();
            ImUi.SegmentToggle(FontAwesomeIcon.Exclamation, ref _segAlert, "Stop on error: on", "Stop on error: off", "segAlert");
            ImGui.SameLine();
            ImUi.SegmentToggle(FontAwesomeIcon.MapMarkerAlt, ref _segTeleport, "Stop before teleport: on", "Stop before teleport: off", "segTp");
        }

        ImUi.SectionLabel("Segment group (exclusive modes)");
        FontAwesomeIcon[] modes = [FontAwesomeIcon.List, FontAwesomeIcon.Th, FontAwesomeIcon.Columns];
        string[] modeNames = ["List", "Grid", "Columns"];
        using (ImUi.SegmentGroup()) {
            for (var i = 0; i < modes.Length; i++) {
                if (i > 0) ImGui.SameLine();
                if (ImUi.SegmentButton(modes[i], _segMode == i, modeNames[i], $"segMode{i}")) _segMode = i;
            }
        }
        ImGui.SameLine();
        ImUi.TextMuted(modeNames[_segMode]);

        ImUi.SectionLabel("Title bar pill");
        if (ImUi.ButtonStyled(_pillWindowOpen ? "Close demo window##pill" : "Open demo window##pill"))
            _pillWindowOpen = !_pillWindowOpen;
    }

    private void DrawToolbarGallery() {
        using var card = ImUi.Card("Wrapping toolbar", FontAwesomeIcon.GripHorizontal, trailing: "ImUi.SameLineIfFits");
        ImGui.SetNextItemWidth(220 * ImUi.Scale);
        ImGui.SliderFloat("Toolbar width##wrapWidth", ref _demoToolbarWidth, 120f, 600f, "%.0f");

        (FontAwesomeIcon Icon, string Label)[] buttons = [
            (FontAwesomeIcon.Plus, "Add"), (FontAwesomeIcon.Clone, "Duplicate"), (FontAwesomeIcon.FileImport, "Import"),
            (FontAwesomeIcon.FileExport, "Export"), (FontAwesomeIcon.SortAlphaDown, "Sort"), (FontAwesomeIcon.Trash, "Delete"),
        ];
        var rows = 3;
        var height = rows * ImGui.GetFrameHeightWithSpacing() + ImGui.GetStyle().WindowPadding.Y * 2;
        using var child = ImRaii.Child("##wrapDemo", new Vector2(_demoToolbarWidth * ImUi.Scale, height), true);
        if (!child) return;
        for (var i = 0; i < buttons.Length; i++) {
            if (i > 0) ImUi.SameLineIfFits(buttons[i].Icon, buttons[i].Label);
            ImGuiComponents.IconButtonWithText(buttons[i].Icon, buttons[i].Label);
        }
    }

    private void DrawDragOrderGallery() {
        using var card = ImUi.Card("Drag order", FontAwesomeIcon.ArrowsAltV, trailing: "DragOrder<T>.Handle / End");
        for (var i = 0; i < _demoOrder.Count; i++) {
            _dragOrder.Handle(_demoOrder[i]);
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted($"{i + 1}. {_demoOrder[i]}");
        }
        if (_dragOrder.End(_demoOrder))
            DalamudApi.PluginLog.Debug($"Order: {string.Join(", ", _demoOrder)}");
    }

    private void DrawInputsGallery() {
        using var card = ImUi.Card("Inputs", FontAwesomeIcon.Keyboard, trailing: "EnumCombo / EnumRadioButtons / EnumCheckboxes / ...");

        ImGui.SetNextItemWidth(160 * ImUi.Scale);
        ImUi.EnumCombo("EnumCombo##demoEnum", ref _demoEnum);
        _demoRadio = ImUi.EnumRadioButtons(_demoRadio, "EnumRadioButtons");
        ImUi.EnumCheckboxes(ref _demoEnumList, [ImUiTone.Default]);

        ImGui.SetNextItemWidth(160 * ImUi.Scale);
        ImUi.InputIntWithReset("InputIntWithReset (right click: 10)##demoInt", ref _demoInt, 1, () => 10);

        ImGui.SetNextItemWidth(220 * ImUi.Scale);
        var options = DemoComboOptions.Select((label, i) => new ImUi.MultiComboOption(label, _demoMulti[i],
            DisabledReason: label == "Ultros" ? "Disabled option" : null)).ToList();
        foreach (var toggled in ImUi.MultiSearchCombo("MultiSearchCombo##demoMulti", options, "Select servers...", showUncheckAll: true))
            _demoMulti[toggled] = !_demoMulti[toggled];

        ImUi.TextCopyable("ImUi.TextCopyable: click to copy this text");
    }

    private void DrawLayoutGallery() {
        using var card = ImUi.Card("Layout & icons", FontAwesomeIcon.ObjectGroup, trailing: "GroupPanel / ItemBorder / TextIcon / ...");

        using (ImUi.GroupPanel("ImUi.GroupPanel")) {
            ImGui.TextUnformatted("Framed group with a title in the border.");
            ImGui.Checkbox("Option inside##groupPanel", ref _demoToggleB);
        }

        ImGui.TextUnformatted("ImUi.ItemBorder around the last item");
        ImUi.ItemBorder(ImUi.U32(ImUi.ToneColor(ImUiTone.Warning)), 3f * ImUi.Scale);

        ImUi.TextIcon(FontAwesomeIcon.Music, ImUi.ToneColor(ImUiTone.Info));
        ImGui.SameLine();
        ImGui.TextUnformatted("ImUi.TextIcon");
        ImGui.SameLine(0, 20 * ImUi.Scale);
        ImUi.DrawFontawesomeIconOutlined(FontAwesomeIcon.Star, new Vector4(0, 0, 0, 1), ImUi.ToneColor(ImUiTone.Warning));
        ImGui.SameLine();
        ImGui.TextUnformatted("ImUi.DrawFontawesomeIconOutlined");

        ImUi.SectionLabel("Icon grid picker");
        if (ImUi.IconGridPicker("##demoIconGrid", _demoIcon, $"Icon {_demoIcon} (click to pick, right click resets)", DemoIcons,
                out var picked, allowRightClickReset: true, resetValue: 60042))
            _demoIcon = picked;
    }

    private void DrawComponentsGallery() {
        using var card = ImUi.Card("Components", FontAwesomeIcon.Cubes, trailing: "PageHeader / MessageBanner / ModalEditor / SidebarNav");

        ImUi.SectionLabel("PageHeader");
        var action = PageHeader.Draw("demoHeader", FontAwesomeIcon.Scroll, "Page title", "Optional subtitle",
            [new(FontAwesomeIcon.Plus, "Add"), new(FontAwesomeIcon.Filter, "Filter", Highlight: true)]);
        if (action >= 0)
            DalamudApi.ShowNotification($"Header action {action}", NotificationType.Info, 2000);

        ImUi.SectionLabel("MessageBanner");
        if (ImUi.ButtonStyled("Success##banner", ImUiTone.Success)) _banner.ShowSuccess("Saved.");
        ImGui.SameLine();
        if (ImUi.ButtonStyled("Warning##banner", ImUiTone.Warning)) _banner.ShowWarning("Check the settings.");
        ImGui.SameLine();
        if (ImUi.ButtonStyled("Error##banner", ImUiTone.Danger)) _banner.ShowError("Something failed.");
        _banner.Draw();

        ImUi.SectionLabel("ModalEditor<T>");
        if (ImUi.ButtonStyled("Edit item##modal")) {
            _modal.Show("Edit item", new DemoItem(), (_, item) => {
                ImGui.InputText("Name", ref item.Name, 64);
                ImGui.InputInt("Amount", ref item.Amount);
            }, item => DalamudApi.ShowNotification($"Saved {item.Name} x{item.Amount}", NotificationType.Success, 2000));
        }

        ImUi.SectionLabel("SidebarNav (groups, trailing icon, search, collapse, resize)");
        using var nav = ImRaii.Child("##navDemo", new Vector2(-1, 230 * ImUi.Scale), true);
        if (!nav) return;
        var clicked = _demoNav.Draw(DemoNavItems, _demoNavSelected);
        if (clicked != null) _demoNavSelected = clicked;
        using var page = ImRaii.Child("##navDemoPage");
        if (page) ImGui.TextUnformatted($"Page: {_demoNavSelected}");
    }
}
