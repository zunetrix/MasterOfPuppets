using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace MasterOfPuppets.Debug;

public class DebugWindow : ThemedWindow {
    private readonly WidgetManager _widgetManager;
    private readonly SidebarNav _nav = new("Debug", 200f);

    public DebugWindow(Plugin plugin, WindowManager windows) : base($"{Plugin.Name} Debug###DebugWindow") {
        Size = ImGuiHelpers.ScaledVector2(550, 450);
        SizeCondition = ImGuiCond.FirstUseEver;

        _widgetManager = new WidgetManager(nameof(DebugWindow), windows);
        _widgetManager.Add("General", "General", FontAwesomeIcon.InfoCircle, () => new GeneralDebugWidget(plugin.Config, plugin.ChatWatcher, plugin.ConfigSync));
        _widgetManager.Add("Actions", "Actions", FontAwesomeIcon.Bolt, () => new ActionsDebugWidget(plugin.IpcProvider));
        _widgetManager.Add("Hotbar", "Hotbar", FontAwesomeIcon.Th, () => new HotbarDebugWidget());
        _widgetManager.Add("HotbarPet", "Hotbar Pet", FontAwesomeIcon.Paw, () => new HotbarPetDebugWidget());
        _widgetManager.Add("Movement", "Movement", FontAwesomeIcon.Running, () => new MovementDebugWidget(plugin.MovementManager));
        _widgetManager.Add("Target", "Target", FontAwesomeIcon.Crosshairs, () => new TargetDebugWidget(plugin.IpcProvider));
        _widgetManager.Add("Inventory", "Inventory", FontAwesomeIcon.BoxOpen, () => new InventoryDebugWidget(plugin));
        _widgetManager.Add("UiElement", "Ui Element", FontAwesomeIcon.Shapes, () => new UiElementDebugWidget(plugin, windows));
        _widgetManager.Add("UiAnimation", "Ui Animation", FontAwesomeIcon.Film, () => new UiAnimationDebugWidget());
        _widgetManager.Add("GameUi", "Game Ui Debug", FontAwesomeIcon.Gamepad, () => new GameUiDebugWidget(plugin.GameRenderManager, plugin.GameCameraManager));
        _widgetManager.Add("DragAndDrop", "Drag And Drop", FontAwesomeIcon.HandPaper, () => new DragAndDropDebugWidget());
        _widgetManager.Add("ConflictingPlugin", "Conflicting Plugin", FontAwesomeIcon.ExclamationTriangle, () => new ConflictingPluginDebugWidget());
        _widgetManager.Add("FontAwesome", "Font Awesome", FontAwesomeIcon.Font, () => new FontAwesomeDebugWidget());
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
