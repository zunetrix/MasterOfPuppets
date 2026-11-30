using System;
using System.Numerics;

using Dalamud.Interface;

namespace MasterOfPuppets;

/// <summary>
/// Page metadata plus a lazily created instance. Reading <see cref="Title"/> or <see cref="Icon"/> does not create the widget.
/// </summary>
public sealed class WidgetEntry {
    public static readonly Vector2 DefaultWindowSize = new(600, 450);

    private readonly Func<string> _title;
    private readonly Func<Widget> _factory;
    private Widget? _instance;

    public string Id { get; }
    public string Title => _title();
    public FontAwesomeIcon Icon { get; }

    /// <summary>Initial size (unscaled) of the page's own window when it is opened detached.</summary>
    public Vector2 WindowSize { get; }

    public bool IsCreated => _instance != null;
    public Widget Instance => _instance ??= _factory();

    public WidgetEntry(string id, Func<string> title, FontAwesomeIcon icon, Func<Widget> factory, Vector2? windowSize = null) {
        Id = id;
        _title = title;
        Icon = icon;
        _factory = factory;
        WindowSize = windowSize ?? DefaultWindowSize;
    }
}
