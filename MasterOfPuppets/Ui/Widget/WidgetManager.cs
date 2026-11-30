using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Interface;

namespace MasterOfPuppets;

/// <summary>
/// Pages of one host window. A page is either docked (drawn in the host when selected) or detached
/// (drawn in its own window). Detached is a saved preference (<see cref="Configuration.DetachedPages"/>,
/// "ownerId/pageId"): closing the page's window keeps it detached; only "dock back" returns it to the host.
/// A page has a single instance, shown in at most one place.
/// </summary>
public sealed class WidgetManager {
    private static readonly PageHeader.Action[] DockedActions = [new(FontAwesomeIcon.ExternalLinkAlt, "Open in a new window")];
    private static readonly PageHeader.Action[] DetachedActions = [
        new(FontAwesomeIcon.WindowRestore, "Show its window"),
        new(FontAwesomeIcon.SignInAlt, "Dock back here"),
    ];

    private readonly string _ownerId;
    private readonly WindowManager? _windows;
    private readonly List<WidgetEntry> _widgets = new();
    private readonly Dictionary<WidgetEntry, DetachedWidgetWindow> _pageWindows = new();
    private WidgetEntry? _current;

    public IReadOnlyList<WidgetEntry> Widgets => _widgets;
    public WidgetEntry? Current => _current;
    public string? CurrentId => _current?.Id;

    /// <param name="ownerId">Unique per host; part of the saved keys and of the page windows' ImGui ids.</param>
    /// <param name="windows">Pass to allow detaching pages into their own windows.</param>
    public WidgetManager(string ownerId, WindowManager? windows = null) {
        _ownerId = ownerId;
        _windows = windows;
    }

    public bool CanDetach => _windows != null;

    public void Add(string id, string title, FontAwesomeIcon icon, Func<Widget> factory, Vector2? windowSize = null) =>
        _widgets.Add(new WidgetEntry(id, () => title, icon, factory, windowSize));

    /// <summary>Use for localized titles, so a language change is picked up on the next frame.</summary>
    public void Add(string id, Func<string> title, FontAwesomeIcon icon, Func<Widget> factory, Vector2? windowSize = null) =>
        _widgets.Add(new WidgetEntry(id, title, icon, factory, windowSize));

    private string Key(WidgetEntry entry) => $"{_ownerId}/{entry.Id}";

    // navigation

    /// <summary>Sidebar items for every page; detached ones get a trailing marker.</summary>
    public List<SidebarNav.Item> ToNavItems() {
        var items = new List<SidebarNav.Item>(_widgets.Count);
        foreach (var entry in _widgets)
            items.Add(ToNavItem(entry));
        return items;
    }

    public SidebarNav.Item ToNavItem(WidgetEntry entry) =>
        new(entry.Id, entry.Title, entry.Icon, IsDetached(entry) ? FontAwesomeIcon.ExternalLinkAlt : FontAwesomeIcon.None);

    public WidgetEntry? Find(string id) {
        foreach (var entry in _widgets) {
            if (entry.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                return entry;
        }
        return null;
    }

    /// <summary>Makes the page current in the host. Returns false if there is no such page.</summary>
    public bool Show(string id) {
        var entry = Find(id);
        if (entry == null)
            return false;

        if (_current == entry)
            return true;

        if (_current is { IsCreated: true } && !IsDetached(_current))
            _current.Instance.Hide();

        _current = entry;
        if (!IsDetached(entry))
            entry.Instance.Show();
        return true;
    }

    /// <summary>Fires OnHide on the current page (e.g. host window closed) unless it lives in its own window.</summary>
    public void HideCurrent() {
        if (_current is { IsCreated: true } && !IsDetached(_current))
            _current.Instance.Hide();
    }

    // detach

    public bool IsDetached(WidgetEntry entry) => _windows != null && _windows.IsDetachedKey(Key(entry));

    public bool IsWindowOpen(WidgetEntry entry) => _pageWindows.TryGetValue(entry, out var window) && window.IsOpen;

    /// <summary>Moves the page to its own window (saved) and opens it.</summary>
    public void Detach(WidgetEntry entry) {
        if (_windows == null)
            return;

        if (entry.IsCreated && entry.Instance.IsShown)
            entry.Instance.Hide(); // its window shows it again
        _windows.SetDetachedKey(Key(entry), true);
        OpenWindow(entry);
    }

    /// <summary>Returns the page to the host (saved) and closes its window.</summary>
    public void Dock(WidgetEntry entry) {
        if (_windows == null)
            return;

        _windows.SetDetachedKey(Key(entry), false);
        if (_pageWindows.TryGetValue(entry, out var window))
            window.IsOpen = false; // OnClose hides the instance; the host shows it again if it is current
    }

    /// <summary>Opens the page's own window, whether or not the page is detached (e.g. page disabled in the menu).</summary>
    public void OpenWindow(WidgetEntry entry, bool focus = true) {
        if (_windows == null)
            return;

        var window = GetPageWindow(entry);
        window.IsOpen = true;
        if (focus)
            window.BringToFront();
    }

    public void CloseWindow(WidgetEntry entry) {
        if (_pageWindows.TryGetValue(entry, out var window))
            window.IsOpen = false;
    }

    private DetachedWidgetWindow GetPageWindow(WidgetEntry entry) {
        if (_pageWindows.TryGetValue(entry, out var window))
            return window;

        window = new DetachedWidgetWindow(_ownerId, entry, Dock);
        _pageWindows[entry] = window;
        _windows!.AddWindow(window);
        return window;
    }

    // drawing

    /// <summary>Page header (title + detach actions), then the current page, or a notice if it lives in its own window.</summary>
    public void DrawCurrent() {
        if (_current == null) {
            if (_widgets.Count == 0)
                return;
            Show(_widgets[0].Id);
        }

        var entry = _current!;
        var detached = IsDetached(entry);
        var subtitle = !detached && entry.IsCreated ? entry.Instance.Subtitle : null;

        var actions = CanDetach ? (detached ? DetachedActions : DockedActions) : [];
        var clicked = PageHeader.Draw($"{_ownerId}_{entry.Id}", entry.Icon, entry.Title, subtitle, actions);
        if (clicked >= 0) {
            if (!detached) Detach(entry);
            else if (clicked == 0) OpenWindow(entry);
            else Dock(entry);
            return;
        }

        if (detached) {
            switch (PageHeader.DrawDetachedNotice($"{_ownerId}_{entry.Id}", entry.Icon, entry.Title)) {
                case PageHeader.NoticeAction.ShowWindow: OpenWindow(entry); break;
                case PageHeader.NoticeAction.Dock: Dock(entry); break;
            }
            return;
        }

        // (re)show: after HideCurrent (host closed and reopened) or after the page was docked back
        entry.Instance.Show();
        entry.Instance.DrawInternal();
    }
}
