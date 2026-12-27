using System;
using System.Collections.Generic;
using System.Linq;

using Dalamud.Interface;
using Dalamud.Plugin.Services;

namespace MasterOfPuppets.Bars;

/// <summary>
/// The bars kept in <see cref="Configuration.Bars"/>. Every change goes through <see cref="ConfigSync.Save"/>, so every
/// client has the same bars; each bar's condition decides where it shows. Reads the list on each access: a config sync
/// replaces it.
/// </summary>
internal sealed class MopBarStore : IBarStore {
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;

    public MopBarStore(Configuration config, ConfigSync configSync) {
        _config = config;
        _configSync = configSync;
    }

    /// <summary>Set while the bars are drawn: the ones not hidden on this client. The page and the editor see all of them.</summary>
    public IList<BarConfig>? Drawn { get; set; }

    public IList<BarConfig> Bars => Drawn ?? _config.Bars;

    public void Save() => _configSync.Save();
}

/// <summary>
/// The plugin's bars: draws them while a character is logged in, owns their editor, and opens an item there when it is
/// right-clicked on a bar. The Bars page lists them (<see cref="BarsWidget"/>).
/// </summary>
internal sealed class MopBars : IDisposable {
    private readonly IUiBuilder _uiBuilder;
    private readonly MopBarStore _store;
    private readonly BarVisibility _visibility = new();

    public MopBars(IUiBuilder uiBuilder, ITextureProvider textures, Configuration config, ConfigSync configSync,
        MacroHandler macroHandler, WindowManager windows, CustomIconFolder customIcons) {
        _uiBuilder = uiBuilder;
        _store = new MopBarStore(config, configSync);
        Service = new BarsService(_store, textures,
            new MopBarCommandRunner(macroHandler), new MopBarConditionEvaluator(config), customIcons);
        Editor = new BarEditorWindow("Bar Editor###MopBarEditor", Service, new MopBarConditionCatalog(config),
            (icon, picked) => windows.Get<IconPickerDialogWindow>().Open(icon, customIcons, picked));
        windows.AddWindow(Editor);
        List = new BarListView(Editor);

        Service.ItemContextRequested += OnItemContextRequested;
        _uiBuilder.Draw += Draw;
    }

    public BarsService Service { get; }
    public BarEditorWindow Editor { get; }
    public BarListView List { get; }

    /// <summary>False when /mop bars off hides every bar on this client.</summary>
    public bool AllVisible => Service.Enabled;

    /// <summary>Bars hidden one by one on this client with /mop bars off &lt;name&gt;.</summary>
    public int HiddenCount => _store.Bars.Count(_visibility.IsHidden);

    /// <summary>Shows or hides every bar on this client (null = toggle). Bars hidden by name stay hidden.</summary>
    public void SetAllVisible(bool? visible) => OnFramework(() => {
        Service.Enabled = visible ?? !Service.Enabled;
        PrintState("Bars", Service.Enabled);
        if (Service.Enabled && HiddenCount > 0)
            Chat.Print($"MOP: {HiddenCount} bar(s) still hidden by name (/mop bars on \"name\")");
    });

    /// <summary>Shows or hides the bars with this name on this client (null = toggle).</summary>
    public void SetVisible(string name, bool? visible) => OnFramework(() => {
        var bars = BarVisibility.FindByName(_store.Bars, name);
        if (bars.Count == 0) {
            var names = _store.Bars.Where(b => b.Name.Length > 0).Select(b => $"\"{b.Name}\"").Distinct().ToList();
            Chat.PrintError($"MOP: no bar named \"{name}\". {(names.Count > 0 ? $"Bars: {string.Join(", ", names)}" : "There are no named bars.")}");
            return;
        }

        var show = visible ?? bars.All(_visibility.IsHidden);
        _visibility.Set(bars, show);
        PrintState($"Bar {bars[0].Name}", show);
        if (show && WhyNotShown(bars) is { } reason)
            Chat.Print($"MOP: the bar is still not on screen: {reason}");
    });

    /// <summary>Undoes every /mop bars off, for all bars and by name.</summary>
    public void ShowAll() {
        _visibility.Clear();
        Service.Enabled = true;
    }

    private string? WhyNotShown(List<BarConfig> bars) {
        if (!Service.Enabled) return "all bars are hidden (/mop bars on)";
        if (bars.Any(Service.IsShown)) return null;
        return bars.Any(b => b.Enabled) ? "its condition is false on this client" : "it is turned off in the Bars page";
    }

    private static void PrintState(string name, bool on) =>
        DalamudApi.ChatGui.Print("", $"MOP: {name} {(on ? "ON" : "OFF")}", on ? Style.Colors.SeGreen : Style.Colors.SeRed);

    // a macro may run the command from another thread; the bars are drawn on this one
    private static void OnFramework(Action action) => _ = DalamudApi.Framework.RunOnFrameworkThread(action);

    private void Draw() {
        if (!DalamudApi.PlayerState.IsLoaded)
            return;

        _store.Drawn = _visibility.Filter(_store.Bars);
        try {
            Service.Draw();
        } finally {
            _store.Drawn = null;
        }
    }

    private void OnItemContextRequested(BarConfig bar, BarItem item) => Editor.Open(bar, item);

    public void Dispose() {
        _uiBuilder.Draw -= Draw;
        Service.ItemContextRequested -= OnItemContextRequested;
    }
}
