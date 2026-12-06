using System;
using System.Collections.Generic;
using System.Linq;

using Dalamud.Game.Chat;
using Dalamud.Plugin.Services;

namespace MasterOfPuppets;

/// <summary>
/// Debug tool: while enabled, records the game's log messages (<see cref="IChatGui.LogMessage"/>) for the
/// Debug window. Off by default, and not subscribed while off.
/// </summary>
[AutoConstruct]
internal sealed partial class ChatLogMessageWatcher : IDisposable {
    internal sealed record Entry(
        DateTime Time,
        uint LogMessageId,
        int? LogKind,
        string Source,
        string Target,
        string Text,
        string Parameters,
        string Formatted
    );

    private const int MaxEntries = 100;

    private readonly IChatGui _chatGui;
    private readonly object _lock = new();
    // oldest first
    private readonly List<Entry> _entries = [];

    public bool Enabled { get; private set; }

    /// <summary>
    /// Also records the message as the game would show it. The formatting can have side effects such as
    /// playing sounds, so it is off by default.
    /// </summary>
    public bool FormatMessages { get; set; }

    public void SetEnabled(bool enabled) {
        if (enabled == Enabled) return;

        Enabled = enabled;
        if (enabled)
            _chatGui.LogMessage += OnLogMessage;
        else
            _chatGui.LogMessage -= OnLogMessage;
    }

    public Entry[] GetEntries() {
        lock (_lock)
            return _entries.ToArray();
    }

    public void Clear() {
        lock (_lock)
            _entries.Clear();
    }

    public void Dispose() => SetEnabled(false);

    private void OnLogMessage(ILogMessage message) {
        try {
            // the message and its parameters are only valid during the event: copy everything now
            var row = message.GameData.ValueNullable;
            var entry = new Entry(
                DateTime.Now,
                (uint)message.LogMessageId,
                (int?)row?.LogKind.RowId,
                FormatEntity(message.SourceEntity),
                FormatEntity(message.TargetEntity),
                row?.Text.ExtractText() ?? string.Empty,
                FormatParameters(message),
                FormatMessages ? message.FormatLogMessageForDebugging().ExtractText() : string.Empty);

            lock (_lock) {
                _entries.Add(entry);
                if (_entries.Count > MaxEntries)
                    _entries.RemoveRange(0, _entries.Count - MaxEntries);
            }
        } catch (Exception ex) {
            DalamudApi.PluginLog.Error(ex, "Error when recording a log message");
        }
    }

    private static string FormatEntity(ILogMessageEntity? entity) {
        if (entity == null) return string.Empty;

        var name = entity.Name.ExtractText();
        if (entity.IsPlayer) {
            var world = entity.HomeWorld.ValueNullable?.Name.ExtractText();
            return string.IsNullOrEmpty(world) ? name : $"{name}@{world}";
        }

        return entity.ObjStrId != 0 ? $"{name} ({entity.ObjStrId})" : name;
    }

    private static string FormatParameters(ILogMessage message) {
        var values = Enumerable.Range(0, message.ParameterCount).Select(i =>
            message.TryGetStringParameter(i, out var text) ? $"\"{text.ExtractText()}\""
            : message.TryGetIntParameter(i, out var number) ? number.ToString()
            : "?");
        return string.Join(", ", values);
    }
}
