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
    // the lobby "Dialogue" error popup shows up ~2-3s after the error, and the lobby needs ~2-3s to reload after OK:
    // the title must stay ready with no dialog open for this long before auto-login is scheduled
    private const int TitleSettleMs = 4_000;
    // ClientState.Logout(type, code): type 0 / code 10000 = normal logout. Disconnects come as type 1 or 2
    // (seen: "Type 2, Code 90001", "Type 1, Code 90006"), both leave the lobby "Dialogue" box open on a black screen
    private const int LogoutTypeNormal = 0;
    private const int LogoutCodeNormal = 10000;

    private delegate byte LobbyErrorHandlerDelegate(nint a1, nint a2, nint a3);

    private readonly Configuration _config;
    private readonly AutoLoginManager _autoLogin;
    private readonly Hook<LobbyErrorHandlerDelegate>? _lobbyErrorHook;
    private readonly Stopwatch _stateTimer = new();
    private readonly Stopwatch _selectOkTimer = new();
    private readonly Stopwatch _titleSettleTimer = new();

    private RecoveryState _state = RecoveryState.Idle;
    private enum RecoverySource {
        Lobby,  // LobbyErrorHandler hook
        Game,   // ClientState.Logout while in game
    }

    private volatile bool _errorIntercepted;
    private volatile int _pendingSource;
    private RecoverySource _source;
    private volatile string _lastErrorText = string.Empty;
    private bool _seenLoggedOut;
    private bool _seenTitleMenu;
    private bool _dismissingNotification;
    private int _attempts;
    private int _delayMs;
    private IActiveNotification? _notification;

    public bool IsAvailable => _lobbyErrorHook != null;
    public bool IsActive => _state != RecoveryState.Idle;

    public DisconnectRecoveryManager(Configuration config, AutoLoginManager autoLogin) {
        _config = config;
        _autoLogin = autoLogin;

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
        DalamudApi.ClientState.Logout += OnLogout;
    }

    /// <summary>
    /// In-game disconnects (e.g. "Logout: Type 2, Code 90002") do not go through the LobbyErrorHandler:
    /// the client goes back to title and shows the "Dialogue" error box, so relogin is armed from here.
    /// </summary>
    private void OnLogout(int type, int code) {
        if (type == LogoutTypeNormal || code == LogoutCodeNormal) {
            DalamudApi.PluginLog.Debug($"[DisconnectRecovery] Normal logout ignored (type {type}, code {code}).");
            return;
        }

        DalamudApi.PluginLog.Information($"[DisconnectRecovery] Disconnect logout detected (type {type}, code {code}).");
        if (!_config.AutoReloginOnGameDisconnect)
            return;

        _lastErrorText = code.ToString();
        _pendingSource = (int)RecoverySource.Game;
        _errorIntercepted = true;
    }

    private byte LobbyErrorHandlerDetour(nint a1, nint a2, nint a3) {
        try {
            if (_config.PreventClientCloseOnError && a3 != 0) {
                var flags = *(byte*)a3;
                var code = (flags & 0xF) > 0 ? *(uint*)(a3 + 8) : 0u;
                var code16 = (ushort)code;

                if (code > 0) {
                    if (code16 == AuthErrorCode) {
                        DalamudApi.PluginLog.Warning($"[DisconnectRecovery] Auth error 0x{code16:X4}: not intercepted, the client must be restarted.");
                    } else {
                        *(long*)(a3 + 8) = ConnectionLostCode;
                        _lastErrorText = $"0x{code16:X4}";
                        _pendingSource = (int)RecoverySource.Lobby;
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

            if (!DalamudApi.ClientState.IsLoggedIn)
                _seenLoggedOut = true;

            if (DalamudApi.ClientState.IsLoggedIn) {
                // armed from the Logout event: IsLoggedIn may still be true while the client is leaving the world
                if (!_seenLoggedOut)
                    return;

                DalamudApi.PluginLog.Information($"[DisconnectRecovery] Logged back in after {_attempts} attempt(s).");
                Reset();
                return;
            }

            if (!IsSourceEnabled(_source)) {
                Reset();
                return;
            }

            if (_state != RecoveryState.LoggingIn && ImGui.GetIO().KeyShift) {
                DalamudApi.PluginLog.Information("[DisconnectRecovery] Relogin cancelled by Shift.");
                Reset();
                return;
            }

            if (DetectManualTakeover())
                return;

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

    private bool IsSourceEnabled(RecoverySource source) => source switch {
        RecoverySource.Lobby => _config.PreventClientCloseOnError && _config.AutoReloginOnDisconnect,
        RecoverySource.Game => _config.AutoReloginOnGameDisconnect,
        _ => false,
    };

    private void OnErrorIntercepted() {
        // a recovery already running keeps its source: a lobby error during an in-game-disconnect relogin is just a retry
        var source = _state == RecoveryState.Idle ? (RecoverySource)_pendingSource : _source;
        if (!IsSourceEnabled(source))
            return;

        _source = source;

        // an error during our own relogin: the auto-login state machine is stuck, drop it and retry
        if (_autoLogin.IsRunning)
            _autoLogin.Stop();

        if (_state == RecoveryState.Idle)
            _attempts = 0;

        _seenLoggedOut = !DalamudApi.ClientState.IsLoggedIn;

        DalamudApi.PluginLog.Information($"[DisconnectRecovery] Relogin armed (error {_lastErrorText}, attempt {_attempts + 1}/{MaxAttempts}).");
        SetState(RecoveryState.WaitingTitle);
        ShowNotification(WaitingTitleText);
    }

    private void HandleWaitingTitle() {
        if (_stateTimer.ElapsedMilliseconds > TitleWaitTimeoutMs) {
            DalamudApi.PluginLog.Warning("[DisconnectRecovery] Timed out waiting for the title screen; relogin aborted.");
            NotifyGiveUp("Timed out waiting for the title screen.");
            Reset();
            return;
        }

        if (_autoLogin.IsRunning)
            return;

        // dismiss the lobby error dialogs shown on the way back to title
        if (TryDismissLobbyDialog()) {
            _titleSettleTimer.Reset();
            return;
        }

        if (!AutoLoginManager.IsTitleMenuReadyForAutoLogin()) {
            _titleSettleTimer.Reset();
            return;
        }

        // title is ready: wait a bit so a late "Dialogue" popup (or the lobby reload after OK) is not missed
        if (!_titleSettleTimer.IsRunning) {
            _titleSettleTimer.Restart();
            return;
        }

        if (_titleSettleTimer.ElapsedMilliseconds < TitleSettleMs)
            return;

        if (_attempts >= MaxAttempts) {
            DalamudApi.PluginLog.Warning($"[DisconnectRecovery] Giving up after {_attempts} attempt(s).");
            NotifyGiveUp($"Relogin failed after {_attempts} attempt(s).");
            Reset();
            return;
        }

        if (!AutoLoginPlanner.HasEnabledCandidates(_config.Characters)) {
            DalamudApi.PluginLog.Warning("[DisconnectRecovery] No characters with auto-login enabled; relogin skipped.");
            NotifyGiveUp("No characters with auto-login enabled.");
            Reset();
            return;
        }

        var baseMs = Math.Max(0, _config.ReloginDelaySeconds) * 1000;
        var randomMs = Math.Max(0, _config.ReloginRandomDelaySeconds) * 1000;
        _delayMs = baseMs + Random.Shared.Next(0, randomMs + 1);
        DalamudApi.PluginLog.Information($"[DisconnectRecovery] Title screen ready; relogin in {_delayMs / 1000f:0.0}s (attempt {_attempts + 1}/{MaxAttempts}).");
        ShowNotification();
        SetState(RecoveryState.Delay);
    }

    /// <summary>
    /// Clicks OK on a visible lobby error dialog ("Dialogue" or "SelectOk"), throttled.
    /// Returns true while a dialog is visible, so the caller keeps waiting.
    /// </summary>
    private bool TryDismissLobbyDialog() {
        // never click in character select: the login queue window is also a SelectOk and its button leaves the queue
        if (IsCharacterSelectOpen())
            return false;

        var dialogueVisible = GameDialogManager.IsAddonVisible(GameDialogManager.AddonName.Dialogue);
        if (!dialogueVisible && !GameDialogManager.IsAddonVisible(GameDialogManager.AddonName.SelectOk))
            return false;

        if (_selectOkTimer.IsRunning && _selectOkTimer.ElapsedMilliseconds <= SelectOkClickIntervalMs)
            return true;

        if (dialogueVisible) {
            if (GameDialogManager.TryGetDialogueText(out var text))
                DalamudApi.PluginLog.Information($"[DisconnectRecovery] Dismissing lobby Dialogue: \"{text}\".");
            if (!GameDialogManager.ClickDialogueOk())
                DalamudApi.PluginLog.Debug("[DisconnectRecovery] Dialogue OK button not found/enabled yet.");
        } else {
            if (GameDialogManager.TryGetSelectOkText(out var text))
                DalamudApi.PluginLog.Debug($"[DisconnectRecovery] Dismissing lobby dialog: \"{text}\".");
            GameDialogManager.ClickOk();
        }

        _selectOkTimer.Restart();
        return true;
    }

    private void HandleDelay() {
        // a lobby dialog popped up late: dismiss it and wait for the title to settle again
        if (TryDismissLobbyDialog()) {
            DalamudApi.PluginLog.Information("[DisconnectRecovery] Lobby dialog appeared during relogin delay; waiting for title again.");
            SetState(RecoveryState.WaitingTitle);
            _selectOkTimer.Restart(); // keep the click throttle just applied
            return;
        }

        var remainingMs = _delayMs - _stateTimer.ElapsedMilliseconds;
        if (remainingMs > 0) {
            if (_notification != null)
                _notification.Content = $"Connection lost ({_lastErrorText}). Relogin in {Math.Ceiling(remainingMs / 1000f)}s (attempt {_attempts + 1}/{MaxAttempts}). Hold Shift or click Cancel to stop.";
            return;
        }

        DismissNotification();
        _attempts++;
        DalamudApi.PluginLog.Information($"[DisconnectRecovery] Starting auto-login (attempt {_attempts}/{MaxAttempts}).");
        _autoLogin.Start();
        SetState(RecoveryState.LoggingIn);
    }

    private void HandleLoggingIn() {
        if (_autoLogin.IsRunning)
            return;

        if (_autoLogin.LastRunCancelledByUser) {
            DalamudApi.PluginLog.Information("[DisconnectRecovery] Auto-login cancelled by user; relogin stopped.");
            Reset();
            return;
        }

        // auto-login ended without logging in (timeout / no match): go back to title and retry
        DalamudApi.PluginLog.Warning($"[DisconnectRecovery] Auto-login attempt {_attempts}/{MaxAttempts} did not log in.");
        SetState(RecoveryState.WaitingTitle);
        ShowNotification(WaitingTitleText);
    }

    private static bool IsCharacterSelectOpen() =>
        GameDialogManager.IsAddonOpen("_CharaSelectWorldServer") || GameDialogManager.IsAddonVisible("_CharaSelectListMenu");

    /// <summary>
    /// While we are only waiting (not running auto-login), the user moving from the title screen into
    /// character select means a manual login: stop the recovery so it does not interfere.
    /// </summary>
    private bool DetectManualTakeover() {
        if (_state is not (RecoveryState.WaitingTitle or RecoveryState.Delay))
            return false;

        if (GameDialogManager.IsAddonVisible("_TitleMenu"))
            _seenTitleMenu = true;

        if (!_seenTitleMenu || !IsCharacterSelectOpen())
            return false;

        DalamudApi.PluginLog.Information("[DisconnectRecovery] Character select opened manually; relogin cancelled.");
        Reset();
        return true;
    }

    private int MaxAttempts => Math.Max(1, _config.ReloginMaxAttempts);

    private string WaitingTitleText =>
        $"Connection lost ({_lastErrorText}). Waiting for the title screen to relogin (attempt {_attempts + 1}/{MaxAttempts}). Hold Shift or click Cancel to stop.";

    private void SetState(RecoveryState state) {
        _state = state;
        _stateTimer.Restart();
        _selectOkTimer.Reset();
        _titleSettleTimer.Reset();
        if (state == RecoveryState.WaitingTitle)
            _seenTitleMenu = false;
    }

    private void Reset() {
        _state = RecoveryState.Idle;
        _stateTimer.Reset();
        _selectOkTimer.Reset();
        _titleSettleTimer.Reset();
        _attempts = 0;
        _delayMs = 0;
        DismissNotification();
    }

    public void Cancel() {
        if (_state == RecoveryState.LoggingIn)
            _autoLogin.Stop();
        Reset();
    }

    private void ShowNotification(string? content = null) {
        content ??= $"Connection lost ({_lastErrorText}). Relogin pending.";
        if (_notification != null) {
            _notification.Content = content;
            return;
        }

        _notification = DalamudApi.NotificationManager.AddNotification(new Notification {
            Title = "Master Of Puppets",
            Content = content,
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
            // closed by the user (not by us) while still waiting: treat it as cancel
            if (!_dismissingNotification && _state is RecoveryState.WaitingTitle or RecoveryState.Delay) {
                DalamudApi.PluginLog.Information("[DisconnectRecovery] Notification closed; relogin cancelled.");
                Reset();
            }
        };
    }

    private void DismissNotification() {
        var notification = _notification;
        _notification = null;
        if (notification == null)
            return;

        _dismissingNotification = true;
        try {
            notification.DismissNow();
        } finally {
            _dismissingNotification = false;
        }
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
        DalamudApi.ClientState.Logout -= OnLogout;
        DismissNotification();
        _lobbyErrorHook?.Dispose();
    }
}
