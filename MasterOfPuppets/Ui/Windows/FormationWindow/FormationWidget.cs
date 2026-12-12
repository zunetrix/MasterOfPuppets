using System;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Ipc;
using MasterOfPuppets.Movement;

namespace MasterOfPuppets;

/// <summary>
/// Formation editor. Layout as the macro editor: [formation list] | [plot] | [details], both side panels resize
/// with a splitter and collapse to a narrow strip (widths and collapsed state in the configuration).
/// </summary>
internal partial class FormationWidget : Widget {
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly FileDialogService _fileDialogService;
    private readonly FormationManager _formationManager;
    private readonly IpcProvider _ipcProvider;
    private readonly WindowManager _windows;
    private readonly AutoFormationWidget _autoFormation;
    private bool _autoFormationShown;
    private bool _autoFormationWasDetached;

    // Left panel
    private string _searchFilter = string.Empty;
    private int _selFormation = -1;
    private string _newFmName = string.Empty;
    private int _renamingIdx = -1;
    private string _renameBuffer = string.Empty;
    private bool _renamingFocusPending;

    // Plot
    private int _selPoint = -1;

    // Shape generator (same controls as the Auto Formation page)
    private AutoFormationShape _shape = new();
    private int _shapeN = 8;
    private int _shapeAnchorMode;
    private bool _appendMode;
    private string _shapeAssignGroupSelected = string.Empty;

    // World overlay
    private bool _worldOverlay;
    private float _arrowSize = 0.5f;
    private float _markerSizeWorld = 1.0f;

    // Execution from the editor
    private SimpleMovementMode _executeMode = SimpleMovementMode.Precise;

    /// <summary>
    /// Canonical arrow vertices - tip at (0, 1) in local space.
    /// The plot rotates this north-up arrow from FFXIV/game facing degrees.
    /// </summary>
    public static readonly Vector2[] ArrowVertices2D = [new(0, 1), new(1, -1), new(0, -0.5f), new(-1, -1)];

    /// <summary>World-space equivalent: tip at +Z, which is south/facing 0 in FFXIV game coordinates.</summary>
    public static readonly Vector3[] ArrowVertices3D = [new(0, 0, 1), new(1, 0, -1), new(0, 0, -0.5f), new(-1, 0, -1)];

    private Formation? SelectedFormation =>
        _selFormation >= 0 && _selFormation < _config.Formations.Count
            ? _config.Formations[_selFormation] : null;

    public FormationWidget(Configuration config, ConfigSync configSync, FileDialogService fileDialogService, FormationManager formationManager, IpcProvider ipcProvider, WindowManager windows,
        AutoFormationWidget autoFormation) {
        _config = config;
        _configSync = configSync;
        _fileDialogService = fileDialogService;
        _formationManager = formationManager;
        _ipcProvider = ipcProvider;
        _windows = windows;
        _autoFormation = autoFormation;
    }

    private const float MinListWidth = 150f, MinDetailsWidth = 260f, MinCenterWidth = 200f;

    private static float Scale => ImGuiHelpers.GlobalScale;

    private static float CollapsedStripWidth => ImGui.GetFrameHeight() * 1.4f + ImGui.GetStyle().WindowPadding.X * 2;

    /// <summary>Two tabs: the saved formations editor, and Auto Formation (shapes generated on the fly).</summary>
    public override void Draw() {
        var detached = _config.AutoFormation?.Detached == true;
        // docked back from its window: show the tab it went back to
        var selectAuto = _autoFormationWasDetached && !detached;
        _autoFormationWasDetached = detached;

        var autoFormation = false;
        using (var bar = ImRaii.TabBar("##FormationTabs")) {
            if (bar) {
                using (var tab = ImRaii.TabItem("Editor##FormationEditorTab")) {
                    if (tab) DrawEditor();
                }
                using (var tab = ImRaii.TabItem("Auto Formation##AutoFormationTab", selectAuto ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None)) {
                    if (tab) {
                        if (detached) {
                            DrawAutoFormationDetachedNotice();
                        } else {
                            autoFormation = true;
                            _autoFormationShown = true;
                            _autoFormation.Draw();
                        }
                    }
                }
            }
        }
        if (!autoFormation) HideAutoFormation();
    }

    private void DrawAutoFormationDetachedNotice() {
        switch (PageHeader.DrawDetachedNotice("AutoFormationDetached", FontAwesomeIcon.DrawPolygon, "Auto Formation")) {
            case PageHeader.NoticeAction.ShowWindow:
                _windows.Open<AutoFormationWindow>();
                break;
            case PageHeader.NoticeAction.Dock:
                _autoFormation.SetDetached(false);
                break;
        }
    }

    public override void OnHide() => HideAutoFormation();

    /// <summary>Leaving the tab stops any position picking (the preview stops by itself when nothing draws it).</summary>
    private void HideAutoFormation() {
        if (!_autoFormationShown) return;
        _autoFormationShown = false;
        if (_config.AutoFormation?.Detached != true)
            _autoFormation.OnHide();
    }

    private void DrawEditor() {
        var avail = ImGui.GetContentRegionAvail();
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var splitterWidth = 6f * Scale;

        var leftCollapsed = _config.FormationEditorListCollapsed;
        var rightCollapsed = _config.FormationEditorDetailsCollapsed;
        var leftWidth = leftCollapsed ? CollapsedStripWidth : _config.FormationEditorListWidth * Scale;
        var rightWidth = rightCollapsed ? CollapsedStripWidth : _config.FormationEditorDetailsWidth * Scale;

        // keep room for the plot on a narrow window: shrink the side panels, not below their minimum
        var fixedParts = (leftCollapsed ? 0 : splitterWidth + spacing) + (rightCollapsed ? 0 : splitterWidth + spacing) + spacing * 2;
        var overflow = leftWidth + rightWidth + MinCenterWidth * Scale + fixedParts - avail.X;
        if (overflow > 0 && !rightCollapsed) {
            var cut = MathF.Max(0, MathF.Min(overflow, rightWidth - MinDetailsWidth * Scale));
            rightWidth -= cut;
            overflow -= cut;
        }
        if (overflow > 0 && !leftCollapsed)
            leftWidth -= MathF.Max(0, MathF.Min(overflow, leftWidth - MinListWidth * Scale));

        using (ImRaii.Child("##FormationEditorList", new Vector2(leftWidth, 0), true)) {
            if (leftCollapsed) DrawListStrip();
            else DrawLeftPanel();
        }

        ImGui.SameLine();
        if (!leftCollapsed) {
            if (Splitter("##FormationListSplitter", splitterWidth, ImGui.GetIO().MouseDelta.X, out var delta))
                _config.FormationEditorListWidth = MathF.Max(MinListWidth, leftWidth / Scale + delta / Scale);
            ImGui.SameLine();
        }

        var centerWidth = ImGui.GetContentRegionAvail().X - rightWidth - (rightCollapsed ? 0 : splitterWidth + spacing) - spacing;
        using (ImRaii.Child("##FormationEditorPlot", new Vector2(MathF.Max(1, centerWidth), 0), true)) {
            DrawMiddlePanel();
        }

        ImGui.SameLine();
        if (!rightCollapsed) {
            if (Splitter("##FormationDetailsSplitter", splitterWidth, -ImGui.GetIO().MouseDelta.X, out var delta))
                _config.FormationEditorDetailsWidth = MathF.Max(MinDetailsWidth, rightWidth / Scale + delta / Scale);
            ImGui.SameLine();
        }

        using (ImRaii.Child("##FormationEditorDetails", new Vector2(rightWidth, 0), true)) {
            if (rightCollapsed) DrawDetailsStrip();
            else DrawRightPanel();
        }

        HandleHistoryShortcuts();
        TrackHistory();
    }

    /// <summary>Vertical drag handle. True while dragged (<paramref name="delta"/> = width change); saves the layout on release.</summary>
    private bool Splitter(string id, float width, float dragDelta, out float delta) {
        delta = 0;
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, Vector2.Zero))
            ImGui.InvisibleButton(id, new Vector2(width, -1));
        if (ImGui.IsItemHovered() || ImGui.IsItemActive())
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
        if (ImGui.IsItemDeactivated())
            _configSync.Save(); // once per drag, not every frame
        if (!ImGui.IsItemActive() || !ImGui.IsMouseDragging(ImGuiMouseButton.Left)) return false;
        delta = dragDelta;
        return delta != 0;
    }

    private void SetListCollapsed(bool collapsed) {
        _config.FormationEditorListCollapsed = collapsed;
        _configSync.Save();
    }

    private void SetDetailsCollapsed(bool collapsed) {
        _config.FormationEditorDetailsCollapsed = collapsed;
        _configSync.Save();
    }

    /// <summary>Muted upper-case title with a button aligned to the right of the panel.</summary>
    private static bool PanelHeader(string title, FontAwesomeIcon icon, string id, string tooltip) {
        ImGui.AlignTextToFramePadding();
        ImUi.TextMuted(title);
        ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetContentRegionMax().X - ImUi.GetIconButtonWidth(icon)));
        return ImUi.IconButton(icon, id, tooltip);
    }

    private void SelectFormation(int index) {
        if (_selFormation == index) return;
        _selFormation = index;
        _selPoint = -1;
        ResetHistory();
    }

    private void AddFormation() {
        if (string.IsNullOrWhiteSpace(_newFmName)) return;
        var trimmed = _newFmName.Trim();
        if (_config.Formations.Any(f => f.Name.Equals(trimmed, StringComparison.OrdinalIgnoreCase))) return;
        _config.Formations.Add(new Formation { Name = trimmed });
        SelectFormation(_config.Formations.Count - 1);
        _newFmName = string.Empty;

        _configSync.Save();
    }
}
