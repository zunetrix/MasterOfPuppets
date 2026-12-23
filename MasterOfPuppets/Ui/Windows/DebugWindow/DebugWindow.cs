using System;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using Microsoft.Extensions.DependencyInjection;

namespace MasterOfPuppets.Debug;

internal class DebugWindow : ThemedWindow {
    private readonly WidgetManager _widgetManager;
    private readonly SidebarNav _nav = new("Debug", 200f);

    public DebugWindow(WindowManager windows, IServiceProvider services) : base($"{Plugin.Name} Debug###MopDebugWindow") {
        Size = ImGuiHelpers.ScaledVector2(550, 450);
        SizeCondition = ImGuiCond.FirstUseEver;

        _widgetManager = new WidgetManager(nameof(DebugWindow), windows);
        _widgetManager.Add("General", "General", FontAwesomeIcon.InfoCircle, () => ActivatorUtilities.CreateInstance<GeneralDebugWidget>(services));
        _widgetManager.Add("Actions", "Actions", FontAwesomeIcon.Bolt, () => ActivatorUtilities.CreateInstance<ActionsDebugWidget>(services));
        _widgetManager.Add("Hotbar", "Hotbar", FontAwesomeIcon.Th, () => ActivatorUtilities.CreateInstance<HotbarDebugWidget>(services));
        _widgetManager.Add("HotbarPet", "Hotbar Pet", FontAwesomeIcon.Paw, () => ActivatorUtilities.CreateInstance<HotbarPetDebugWidget>(services));
        _widgetManager.Add("Movement", "Movement", FontAwesomeIcon.Running, () => ActivatorUtilities.CreateInstance<MovementDebugWidget>(services));
        _widgetManager.Add("Target", "Target", FontAwesomeIcon.Crosshairs, () => ActivatorUtilities.CreateInstance<TargetDebugWidget>(services));
        _widgetManager.Add("Inventory", "Inventory", FontAwesomeIcon.BoxOpen, () => ActivatorUtilities.CreateInstance<InventoryDebugWidget>(services));
        _widgetManager.Add("LogMessage", "Log Messages", FontAwesomeIcon.ListAlt, () => ActivatorUtilities.CreateInstance<LogMessageDebugWidget>(services));
        _widgetManager.Add("UiElement", "Ui Element", FontAwesomeIcon.Shapes, () => ActivatorUtilities.CreateInstance<UiElementDebugWidget>(services));
        _widgetManager.Add("UiAnimation", "Ui Animation", FontAwesomeIcon.Film, () => ActivatorUtilities.CreateInstance<UiAnimationDebugWidget>(services));
        _widgetManager.Add("GameUi", "Game Ui Debug", FontAwesomeIcon.Gamepad, () => ActivatorUtilities.CreateInstance<GameUiDebugWidget>(services));
        _widgetManager.Add("PerformanceUi", "Performance Ui", FontAwesomeIcon.Music, () => ActivatorUtilities.CreateInstance<PerformanceUiDebugWidget>(services));
        _widgetManager.Add("Bars", "Bars", FontAwesomeIcon.GripHorizontal, () => ActivatorUtilities.CreateInstance<BarsDebugWidget>(services));
        _widgetManager.Add("DragAndDrop", "Drag And Drop", FontAwesomeIcon.HandPaper, () => ActivatorUtilities.CreateInstance<DragAndDropDebugWidget>(services));
        _widgetManager.Add("ConflictingPlugin", "Conflicting Plugin", FontAwesomeIcon.ExclamationTriangle, () => ActivatorUtilities.CreateInstance<ConflictingPluginDebugWidget>(services));
        _widgetManager.Add("FontAwesome", "Font Awesome", FontAwesomeIcon.Font, () => ActivatorUtilities.CreateInstance<FontAwesomeDebugWidget>(services));
    }

    public override void OnClose() {
        _widgetManager.HideCurrent();
        base.OnClose();
    }

    public override void Draw() {
        var clicked = _nav.Draw(_widgetManager.ToNavItems(), _widgetManager.CurrentId);
        if (clicked != null)
            _widgetManager.Show(clicked);

        using var content = ImRaii.Child("##DebugContent", default, false, ImGuiWindowFlags.HorizontalScrollbar);
        if (content)
            _widgetManager.DrawCurrent();
    }
}
