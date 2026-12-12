using System;
using System.Collections.Generic;

using Dalamud.Bindings.ImGui;

namespace MasterOfPuppets;

/// <summary>
/// Snapshot based undo / redo for an editor. Call <see cref="Track"/> every frame with the edited value: when an edit
/// has settled (no item active, mouse released) and the value differs from the last snapshot, that snapshot goes on the
/// undo stack. Every edit is covered (drags, fields, assignments, tools) without each one recording itself.
/// </summary>
internal sealed class EditHistory<T> where T : class {
    private readonly Func<T, T> _copy;
    private readonly Func<T, int> _fingerprint;
    private readonly int _max;
    private readonly List<T> _undo = [];
    private readonly List<T> _redo = [];
    private T? _stable;
    private int _stableHash;
    private object? _owner;

    public EditHistory(Func<T, T> copy, Func<T, int> fingerprint, int max = 50) {
        _copy = copy;
        _fingerprint = fingerprint;
        _max = max;
    }

    public int UndoCount => _undo.Count;
    public int RedoCount => _redo.Count;

    public void Reset() {
        _undo.Clear();
        _redo.Clear();
        _stable = null;
    }

    /// <param name="owner">What is edited (the formation, the layout): a different owner starts a new history.</param>
    public void Track(object? owner, T? current) {
        if (!ReferenceEquals(owner, _owner)) {
            Reset();
            _owner = owner;
        }
        if (current == null) {
            _stable = null;
            return;
        }

        // wait until the edit settles (drag, slider, text field)
        if (ImGui.IsAnyItemActive() || ImGui.IsMouseDown(ImGuiMouseButton.Left))
            return;

        var hash = _fingerprint(current);
        if (_stable == null) {
            _stable = _copy(current);
            _stableHash = hash;
            return;
        }
        if (hash == _stableHash)
            return;

        Push(_undo, _stable);
        _redo.Clear();
        _stable = _copy(current);
        _stableHash = hash;
    }

    /// <summary>The value to restore, or null when there is nothing to undo.</summary>
    public T? Undo(T current) => Step(_undo, _redo, current);

    /// <summary>The value to restore, or null when there is nothing to redo.</summary>
    public T? Redo(T current) => Step(_redo, _undo, current);

    private T? Step(List<T> from, List<T> to, T current) {
        if (from.Count == 0)
            return null;
        Push(to, _copy(current));
        var snapshot = from[^1];
        from.RemoveAt(from.Count - 1);
        _stable = _copy(snapshot);
        _stableHash = _fingerprint(snapshot);
        return _copy(snapshot);
    }

    private void Push(List<T> stack, T snapshot) {
        stack.Add(snapshot);
        if (stack.Count > _max)
            stack.RemoveAt(0);
    }

    /// <summary>
    /// Ctrl+Z (-1), Ctrl+Y or Ctrl+Shift+Z (+1), 0 otherwise. Only while the current window (or a child) is focused
    /// and no text is being typed.
    /// </summary>
    public static int ShortcutPressed() {
        var io = ImGui.GetIO();
        if (!io.KeyCtrl || io.WantTextInput || !ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows))
            return 0;
        if (ImGui.IsKeyPressed(ImGuiKey.Z, false))
            return io.KeyShift ? 1 : -1;
        return ImGui.IsKeyPressed(ImGuiKey.Y, false) ? 1 : 0;
    }
}
