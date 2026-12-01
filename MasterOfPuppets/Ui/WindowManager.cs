using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

using Dalamud.Interface.Windowing;

using MasterOfPuppets.Debug;

namespace MasterOfPuppets;

/// <summary>
/// Owns the plugin's <see cref="WindowSystem"/>. Windows are registered with a factory and created on first use
/// (Open/Toggle/Get), so closed windows cost nothing until they are needed.
/// Pages (widgets of the main window) are opened by id with <see cref="OpenPage"/> / <see cref="TogglePage"/>:
/// in the main window, or in their own window when the user detached them.
/// </summary>
public sealed class WindowManager : IDisposable {
    private readonly Configuration _config;
    private readonly WindowSystem _windowSystem = new(Plugin.Name);
    private readonly Dictionary<Type, Func<Window>> _factories = new();
    private readonly Dictionary<Type, Window> _windows = new();
    private readonly List<Action> _eager = new();

    // windows added at runtime (page windows) or created during Draw; applied before the next Draw,
    // since a click inside WindowSystem.Draw must not change its window list mid-iteration
    private readonly List<Window> _pending = new();
    private bool _drawing;

    // (pageId, toggle) -> handled
    private Func<string, bool, bool>? _pageHandler;

    // pageId -> handled (toggles the page in its own window)
    private Func<string, bool>? _pageWindowHandler;

    internal WindowManager(Plugin plugin) {
        _config = plugin.Config;

        // hub: always created, it hosts the pages
        Register(() => new MainWindow(plugin, this), eager: true);
        Register(() => new MacroEditorWindow(plugin, this));
        Register(() => new MacroBatchEditorWindow(plugin));
        Register(() => new MacroQueueWindow(plugin));
        Register(() => new ChangelogWindow(plugin));
        Register(() => new MacroImportExportWindow(plugin));
        Register(() => new IconPickerDialogWindow());
        Register(() => new DebugWindow(plugin, this));

        // overlays decide visibility in DrawConditions, so they must exist from the start
        Register(() => new AetheryteOverlayWindow(plugin), eager: true);
        Register(() => new HousingOverlayWindow(plugin), eager: true);

        foreach (var create in _eager)
            create();
    }

    private void Register<T>(Func<T> factory, bool eager = false) where T : Window {
        _factories[typeof(T)] = factory;
        if (eager)
            _eager.Add(() => Get<T>());
    }

    // windows

    /// <summary>Returns the window, creating and registering it on first call. Does not open it.</summary>
    public T Get<T>() where T : Window {
        if (_windows.TryGetValue(typeof(T), out var existing))
            return (T)existing;

        if (!_factories.TryGetValue(typeof(T), out var factory))
            throw new InvalidOperationException($"Window {typeof(T).Name} is not registered");

        var window = (T)factory();
        _windows[typeof(T)] = window;
        AddWindow(window);
        return window;
    }

    /// <summary>Returns the window only if it was already created.</summary>
    public bool TryGet<T>([NotNullWhen(true)] out T? window) where T : Window {
        if (_windows.TryGetValue(typeof(T), out var existing)) {
            window = (T)existing;
            return true;
        }
        window = null;
        return false;
    }

    public bool IsOpen<T>() where T : Window => TryGet<T>(out var window) && window.IsOpen;

    public T Open<T>(bool focus = true) where T : Window {
        var window = Get<T>();
        window.IsOpen = true;
        if (focus)
            window.BringToFront();
        return window;
    }

    public T Toggle<T>() where T : Window {
        var window = Get<T>();
        window.Toggle();
        return window;
    }

    public void Close<T>() where T : Window {
        if (TryGet<T>(out var window))
            window.IsOpen = false;
    }

    /// <summary>Registers a window created outside the factories (page windows).</summary>
    internal void AddWindow(Window window) {
        if (_drawing) _pending.Add(window);
        else if (!_windowSystem.Windows.Contains(window)) _windowSystem.AddWindow(window);
    }

    // pages

    internal void SetPageHandler(Func<string, bool, bool> handler) => _pageHandler = handler;

    /// <summary>Shows a page (see <see cref="Pages"/>): in the main window, or in its own window if detached.</summary>
    public void OpenPage(string pageId) => _pageHandler?.Invoke(pageId, false);

    /// <summary>Like <see cref="OpenPage"/>, but closes it if it is already showing.</summary>
    public void TogglePage(string pageId) => _pageHandler?.Invoke(pageId, true);

    internal void SetPageWindowHandler(Func<string, bool> handler) => _pageWindowHandler = handler;

    /// <summary>Toggles a page in its own window, detaching it from the main window (saved, like the "open in a new window" button).
    /// Returns false if there is no such page.</summary>
    public bool TogglePageWindow(string pageId) => _pageWindowHandler?.Invoke(pageId) ?? false;

    // detached pages (saved preference)

    internal bool IsDetachedKey(string key) => _config.DetachedPages.Contains(key);

    internal void SetDetachedKey(string key, bool detached) {
        if (detached == IsDetachedKey(key))
            return;

        if (detached) _config.DetachedPages.Add(key);
        else _config.DetachedPages.Remove(key);
        _config.Save();
    }

    // drawing

    public void Draw() {
        if (_pending.Count > 0) {
            foreach (var window in _pending.Where(w => !_windowSystem.Windows.Contains(w)))
                _windowSystem.AddWindow(window);
            _pending.Clear();
        }

        if (!DalamudApi.PlayerState.IsLoaded) return;

        _drawing = true;
        try {
            _windowSystem.Draw();
        } finally {
            _drawing = false;
        }
    }

    public void Dispose() {
        _pending.Clear();
        _windowSystem.RemoveAllWindows();
        foreach (var window in _windows.Values) {
            if (window is IDisposable disposable)
                disposable.Dispose();
        }
        _windows.Clear();
    }
}
