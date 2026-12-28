using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MasterOfPuppets;

/// <summary>The macro handler's execution queues. Each runs one macro at a time, in parallel with the others.</summary>
internal enum MacroQueueKind {
    /// <summary>Macros without loops.</summary>
    Macro,
    /// <summary>Macros with /moploop, /moploopstart or a looping /moppath.</summary>
    Loop,
    /// <summary>Commands received by broadcast (/mopbr, /mopbrn, /mopbrc, /mopbrg).</summary>
    Broadcast,
}

/// <summary>
/// A copy of one queue's state, taken under its lock: safe to read on the UI thread while the queue runs.
/// <see cref="Pending"/> and <see cref="Actions"/> are shared, read-only arrays: do not modify them.
/// </summary>
internal readonly record struct MacroQueueSnapshot(
    MacroQueueKind Kind,
    string[] Pending,
    string? CurrentMacroId,
    string[] Actions,
    int ActionIndex,
    bool IsPaused,
    DateTime? StartedAtUtc,
    int Pass,
    int? PassTotal,
    DateTime? WaitEndsAtUtc,
    TimeSpan WaitDuration) {
    public bool IsRunning => CurrentMacroId != null;
}

internal partial class MacroHandler {
    private sealed class MacroQueueState(MacroQueueKind kind) : IDisposable {
        private readonly Lock _sync = new();
        private readonly List<string> _pending = new();
        private string[]? _pendingCache; // rebuilt only when the pending list changes, not every snapshot
        private string? _currentMacroId;
        private string[] _currentActions = [];
        private DateTime? _startedAtUtc;
        private int _pass;
        private int? _passTotal;
        private DateTime? _waitEndsAtUtc;
        private TimeSpan _waitDuration;

        public MacroQueueKind Kind { get; } = kind;
        public volatile MacroExecutionPlan? CurrentPlan;
        private volatile int _actionIndex = -1;
        public int ActionIndex { get => _actionIndex; set => _actionIndex = value; }
        public string? CurrentMacroId => Volatile.Read(ref _currentMacroId);

        public ManualResetEventSlim PauseGate { get; } = new(initialState: true);
        private CancellationTokenSource _stopCts = new();

        /// <summary>
        /// The token the next macro runs with. Read under the lock: <see cref="RequestStop"/> swaps and
        /// disposes the source, and reading it mid-swap threw ObjectDisposedException, ending the worker.
        /// </summary>
        public CancellationToken StopToken {
            get { lock (_sync) return _stopCts.Token; }
        }

        public bool IsPaused => !PauseGate.IsSet;

        public void Pause() => PauseGate.Reset();
        public void Resume() => PauseGate.Set();

        public void RequestStop() {
            PauseGate.Set();
            CancellationTokenSource old;
            lock (_sync) {
                old = _stopCts;
                _stopCts = new CancellationTokenSource();
            }
            old.Cancel();
            old.Dispose();
        }

        public void AddPending(string label) {
            lock (_sync) {
                _pending.Add(label);
                _pendingCache = null;
            }
        }

        public void ClearPending() {
            lock (_sync) {
                _pending.Clear();
                _pendingCache = null;
            }
        }

        /// <summary>The worker took the next macro off the queue.</summary>
        public void Begin(string macroId, MacroExecutionPlan plan) {
            lock (_sync) {
                if (_pending.Count > 0) {
                    _pending.RemoveAt(0);
                    _pendingCache = null;
                }
                Volatile.Write(ref _currentMacroId, macroId);
                _currentActions = plan.ActionTemplates;
                _actionIndex = -1;
                _startedAtUtc = DateTime.UtcNow;
                _pass = 1;
                _passTotal = null;
                _waitEndsAtUtc = null;
                CurrentPlan = plan;
            }
        }

        public void SetPass(int pass, int? total) {
            lock (_sync) {
                _pass = pass;
                _passTotal = total;
            }
        }

        public void BeginWait(TimeSpan duration) {
            lock (_sync) {
                _waitDuration = duration;
                _waitEndsAtUtc = DateTime.UtcNow + duration;
            }
        }

        public void EndWait() {
            lock (_sync) _waitEndsAtUtc = null;
        }

        public void Clear() {
            lock (_sync) {
                Volatile.Write(ref _currentMacroId, null);
                _currentActions = [];
                _actionIndex = -1;
                _startedAtUtc = null;
                _pass = 0;
                _passTotal = null;
                _waitEndsAtUtc = null;
                CurrentPlan = null;
            }
        }

        public MacroQueueSnapshot Snapshot() {
            lock (_sync) {
                _pendingCache ??= _pending.ToArray();
                return new MacroQueueSnapshot(
                    Kind, _pendingCache, _currentMacroId, _currentActions, _actionIndex, IsPaused,
                    _startedAtUtc, _pass, _passTotal, _waitEndsAtUtc, _waitDuration);
            }
        }

        public void Dispose() {
            PauseGate.Dispose();
            _stopCts.Dispose();
        }
    }

    // The queue the current worker runs, so command handlers (/mopwait) can report to it.
    // Each worker sets it once at start; it flows through the worker's awaits.
    private readonly AsyncLocal<MacroQueueState?> _runningQueue = new();

    private MacroQueueState StateOf(MacroQueueKind kind) => kind switch {
        MacroQueueKind.Loop => _loopState,
        MacroQueueKind.Broadcast => _inlineState,
        _ => _macroState,
    };

    public MacroQueueSnapshot GetQueueSnapshot(MacroQueueKind kind) => StateOf(kind).Snapshot();

    // handled inside the action loop (ExecuteActions), not through _commands
    private static readonly HashSet<string> FlowCommands = new(StringComparer.OrdinalIgnoreCase) {
        "mopif", "mopelseif", "mopelif", "mopelse", "mopendif", "mopfi",
        "moploop", "moploopstart", "moploopend", "mopphasewait",
    };

    /// <summary>Whether the macro handler runs <c>/name</c> itself (without the slash), instead of sending it to chat.</summary>
    public bool IsMacroCommand(string name) => _commands.ContainsKey(name) || FlowCommands.Contains(name);

    public bool IsQueuePaused(MacroQueueKind kind) => StateOf(kind).IsPaused;
    public void PauseQueue(MacroQueueKind kind) => StateOf(kind).Pause();
    public void ResumeQueue(MacroQueueKind kind) => StateOf(kind).Resume();

    public void StopQueue(MacroQueueKind kind) {
        var (state, channel) = kind switch {
            MacroQueueKind.Loop => (_loopState, _loopChannel),
            MacroQueueKind.Broadcast => (_inlineState, _inlineChannel),
            _ => (_macroState, _macroChannel),
        };
        state.RequestStop();
        while (channel.Reader.TryRead(out _)) { }
        state.ClearPending();
        state.Clear();
    }

    /// <summary>Waits <paramref name="duration"/>, shown as a countdown in the queue window.</summary>
    private async Task WaitReported(TimeSpan duration, CancellationToken token) {
        var state = _runningQueue.Value;
        state?.BeginWait(duration);
        try {
            await Task.Delay(duration, token);
        } finally {
            state?.EndWait();
        }
    }
}
