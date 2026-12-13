using System;
using System.Collections.Generic;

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

    public IList<BarConfig> Bars => _config.Bars;

    public void Save() => _configSync.Save();
}

/// <summary>
/// The plugin's bars: draws them while a character is logged in, owns their editor, and opens an item there when it is
/// right-clicked on a bar. The Bars page lists them (<see cref="BarsWidget"/>).
/// </summary>
internal sealed class MopBars : IDisposable {
    private readonly IUiBuilder _uiBuilder;

    public MopBars(IUiBuilder uiBuilder, ITextureProvider textures, Configuration config, ConfigSync configSync,
        MacroHandler macroHandler, WindowManager windows) {
        _uiBuilder = uiBuilder;
        Service = new BarsService(new MopBarStore(config, configSync), textures,
            new MopBarCommandRunner(macroHandler), new MopBarConditionEvaluator(config));
        Editor = new BarEditorWindow("Bar Editor###MopBarEditor", Service, new MopBarConditionCatalog(config),
            (icon, picked) => windows.Get<IconPickerDialogWindow>().Open(icon, picked));
        windows.AddWindow(Editor);
        List = new BarListView(Editor);

        Service.ItemContextRequested += OnItemContextRequested;
        _uiBuilder.Draw += Draw;
    }

    public BarsService Service { get; }
    public BarEditorWindow Editor { get; }
    public BarListView List { get; }

    private void Draw() {
        if (DalamudApi.PlayerState.IsLoaded)
            Service.Draw();
    }

    private void OnItemContextRequested(BarConfig bar, BarItem item) => Editor.Open(bar, item);

    public void Dispose() {
        _uiBuilder.Draw -= Draw;
        Service.ItemContextRequested -= OnItemContextRequested;
    }
}
