using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Ipc;
using MasterOfPuppets.Movement;

namespace MasterOfPuppets;

internal partial class MacroHandler : IDisposable {
    private readonly Configuration _config;
    private readonly MacroManager _macroManager;
    private readonly ItemMover _itemMover;
    private readonly MovementManager _movementManager;
    private readonly MovementControl _movementControl;
    private readonly IpcProvider _ipcProvider;
    private readonly FormationLocalMovementExecutor _formationExecutor;

    private sealed class MacroQueueState : IDisposable {
        public List<string> PendingMacros { get; } = new();  // macro names waiting in queue
        public string? CurrentMacroId { get; set; }           // name of macro being executed
        public List<string> CurrentActions { get; } = new(); // actions of current macro
        public int ActionIndex { get; set; } = -1;
        public volatile MacroExecutionPlan? CurrentPlan;

        public ManualResetEventSlim PauseGate { get; } = new(initialState: true);
        public CancellationTokenSource StopCts { get; private set; } = new();

        public bool IsPaused => !PauseGate.IsSet;

        public void Pause() => PauseGate.Reset();
        public void Resume() => PauseGate.Set();

        public void RequestStop() {
            PauseGate.Set();
            var old = StopCts;
            StopCts = new CancellationTokenSource();
            old.Cancel();
            old.Dispose();
        }

        public void Clear() {
            CurrentMacroId = null;
            CurrentActions.Clear();
            ActionIndex = -1;
            CurrentPlan = null;
        }

        public void Dispose() {
            PauseGate.Dispose();
            StopCts.Dispose();
        }
    }

    private readonly MacroQueueState _macroState = new();
    private readonly MacroQueueState _loopState = new();
    // Broadcast commands (/mopbr, /mopbrn, /mopbrc, /mopbrg). Their own queue, so a client that is
    // running a macro (the one that sent the broadcast, too) does not hold them until the macro ends.
    private readonly MacroQueueState _inlineState = new();

    // Public surface used by MacroQueueWindow
    public List<string> MacroPendingQueue => _macroState.PendingMacros;
    public string? MacroCurrentId => _macroState.CurrentMacroId;
    public List<string> MacroCurrentActions => _macroState.CurrentActions;
    public int MacroCurrentIndex => _macroState.ActionIndex;

    public List<string> LoopPendingQueue => _loopState.PendingMacros;
    public string? LoopCurrentId => _loopState.CurrentMacroId;
    public List<string> LoopCurrentActions => _loopState.CurrentActions;
    public int LoopCurrentIndex => _loopState.ActionIndex;

    private readonly Channel<(string macroId, MacroExecutionPlan plan, double delay)> _macroChannel =
        Channel.CreateUnbounded<(string, MacroExecutionPlan, double)>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Channel<(string macroId, MacroExecutionPlan plan, double delay)> _loopChannel =
        Channel.CreateUnbounded<(string, MacroExecutionPlan, double)>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Channel<(string macroId, MacroExecutionPlan plan, double delay)> _inlineChannel =
        Channel.CreateUnbounded<(string, MacroExecutionPlan, double)>(new UnboundedChannelOptions { SingleReader = true });

    private readonly CancellationTokenSource _cts = new();

    // Global pause/resume (IPC broadcast path)
    public bool IsPaused => _macroState.IsPaused || _loopState.IsPaused;
    public void Pause() { _macroState.Pause(); _loopState.Pause(); _inlineState.Pause(); }
    public void Resume() { _macroState.Resume(); _loopState.Resume(); _inlineState.Resume(); }

    // Per-queue pause/resume
    public bool IsMacroQueuePaused => _macroState.IsPaused;
    public bool IsLoopQueuePaused => _loopState.IsPaused;
    public void PauseMacroQueue() => _macroState.Pause();
    public void ResumeMacroQueue() => _macroState.Resume();
    public void PauseLoopQueue() => _loopState.Pause();
    public void ResumeLoopQueue() => _loopState.Resume();

    private static readonly Regex ActionRegex = new(@"^\/(\w+)\s*(.*)$", RegexOptions.Compiled);

    private record MacroCommand(
        Func<string, string, CancellationToken, Task> Handler,
        bool SkipGlobalDelay = false
    );

    private sealed record ResolvedMacroActions(string MacroName, MacroExecutionPlan Plan);

    private readonly Dictionary<string, MacroCommand> _commands;

    public static bool CommandSkipsGlobalDelay(string command, IEnumerable<string>? customExclusions = null) {
        var normalized = NormalizeGlobalDelayCommand(command);
        if (normalized.Length == 0) return false;
        if (customExclusions?.Any(entry =>
                string.Equals(NormalizeGlobalDelayCommand(entry), normalized, StringComparison.OrdinalIgnoreCase)) == true)
            return true;

        return normalized.ToLowerInvariant() switch {
            "mopwait" or
            "mopphasewait" or
            "mopmacro" or
            "mopif" or
            "mopelseif" or
            "mopelif" or
            "mopelse" or
            "mopendif" or
            "mopfi" or
            "mopobjectquantity" or
            "moptarget" or
            "moptargetof" or
            "moptargetclear" or
            "moptargetmyminion" or
            "mopwalkon" or
            "mopwalkoff" or
            "mopwalktoggle" or
            "mopface" or
            "mopfaceabs" or
            "swapgearsets" or
            "mopmovegearsets" => true,
            _ => false,
        };
    }

    public static string NormalizeGlobalDelayCommand(string? command) {
        if (string.IsNullOrWhiteSpace(command)) return string.Empty;
        var trimmed = command.Trim().TrimStart('/');
        var tokenEnd = trimmed.IndexOfAny([' ', '\t', '\r', '\n']);
        return tokenEnd < 0 ? trimmed : trimmed[..tokenEnd];
    }

    public MacroHandler(
        Configuration config,
        MacroManager macroManager,
        ItemMover itemMover,
        MovementManager movementManager,
        MovementControl movementControl,
        IpcProvider ipcProvider,
        FormationLocalMovementExecutor formationExecutor) {
        _config = config;
        _macroManager = macroManager;
        _itemMover = itemMover;
        _movementManager = movementManager;
        _movementControl = movementControl;
        _ipcProvider = ipcProvider;
        _formationExecutor = formationExecutor;

        _commands = new Dictionary<string, MacroCommand>(StringComparer.OrdinalIgnoreCase) {
            ["mopwait"] = new(HandleMopWait, SkipGlobalDelay: CommandSkipsGlobalDelay("mopwait")),
            ["mopmacro"] = new(HandleMopMacro, SkipGlobalDelay: CommandSkipsGlobalDelay("mopmacro")),
            ["mopobjectquantity"] = new(HandleMopObjectQuantity, SkipGlobalDelay: CommandSkipsGlobalDelay("mopobjectquantity")),
            ["moptarget"] = new(HandleMopTarget, SkipGlobalDelay: CommandSkipsGlobalDelay("moptarget")),
            ["moptargetof"] = new(HandleMopTargetOf, SkipGlobalDelay: CommandSkipsGlobalDelay("moptargetof")),
            ["moptargetclear"] = new(HandleMopTargetClear, SkipGlobalDelay: CommandSkipsGlobalDelay("moptargetclear")),
            ["moptargetmyminion"] = new(HandleMopTargetMyMinion, SkipGlobalDelay: CommandSkipsGlobalDelay("moptargetmyminion")),
            ["mopaction"] = new(HandleMopAction),
            ["mopitem"] = new(HandleMopItem),
            ["moppetbarslot"] = new(HandleMopPetBarSlot),
            ["mophotbar"] = new(HandleMopHotbar),
            ["mophotbaremote"] = new(HandleMopHotbarEmote),
            ["mopmove"] = new(HandleMopMove),
            ["mopmoverelativeto"] = new(HandleMopMoveRelativeTo),
            ["mopformationmove"] = new(HandleMopFormationMove),
            ["mopformationgoto"] = new(HandleMopFormationGoto),
            ["mopmovetotarget"] = new(HandleMopMoveToTarget),
            ["mopmovetocharacter"] = new(HandleMopMoveToCharacter),
            ["mopstopmove"] = new(HandleMopStopMove),
            ["mopwalkon"] = new(HandleMopEnableWalk, SkipGlobalDelay: CommandSkipsGlobalDelay("mopwalkon")),
            ["mopwalkoff"] = new(HandleMopDisableWalk, SkipGlobalDelay: CommandSkipsGlobalDelay("mopwalkoff")),
            ["mopwalktoggle"] = new(HandleMopToggleWalk, SkipGlobalDelay: CommandSkipsGlobalDelay("mopwalktoggle")),
            ["mopface"] = new(HandleMopFace, SkipGlobalDelay: CommandSkipsGlobalDelay("mopface")),
            ["mopfaceabs"] = new(HandleMopFaceAbs, SkipGlobalDelay: CommandSkipsGlobalDelay("mopfaceabs")),
            ["mopmovegearsets"] = new(HandleMopMoveGearsets, SkipGlobalDelay: CommandSkipsGlobalDelay("mopmovegearsets")),
            // ["swapgearsets"] = new(HandleMopSwapgearsets, SkipGlobalDelay: CommandSkipsGlobalDelay("swapgearsets")),
        };

        Task.Run(() => RunWorker(_macroChannel, _macroState, _cts.Token));
        Task.Run(() => RunWorker(_loopChannel, _loopState, _cts.Token));
        Task.Run(() => RunWorker(_inlineChannel, _inlineState, _cts.Token));
    }

    public void EnqueueMacroActions(string macroId, string[] actions, double delayBetweenActions) {
        EnqueueMacroPlan(macroId, new MacroExecutionPlan(actions), delayBetweenActions);
    }

    /// <summary>
    /// Queues a broadcast command (/mopbr and its variants) on the broadcast queue. It runs in order with
    /// the other broadcast commands, without waiting for a macro or loop this client is running.
    /// </summary>
    public void EnqueueBroadcastAction(string macroId, string action) {
        _inlineState.PendingMacros.Add(macroId);
        _inlineChannel.Writer.TryWrite((macroId, new MacroExecutionPlan([action]), 0));
    }

    private void EnqueueMacroPlan(string macroId, MacroExecutionPlan plan, double delayBetweenActions) {
        var actions = plan.ActionTemplates;
        bool hasLoop = actions.Any(a =>
            a.Contains("/moploop", StringComparison.OrdinalIgnoreCase) ||
            a.Contains("/moploopstart", StringComparison.OrdinalIgnoreCase));
        var state = hasLoop ? _loopState : _macroState;
        var channel = hasLoop ? _loopChannel : _macroChannel;

        state.PendingMacros.Add(macroId);
        channel.Writer.TryWrite((macroId, plan, delayBetweenActions));
    }

    /// <summary>Updates variables on macros that are executing now. Queued and future runs are unchanged.</summary>
    public int UpdateActiveMacroVariables(IReadOnlyDictionary<string, string> variables) {
        int updated = 0;
        var macroPlan = _macroState.CurrentPlan;
        var loopPlan = _loopState.CurrentPlan;

        if (macroPlan != null) {
            macroPlan.UpdateVariables(variables);
            updated++;
        }
        if (loopPlan != null && !ReferenceEquals(loopPlan, macroPlan)) {
            loopPlan.UpdateVariables(variables);
            updated++;
        }

        return updated;
    }

    private async Task RunWorker(
        Channel<(string macroId, MacroExecutionPlan plan, double delay)> channel,
        MacroQueueState state,
        CancellationToken lifetimeCt) {
        try {
            await foreach (var (macroId, plan, delay) in channel.Reader.ReadAllAsync(lifetimeCt)) {
                var actions = plan.ActionTemplates;
                if (state.PendingMacros.Count > 0) state.PendingMacros.RemoveAt(0);
                state.CurrentMacroId = macroId;
                state.CurrentActions.Clear();
                state.CurrentActions.AddRange(actions);
                state.ActionIndex = -1;
                state.CurrentPlan = plan;

                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(lifetimeCt, state.StopCts.Token);
                try {
                    await ExecuteActions(macroId, plan, delay, linkedCts.Token, state);
                } catch (OperationCanceledException) when (lifetimeCt.IsCancellationRequested) {
                    return;
                } catch (OperationCanceledException) {
                    // stopped mid-execution - continue waiting for next item
                } catch (Exception ex) {
                    DalamudApi.PluginLog.Error(ex, "[MacroHandler] Unexpected error executing actions");
                } finally {
                    state.Clear();
                }
            }
        } catch (OperationCanceledException) { }
    }

    private sealed class ConditionalFrame {
        public bool BranchTaken { get; set; }
        public bool IsActive { get; set; }
        public bool ParentActive { get; set; }
    }

    private async Task ExecuteActions(
        string macroId,
        MacroExecutionPlan plan,
        double delayBetweenActions,
        CancellationToken token,
        MacroQueueState state) {
        var actions = plan.ActionTemplates;
        bool shouldLoop;
        int? loopsLeft = null;
        var phaseClock = new MacroPhaseClock();
        var condStack = new Stack<ConditionalFrame>();

        do {
            shouldLoop = false;
            state.ActionIndex = -1;
            condStack.Clear();

            // State for /moploopstart ... /moploopend block (reset each outer loop pass).
            int loopBlockStart = -1;
            int? loopBlockIterLeft = null;

            for (int i = 0; i < actions.Length; i++) {
                if (token.IsCancellationRequested) return;
                state.PauseGate.Wait(token);

                state.ActionIndex = i;

                // Apply dynamic token substitution ({random(min,max)}, etc.)
                var action = MacroTokenProcessor.Process(plan.ResolveAction(actions[i]));

                var match = ActionRegex.Match(action);
                var command = match.Success ? match.Groups[1].Value : null;
                var args = match.Success ? match.Groups[2].Value.Trim() : null;

                // /mopif - block or inline conditional
                if (command != null && command.Equals("mopif", StringComparison.OrdinalIgnoreCase)) {
                    if (TryParseInlineIf(args, out var inlineCond, out var inlineAction)) {
                        bool parentActive = condStack.Count == 0 || condStack.Peek().IsActive;
                        if (parentActive && await MacroConditionEvaluator.EvaluateAsync(inlineCond)) {
                            await ExecuteSingleAction(macroId, inlineAction, delayBetweenActions, token, phaseClock);
                        }
                        continue;
                    }

                    // Block /mopif <condition>
                    bool parentIsActive = condStack.Count == 0 || condStack.Peek().IsActive;
                    if (parentIsActive) {
                        bool cond = await MacroConditionEvaluator.EvaluateAsync(args ?? string.Empty);
                        condStack.Push(new ConditionalFrame {
                            ParentActive = true,
                            BranchTaken = cond,
                            IsActive = cond
                        });
                    } else {
                        condStack.Push(new ConditionalFrame {
                            ParentActive = false,
                            BranchTaken = true,
                            IsActive = false
                        });
                    }
                    continue;
                }

                // /mopelseif / /mopelif
                if (command != null && (command.Equals("mopelseif", StringComparison.OrdinalIgnoreCase) || command.Equals("mopelif", StringComparison.OrdinalIgnoreCase))) {
                    if (condStack.Count == 0) {
                        DalamudApi.PluginLog.Warning("[mopelseif] without matching /mopif");
                    } else {
                        var frame = condStack.Peek();
                        if (!frame.ParentActive || frame.BranchTaken) {
                            frame.IsActive = false;
                        } else {
                            bool cond = await MacroConditionEvaluator.EvaluateAsync(args ?? string.Empty);
                            frame.IsActive = cond;
                            if (cond) frame.BranchTaken = true;
                        }
                    }
                    continue;
                }

                // /mopelse
                if (command != null && command.Equals("mopelse", StringComparison.OrdinalIgnoreCase)) {
                    if (condStack.Count == 0) {
                        DalamudApi.PluginLog.Warning("[mopelse] without matching /mopif");
                    } else {
                        var frame = condStack.Peek();
                        if (!frame.ParentActive || frame.BranchTaken) {
                            frame.IsActive = false;
                        } else {
                            frame.IsActive = true;
                            frame.BranchTaken = true;
                        }
                    }
                    continue;
                }

                // /mopendif / /mopfi
                if (command != null && (command.Equals("mopendif", StringComparison.OrdinalIgnoreCase) || command.Equals("mopfi", StringComparison.OrdinalIgnoreCase))) {
                    if (condStack.Count == 0) {
                        DalamudApi.PluginLog.Warning("[mopendif] without matching /mopif");
                    } else {
                        condStack.Pop();
                    }
                    continue;
                }

                // If currently inside an inactive conditional branch, skip this action
                if (condStack.Count > 0 && !condStack.Peek().IsActive) {
                    continue;
                }

                // /moploop - whole-macro loop (existing behaviour)
                if (command != null && command.Equals("moploop", StringComparison.OrdinalIgnoreCase)) {
                    if (string.IsNullOrWhiteSpace(args)) {
                        shouldLoop = true;
                    } else if (uint.TryParse(args, out uint count)) {
                        if (loopsLeft == null) loopsLeft = (int)count - 1;
                        else loopsLeft--;
                        shouldLoop = loopsLeft > 0;
                    } else {
                        DalamudApi.PluginLog.Warning($"[moploop] invalid argument: \"{args}\"");
                    }
                    break;
                }

                // /moploopstart [N] - begin a loop block (runs N times, or forever)
                if (command != null && command.Equals("moploopstart", StringComparison.OrdinalIgnoreCase)) {
                    loopBlockStart = i + 1;
                    if (string.IsNullOrWhiteSpace(args)) {
                        loopBlockIterLeft = null; // infinite
                    } else if (uint.TryParse(args, out uint count) && count > 0) {
                        loopBlockIterLeft = (int)count - 1; // -1: first pass already in progress
                    } else {
                        DalamudApi.PluginLog.Warning($"[moploopstart] invalid argument: \"{args}\"");
                    }
                    continue;
                }

                // /moploopend - jump back to loopBlockStart, or fall through when exhausted
                if (command != null && command.Equals("moploopend", StringComparison.OrdinalIgnoreCase)) {
                    if (loopBlockStart < 0) {
                        DalamudApi.PluginLog.Warning("[moploopend] no matching /moploopstart found");
                    } else if (loopBlockIterLeft == null || loopBlockIterLeft > 0) {
                        if (loopBlockIterLeft != null) loopBlockIterLeft--;
                        i = loopBlockStart - 1; // -1 because the for loop will i++
                    } else {
                        // loop exhausted - reset block state and continue
                        loopBlockStart = -1;
                        loopBlockIterLeft = null;
                    }
                    continue;
                }

                // /mopphasewait keeps an absolute timeline across whole-macro
                // and block loops. Handler and framework-tick latency therefore
                // reduces the remaining wait instead of shifting every later phase.
                if (command != null && command.Equals("mopphasewait", StringComparison.OrdinalIgnoreCase)) {
                    if (string.IsNullOrWhiteSpace(args) ||
                        !double.TryParse(
                            args,
                            System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture,
                            out var seconds) ||
                        !double.IsFinite(seconds) ||
                        seconds < 0) {
                        DalamudApi.PluginLog.Warning($"[mopphasewait] invalid argument: \"{args}\"");
                        continue;
                    }

                    var secondsRound = Math.Round(seconds, 2, MidpointRounding.AwayFromZero);
                    var remaining = phaseClock.Advance(secondsRound);
                    DalamudApi.PluginLog.Debug(
                        $"[mopphasewait] phase +{secondsRound:F2}s; remaining " +
                        $"{remaining.TotalMinutes:00}:{remaining.Seconds:00}.{remaining.Milliseconds:000}...");
                    if (remaining > TimeSpan.Zero)
                        await Task.Delay(remaining, token);
                    continue;
                }

                await ExecuteSingleAction(macroId, action, delayBetweenActions, token, phaseClock);
            }
        } while (shouldLoop && !token.IsCancellationRequested);
    }

    private static bool TryParseInlineIf(string? args, out string condition, out string action) {
        condition = string.Empty;
        action = string.Empty;
        if (string.IsNullOrWhiteSpace(args))
            return false;

        int slashIdx = args.IndexOf(" /", StringComparison.Ordinal);
        if (slashIdx >= 0) {
            condition = args[..slashIdx].Trim();
            action = args[(slashIdx + 1)..].Trim();
            return !string.IsNullOrEmpty(condition) && !string.IsNullOrEmpty(action);
        }

        return false;
    }

    private async Task ExecuteSingleAction(
        string macroId,
        string action,
        double delayBetweenActions,
        CancellationToken token,
        MacroPhaseClock phaseClock) {
        var match = ActionRegex.Match(action);
        var command = match.Success ? match.Groups[1].Value : null;
        var args = match.Success ? match.Groups[2].Value.Trim() : null;

        if (command != null && command.Equals("mopphasewait", StringComparison.OrdinalIgnoreCase)) {
            if (!string.IsNullOrWhiteSpace(args) &&
                double.TryParse(
                    args,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var seconds) &&
                double.IsFinite(seconds) &&
                seconds >= 0) {
                var secondsRound = Math.Round(seconds, 2, MidpointRounding.AwayFromZero);
                var remaining = phaseClock.Advance(secondsRound);
                if (remaining > TimeSpan.Zero)
                    await Task.Delay(remaining, token);
            }
            return;
        }

        if (command != null && _commands.TryGetValue(command, out var cmd)) {
            await cmd.Handler(macroId, args!, token);
            if (!cmd.SkipGlobalDelay && !CommandSkipsGlobalDelay(command, _config.GlobalDelayExcludedCommands) && delayBetweenActions > 0.0) {
                var delayMs = TimeSpan.FromSeconds(Math.Round(delayBetweenActions, 2, MidpointRounding.AwayFromZero));
                DalamudApi.PluginLog.Debug($"[Global Delay] {delayMs.TotalMinutes:00}:{delayMs.Seconds:00}.{delayMs.Milliseconds:00}");
                await Task.Delay(delayMs, token);
            }
        } else {
            // No regex match OR unrecognised command - forward raw to chat
            DalamudApi.PluginLog.Debug($"[Execute Action] {action}");
            _ = DalamudApi.Framework.RunOnFrameworkThread(() => { Chat.SendMessage(action); });
            if (!CommandSkipsGlobalDelay(command ?? string.Empty, _config.GlobalDelayExcludedCommands) && delayBetweenActions > 0.0) {
                var delayMs = TimeSpan.FromSeconds(Math.Round(delayBetweenActions, 2, MidpointRounding.AwayFromZero));
                await Task.Delay(delayMs, token);
            }
        }
    }

    private ResolvedMacroActions ResolveLocalPlayerMacroActions(int macroIndex, Dictionary<string, string>? inlineVars = null) {
        var macro = _macroManager.GetMacroByIndex(macroIndex);
        var playerCid = DalamudApi.PlayerState.ContentId;
        var plan = macro.CreateCidExecutionPlan(
            playerCid,
            _config.CidsGroups,
            inlineVars,
            MacroRuntimeVariables.FromCurrentGameState(_config.DelayBetweenActions));
        return new ResolvedMacroActions(macro.Name, plan);
    }

    private ResolvedMacroActions ResolveLocalPlayerMacroActions(string macroNameOrNumber, Dictionary<string, string>? inlineVars = null) {
        int macroIndex = _macroManager.FindMacroIndex(macroNameOrNumber);
        return ResolveLocalPlayerMacroActions(macroIndex, inlineVars);
    }

    private async Task<ResolvedMacroActions> ResolveLocalPlayerMacroActionsOnFrameworkThread(
        int macroIndex,
        Dictionary<string, string>? inlineVars = null) {
        ResolvedMacroActions? resolved = null;
        await DalamudApi.Framework.RunOnFrameworkThread(() => {
            resolved = ResolveLocalPlayerMacroActions(macroIndex, inlineVars);
        });
        return resolved ?? new ResolvedMacroActions(string.Empty, new MacroExecutionPlan([]));
    }

    private async Task<ResolvedMacroActions> ResolveLocalPlayerMacroActionsOnFrameworkThread(
        string macroNameOrNumber,
        Dictionary<string, string>? inlineVars = null) {
        ResolvedMacroActions? resolved = null;
        await DalamudApi.Framework.RunOnFrameworkThread(() => {
            resolved = ResolveLocalPlayerMacroActions(macroNameOrNumber, inlineVars);
        });
        return resolved ?? new ResolvedMacroActions(string.Empty, new MacroExecutionPlan([]));
    }

    private async Task ResolveAndEnqueueLocalPlayerMacroActions(
        int macroIndex,
        Dictionary<string, string>? inlineVars,
        CancellationToken token = default) {
        try {
            var resolved = await ResolveLocalPlayerMacroActionsOnFrameworkThread(macroIndex, inlineVars);
            if (token.IsCancellationRequested)
                return;
            EnqueueMacroPlan(resolved.MacroName, resolved.Plan, _config.DelayBetweenActions);
        } catch (Exception ex) {
            DalamudApi.PluginLog.Error(ex, $"[MacroHandler] Failed to resolve macro {macroIndex + 1}");
        }
    }

    private async Task ResolveAndEnqueueLocalPlayerMacroActions(
        string macroNameOrNumber,
        Dictionary<string, string>? inlineVars,
        CancellationToken token = default) {
        try {
            var resolved = await ResolveLocalPlayerMacroActionsOnFrameworkThread(macroNameOrNumber, inlineVars);
            if (token.IsCancellationRequested)
                return;
            EnqueueMacroPlan(resolved.MacroName, resolved.Plan, _config.DelayBetweenActions);
        } catch (Exception ex) {
            DalamudApi.PluginLog.Error(ex, $"[MacroHandler] Failed to resolve macro {macroNameOrNumber}");
        }
    }

    public void ExecuteMacro(int macroIndex, Dictionary<string, string>? inlineVars = null) {
        _ = ResolveAndEnqueueLocalPlayerMacroActions(macroIndex, inlineVars);
    }

    /// <summary>
    /// Runs a macro that is not in the macro list (login macro) for the local character.
    /// Call on the framework thread. Returns false if the macro has no actions for this character.
    /// </summary>
    public bool ExecuteMacro(Macro macro) {
        var plan = macro.CreateCidExecutionPlan(
            DalamudApi.PlayerState.ContentId,
            _config.CidsGroups,
            null,
            MacroRuntimeVariables.FromCurrentGameState(_config.DelayBetweenActions));
        if (plan.ActionTemplates.Length == 0)
            return false;

        EnqueueMacroPlan(macro.Name, plan, _config.DelayBetweenActions);
        return true;
    }

    // Per-queue stop
    public void StopMacroQueue() {
        _macroState.RequestStop();
        while (_macroChannel.Reader.TryRead(out _)) { }
        _macroState.PendingMacros.Clear();
        _macroState.Clear();
    }

    public void StopLoopQueue() {
        _loopState.RequestStop();
        while (_loopChannel.Reader.TryRead(out _)) { }
        _loopState.PendingMacros.Clear();
        _loopState.Clear();
    }

    private void StopBroadcastQueue() {
        _inlineState.RequestStop();
        while (_inlineChannel.Reader.TryRead(out _)) { }
        _inlineState.PendingMacros.Clear();
        _inlineState.Clear();
    }

    // Global stop (IPC broadcast path)
    public void StopMacroQueueExecution() {
        StopMacroQueue();
        StopLoopQueue();
        StopBroadcastQueue();
    }

    private bool _disposed;

    /// <summary>Stops the running macros. Safe to call more than once (the plugin stops macros early on unload).</summary>
    public void Dispose() {
        if (_disposed) return;
        _disposed = true;
        _macroState.RequestStop();
        _loopState.RequestStop();
        _inlineState.RequestStop();
        _cts.Cancel();
        _macroChannel.Writer.Complete();
        _loopChannel.Writer.Complete();
        _inlineChannel.Writer.Complete();
        _cts.Dispose();
        _macroState.Dispose();
        _loopState.Dispose();
        _inlineState.Dispose();
    }
}
