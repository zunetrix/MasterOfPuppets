using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Game.Gui.Dtr;
// using Dalamud.Game.Text;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Utility;

using MasterOfPuppets.Ipc;

namespace MasterOfPuppets;

/// <summary>
/// One MoP entry in the server info bar: the boxed letters M O P, drawn green while key broadcast or shop mirror is
/// on (the modes where this client leads the others). Left click opens a popup with the on/off buttons of the main
/// window's Commands page, which do the same thing: key broadcast and shop mirror on this client, render and VFX
/// hack on the other clients, fixed weather on every client. Ctrl + left click toggles key broadcast directly.
/// Right click opens the main window.
/// </summary>
[AutoConstruct]
internal sealed partial class ServerBarProvider : IDisposable {
    private const string PopupId = "###MopServerBarPopup";
    private static readonly string DisplayText = "MoP";
    //SeIconChar.BoxedLetterM.ToIconString() + SeIconChar.BoxedLetterO.ToIconString() + SeIconChar.BoxedLetterP.ToIconString();

    private readonly Configuration _config;
    private readonly KeyboardBroadcastManager _keyboardBroadcast;
    private readonly NpcPurchaseMirror _shopMirror;
    private readonly IpcProvider _ipcProvider;
    private readonly IUiNavigator _ui;

    private readonly IDtrBarEntry _entry = DalamudApi.DtrBar.Get("Master Of Puppets");
    private CmdGrid.ToggleEntry[] _buttons = [];
    /// <summary>Last state written to the entry: the text is only rebuilt when it changes.</summary>
    private (bool Shown, bool Broadcast, bool Mirror)? _shownState;
    /// <summary>Set by a click (game thread), consumed by the next draw.</summary>
    private Vector2? _openPopupAt;

    [AutoPostConstruct]
    private void Initialize() {
        // same entries as the Commands page TOGGLES section
        _buttons = [
            new(FontAwesomeIcon.Keyboard, "Key Broadcast", "/mop keybroadcast on", "/mop keybroadcast off", _keyboardBroadcast.EnableBroadcast, _keyboardBroadcast.DisableBroadcast),
            new(FontAwesomeIcon.ShoppingCart, "Shop Mirror", "Other clients buy what you buy at NPCs (this client only)\n/mop shopmirror on", "/mop shopmirror off", () => _shopMirror.SetEnabled(true), () => _shopMirror.SetEnabled(false)),
            new(FontAwesomeIcon.Desktop, "RenderHack", "/mop renderhack on", "/mop renderhack off", _ipcProvider.EnableRenderHack, _ipcProvider.DisableRenderHack),
            new(FontAwesomeIcon.Magic, "VfxHack", "/mop vfxhack on", "/mop vfxhack off", _ipcProvider.EnableVfxHack, _ipcProvider.DisableVfxHack),
            new(FontAwesomeIcon.Sun, "Fixed Weather", "/mop weather on", "/mop weather off", _ipcProvider.EnableFixedWeather, _ipcProvider.DisableFixedWeather),
        ];

        _entry.OnClick += OnClick;
        DalamudApi.PluginInterface.UiBuilder.Draw += DrawPopup;
        // event driven: whoever changes them (commands, Commands page, IPC, this popup)
        _keyboardBroadcast.CaptureChanged += OnStateChanged;
        _shopMirror.EnabledChanged += OnStateChanged;
        // saves and configs received from the other clients (ShowServerBarEntry)
        _config.OnConfigurationChanged += OnStateChanged;
        Update();
    }

    public void Dispose() {
        _config.OnConfigurationChanged -= OnStateChanged;
        _shopMirror.EnabledChanged -= OnStateChanged;
        _keyboardBroadcast.CaptureChanged -= OnStateChanged;
        DalamudApi.PluginInterface.UiBuilder.Draw -= DrawPopup;
        _entry.OnClick -= OnClick;
        _entry.Remove();
    }

    // the config can be saved from any thread: the entry is changed on the framework thread
    private void OnStateChanged() => DalamudApi.Framework.RunOnFrameworkThread(Update);

    /// <summary>Applies the current state to the entry (cheap when nothing changed).</summary>
    private void Update() {
        var state = (Shown: _config.ShowServerBarEntry, Broadcast: _keyboardBroadcast.IsCapturing, Mirror: _shopMirror.Enabled);
        if (_shownState == state) return;
        _shownState = state;

        _entry.Shown = state.Shown;
        if (!state.Shown) return;

        // built with Lumina's SeStringBuilder; the DTR entry still takes Dalamud's SeString, hence the conversion
        using var builder = new RentedSeStringBuilder();
        var green = state.Broadcast || state.Mirror;
        // UIColor row: the same green as the "MOP: ... ON" chat messages
        if (green) builder.PushColorType(Style.Colors.SeGreen);
        builder.Append(DisplayText);
        if (green) builder.PopColorType();
        _entry.Text = builder.ToReadOnlySeString().ToDalamudString();

        var active = new List<string>();
        if (state.Broadcast) active.Add("Key Broadcast");
        if (state.Mirror) active.Add("Shop Mirror");
        _entry.Tooltip = (active.Count > 0 ? $"On: {string.Join(", ", active)}\n" : "") +
                         "Click: toggles\nCtrl + click: key broadcast on/off\nRight click: main window";
    }

    private void OnClick(DtrInteractionEvent ev) {
        if (ev.ClickType == MouseClickType.Right) {
            _ui.ToggleMainWindow();
        } else if (ev.ClickType == MouseClickType.Left && ev.ModifierKeys.HasFlag(ClickModifierKeys.Ctrl)) {
            _keyboardBroadcast.ToggleBroadcast();
        } else if (ev.ClickType == MouseClickType.Left) {
            _openPopupAt = ev.Position;
        }
    }

    private void DrawPopup() {
        if (_openPopupAt is { } at) {
            _openPopupAt = null;
            ImGui.OpenPopup(PopupId);
            // the bar sits at the top right: open below the cursor, growing to the left on the right half
            var viewport = ImGui.GetMainViewport();
            var pivotX = at.X > viewport.Pos.X + viewport.Size.X / 2 ? 1f : 0f;
            ImGui.SetNextWindowPos(at + new Vector2(0, 14 * ImGuiHelpers.GlobalScale), ImGuiCond.Always, new Vector2(pivotX, 0));
        }

        using var popup = ImRaii.Popup(PopupId);
        if (!popup) return;

        CmdGrid.ToggleSection(Plugin.Name, _buttons);

        ImGui.Separator();
        if (ImUi.IconButton(FontAwesomeIcon.WindowMaximize, "mopBarMain")) {
            _ui.OpenMainWindow();
            ImGui.CloseCurrentPopup();
        }
        ImUi.ToolTip("Open the main window");
        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Cog, "mopBarSettings")) {
            _ui.ToggleSettings();
            ImGui.CloseCurrentPopup();
        }
        ImUi.ToolTip("Settings");
    }
}
