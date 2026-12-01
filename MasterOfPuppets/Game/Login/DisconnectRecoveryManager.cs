using System;
using System.Diagnostics;

using Dalamud.Bindings.ImGui;
using Dalamud.Hooking;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Plugin.Services;

namespace MasterOfPuppets;

/// <summary>
/// Keeps the client open on lobby/connection errors based on NoKillPlugin, when enabled,
/// logs back in through <see cref="AutoLoginManager"/> after a delay.
/// Relogin is only armed by an error intercepted here, so a normal logout / return to title never triggers it.
/// </summary>
internal sealed unsafe class DisconnectRecoveryManager : IDisposable {
    private enum RecoveryState {
        Idle,
        WaitingTitle,
        Delay,
        LoggingIn,
    }

    // LobbyErrorHandler(a1, a2, errorInfo): errorInfo+0 flags, errorInfo+8 error code
    private const string LobbyErrorHandlerSig = "40 53 48 83 EC 30 48 8B D9 49 8B C8 E8 ?? ?? ?? ?? 8B D0";
    private const ushort AuthErrorCode = 0x332C;       // session auth failed: only a client restart fixes it
    private const ushort ConnectionLostCode = 0x3E80;  // "server connection lost": returns to title instead of closing
    private const int TitleWaitTimeoutMs = 120_000;
    private const int SelectOkClickIntervalMs = 1_000;

    private delegate byte LobbyErrorHandlerDelegate(nint a1, nint a2, nint a3);

    private readonly Plugin _plugin;
    private readonly Hook<LobbyErrorHandlerDelegate>? _lobbyErrorHook;
    private readonly Stopwatch _stateTimer = new();
    private readonly Stopwatch _selectOkTimer = new();

    private RecoveryState _state = RecoveryState.Idle;
    private volatile bool _errorIntercepted;
    private ushort _lastErrorCode;
    private int _attempts;
    private int _delayMs;
    private IActiveNotification? _notification;

    public bool IsAvailable => _lobbyErrorHook != null;
    public bool IsActive => _state != RecoveryState.Idle;

    public DisconnectRecoveryManager(Plugin plugin) {
        _plugin = plugin;

        try {
            if (DalamudApi.SigScanner.TryScanText(LobbyErrorHandlerSig, out var address)) {
                _lobbyErrorHook = DalamudApi.GameInteropProvider.HookFromAddress<LobbyErrorHandlerDelegate>(address, LobbyErrorHandlerDetour);
                _lobbyErrorHook.Enable();
            } else {
                DalamudApi.PluginLog.Warning("[DisconnectRecovery] LobbyErrorHandler signature not found; disconnect recovery disabled.");
            }
        } catch (Exception ex) {
            DalamudApi.PluginLog.Error(ex, "[DisconnectRecovery] Failed to hook LobbyErrorHandler; disconnect recovery disabled.");
            _lobbyErrorHook = null;
        }

        DalamudApi.Framework.Update += OnFrameworkUpdate;
    }

    private byte LobbyErrorHandlerDetour(nint a1, nint a2, nint a3) {
        try {
            if (_plugin.Config.PreventClientCloseOnError && a3 != 0) {
                var flags = *(byte*)a3;
                var code = (flags & 0xF) > 0 ? *(uint*)(a3 + 8) : 0u;
                var code16 = (ushort)code;

                if (code > 0) {
                    if (code16 == AuthErrorCode) {
                        DalamudApi.PluginLog.Warning($"[DisconnectRecovery] Auth error 0x{code16:X4}: not intercepted, the client must be restarted.");
                    } else {
                        *(long*)(a3 + 8) = ConnectionLostCode;
                        _lastErrorCode = code16;
                        _errorIntercepted = true;
                        DalamudApi.PluginLog.Information($"[DisconnectRecovery] Lobby error 0x{code16:X4} ({code16}) intercepted; client kept open.");
                    }
                }
            }
        } catch (Exception ex) {
            DalamudApi.PluginLog.Error(ex, "[DisconnectRecovery] LobbyErrorHandler detour failed.");
        }

        return _lobbyErrorHook!.Original(a1, a2, a3);
    }

    private void OnFrameworkUpdate(IFramework framework) {
        try {
            if (_errorIntercepted) {
                _errorIntercepted = false;
                OnErrorIntercepted();
            }

            if (_state == RecoveryState.Idle)
                return;

            if (DalamudApi.ClientState.IsLoggedIn) {
                DalamudApi.PluginLog.Information($"[DisconnectRecovery] Logged back in after {_attempts} attempt(s).");
                Reset();
                return;
            }

            if (!_plugin.Config.PreventClientCloseOnError || !_plugin.Config.AutoReloginOnDisconnect) {
                Reset();
                return;
            }

            if (_state != RecoveryState.LoggingIn && ImGui.GetIO().KeyShift) {
                DalamudApi.PluginLog.Information("[DisconnectRecovery] Relogin cancelled by Shift.");
                Reset();
                return;
            }

            switch (_state) {
                case RecoveryState.WaitingTitle:
                    HandleWaitingTitle();
                    break;
                case RecoveryState.Delay:
                    HandleDelay();
                    break;
                case RecoveryState.LoggingIn:
                    HandleLoggingIn();
                    break;
            }
        } catch (Exception ex) {
            DalamudApi.PluginLog.Warning(ex, "[DisconnectRecovery] Failed.");
            Reset();
        }
    }

    private void OnErrorIntercepted() {
        if (!_plugin.Config.AutoReloginOnDisconnect)
            return;

        // an error during our own relogin: the auto-login state machine is stuck, drop it and retry
        if (_plugin.AutoLoginManager.IsRunning)
            _plugin.AutoLoginManager.Stop();

        if (_state == RecoveryState.Idle)
            _attempts = 0;

        DalamudApi.PluginLog.Information($"[DisconnectRecovery] Relogin armed (error 0x{_lastErrorCode:X4}, attempt {_attempts + 1}/{MaxAttempts}).");
        SetState(RecoveryState.WaitingTitle);
    }

    private void HandleWaitingTitle() {
        if (_stateTimer.ElapsedMilliseconds > TitleWaitTimeoutMs) {
            DalamudApi.PluginLog.Warning("[DisconnectRecovery] Timed out waiting for the title screen; relogin aborted.");
            NotifyGiveUp("Timed out waiting for the title screen.");
            Reset();
            return;
        }

        if (_plugin.AutoLoginManager.IsRunning)
            return;

        // dismiss the "connection lost" lobby dialog shown on the way back to title
        if (GameDialogManager.IsAddonVisible(GameDialogManager.AddonName.SelectOk)) {
            if (!_selectOkTimer.IsRunning || _selectOkTimer.ElapsedMilliseconds > SelectOkClickIntervalMs) {
                if (GameDialogManager.TryGetSelectOkText(out var text))
                    DalamudApi.PluginLog.Debug($"[DisconnectRecovery] Dismissing lobby dialog: \"{text}\".");
                GameDialogManager.ClickOk();
                _selectOkTimer.Restart();
            }

            return;
        }

        if (!AutoLoginManager.IsTitleMenuReadyForAutoLogin())
            return;

        if (_attempts >= MaxAttempts) {
            DalamudApi.PluginLog.Warning($"[DisconnectRecovery] Giving up after {_attempts} attempt(s).");
            NotifyGiveUp($"Relogin failed after {_attempts} attempt(s).");
            Reset();
            return;
        }

        if (!AutoLoginPlanner.HasEnabledCandidates(_plugin.Config.Characters)) {
            DalamudApi.PluginLog.Warning("[DisconnectRecovery] No characters with auto-login enabled; relogin skipped.");
            NotifyGiveUp("No characters with auto-login enabled.");
            Reset();
            return;
        }

        var baseMs = Math.Max(0, _plugin.Config.ReloginDelaySeconds) * 1000;
        var randomMs = Math.Max(0, _plugin.Config.ReloginRandomDelaySeconds) * 1000;
        _delayMs = baseMs + Random.Shared.Next(0, randomMs + 1);
        DalamudApi.PluginLog.Information($"[DisconnectRecovery] Title screen ready; relogin in {_delayMs / 1000f:0.0}s (attempt {_attempts + 1}/{MaxAttempts}).");
        ShowNotification();
        SetState(RecoveryState.Delay);
    }

    private void HandleDelay() {
        var remainingMs = _delayMs - _stateTimer.ElapsedMilliseconds;
        if (remainingMs > 0) {
            if (_notification != null)
                _notification.Content = $"Connection lost (0x{_lastErrorCode:X4}). Relogin in {Math.Ceiling(remainingMs / 1000f)}s (attempt {_attempts + 1}/{MaxAttempts}). Hold Shift or click Cancel to stop.";
            return;
        }

        DismissNotification();
        _attempts++;
        DalamudApi.PluginLog.Information($"[DisconnectRecovery] Starting auto-login (attempt {_attempts}/{MaxAttempts}).");
        _plugin.AutoLoginManager.Start();
        SetState(RecoveryState.LoggingIn);
    }

    private void HandleLoggingIn() {
        if (_plugin.AutoLoginManager.IsRunning)
            return;

        if (_plugin.AutoLoginManager.LastRunCancelledByUser) {
            DalamudApi.PluginLog.Information("[DisconnectRecovery] Auto-login cancelled by user; relogin stopped.");
            Reset();
            return;
        }

        // auto-login ended without logging in (timeout / no match): go back to title and retry
        DalamudApi.PluginLog.Warning($"[DisconnectRecovery] Auto-login attempt {_attempts}/{MaxAttempts} did not log in.");
        SetState(RecoveryState.WaitingTitle);
    }

    private int MaxAttempts => Math.Max(1, _plugin.Config.ReloginMaxAttempts);

    private void SetState(RecoveryState state) {
        _state = state;
        _stateTimer.Restart();
        _selectOkTimer.Reset();
    }

    private void Reset() {
        _state = RecoveryState.Idle;
        _stateTimer.Reset();
        _selectOkTimer.Reset();
        _attempts = 0;
        _delayMs = 0;
        DismissNotification();
    }

    public void Cancel() {
        if (_state == RecoveryState.LoggingIn)
            _plugin.AutoLoginManager.Stop();
        Reset();
    }

    private void ShowNotification() {
        DismissNotification();

        _notification = DalamudApi.NotificationManager.AddNotification(new Notification {
            Title = "Master Of Puppets",
            Content = $"Connection lost (0x{_lastErrorCode:X4}). Relogin pending.",
            Type = NotificationType.Warning,
            InitialDuration = TimeSpan.MaxValue,
            HardExpiry = DateTime.MaxValue,
            UserDismissable = true,
        });

        _notification.DrawActions += _ => {
            if (ImGui.Button("Cancel")) {
                DalamudApi.PluginLog.Information("[DisconnectRecovery] Relogin cancelled from notification.");
                Cancel();
            }
        };

        _notification.Dismiss += _ => {
            _notification = null;
            if (_state == RecoveryState.Delay)
                Reset();
        };
    }

    private void DismissNotification() {
        var notification = _notification;
        _notification = null;
        notification?.DismissNow();
    }

    private static void NotifyGiveUp(string reason) {
        DalamudApi.NotificationManager.AddNotification(new Notification {
            Title = "Master Of Puppets",
            Content = $"Disconnect recovery stopped: {reason}",
            Type = NotificationType.Error,
            InitialDuration = TimeSpan.FromSeconds(15),
        });
    }

    public void Dispose() {
        DalamudApi.Framework.Update -= OnFrameworkUpdate;
        DismissNotification();
        _lobbyErrorHook?.Dispose();
    }
}
