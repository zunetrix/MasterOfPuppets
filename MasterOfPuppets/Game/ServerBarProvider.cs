using System;

using Dalamud.Game.Gui.Dtr;
// using Dalamud.Game.Text.SeStringHandling;
// using Dalamud.Game.Text.SeStringHandling.Payloads;

using MasterOfPuppets.Ipc;

namespace MasterOfPuppets;

internal sealed class ServerBarProvider : IDisposable {
    private readonly Configuration _config;
    private readonly IpcProvider _ipcProvider;
    private readonly KeyboardBroadcastManager _keyboardBroadcast;
    private readonly IUiNavigator _ui;

    public readonly IDtrBarEntry _keyBroadcastDtrBarEntry = DalamudApi.DtrBar.Get("mop-keybroadcast");

    public ServerBarProvider(Configuration config, IpcProvider ipcProvider, KeyboardBroadcastManager keyboardBroadcast, IUiNavigator ui) {
        _config = config;
        _ipcProvider = ipcProvider;
        _keyboardBroadcast = keyboardBroadcast;
        _ui = ui;

        _keyBroadcastDtrBarEntry.OnClick += OnKeyBroadcastBarClick;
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
            _ipcProvider.ToggleKeyboardBroadcast();

        } else if (ev.ClickType == MouseClickType.Right) {
            _ui.ToggleMainWindow();
        }
        // if (ev.ModifierKeys.HasFlag(ClickModifierKeys.Ctrl))
    }

    public void Dispose() {
        _keyBroadcastDtrBarEntry.OnClick -= OnKeyBroadcastBarClick;
        _keyBroadcastDtrBarEntry.Remove();
    }

    public void Update() {
        _keyBroadcastDtrBarEntry.Shown = _config.ShowKeyBroadcastBarInfo;
        _keyBroadcastDtrBarEntry.Text = _keyboardBroadcast.IsCapturing ? "KB: On" : "KB: Off";
    }
}
