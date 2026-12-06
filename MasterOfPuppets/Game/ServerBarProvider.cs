using System;

using Dalamud.Game.Gui.Dtr;
// using Dalamud.Game.Text.SeStringHandling;
// using Dalamud.Game.Text.SeStringHandling.Payloads;

namespace MasterOfPuppets;

[AutoConstruct]
internal sealed partial class ServerBarProvider : IDisposable {
    private readonly Configuration _config;
    private readonly KeyboardBroadcastManager _keyboardBroadcast;
    private readonly IUiNavigator _ui;

    public readonly IDtrBarEntry _keyBroadcastDtrBarEntry = DalamudApi.DtrBar.Get("mop-keybroadcast");

    [AutoPostConstruct]
    private void Initialize() {
        _keyBroadcastDtrBarEntry.OnClick += OnKeyBroadcastBarClick;
        _keyboardBroadcast.CaptureChanged += Update;
        _keyBroadcastDtrBarEntry.Shown = _config.ShowKeyBroadcastBarInfo;
        _keyBroadcastDtrBarEntry.Text = _keyboardBroadcast.IsCapturing ? "KB: On" : "KB: Off";
        // _keyBroadcastDtrBarEntry.Text = $"{SeIconChar.BoxedLetterM.ToIconString()}{SeIconChar.BoxedLetterO.ToIconString()}{SeIconChar.BoxedLetterP.ToIconString()}";
        _keyBroadcastDtrBarEntry.Tooltip = "Mop Key Broadcast: left click to toggle, right click to open window";

        // var icon = new IconPayload(Plugin.KeyboardBroadcastManager.IsCapturing
        //                     ? BitmapFontIcon.ControllerButton1
        //                     : BitmapFontIcon.ControllerButton0);

        // var payloadText = new TextPayload(Plugin.KeyboardBroadcastManager.IsCapturing ? "On" : "Off");
        // _keyBroadcastDtrBarEntry.Text = new SeString(new TextPayload("KB:"), icon, payloadText);
    }

    private void OnKeyBroadcastBarClick(DtrInteractionEvent ev) {
        if (ev.ClickType == MouseClickType.Left) {
            _keyboardBroadcast.ToggleBroadcast();

        } else if (ev.ClickType == MouseClickType.Right) {
            _ui.ToggleMainWindow();
        }
        // if (ev.ModifierKeys.HasFlag(ClickModifierKeys.Ctrl))
    }

    public void Dispose() {
        _keyboardBroadcast.CaptureChanged -= Update;
        _keyBroadcastDtrBarEntry.OnClick -= OnKeyBroadcastBarClick;
        _keyBroadcastDtrBarEntry.Remove();
    }

    public void Update() {
        _keyBroadcastDtrBarEntry.Shown = _config.ShowKeyBroadcastBarInfo;
        _keyBroadcastDtrBarEntry.Text = _keyboardBroadcast.IsCapturing ? "KB: On" : "KB: Off";
    }
}
