using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Plugin.Services;

using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

using InteropGenerator.Runtime;

namespace MasterOfPuppets;

[AutoConstruct]
internal sealed unsafe partial class AutoLoginManager : IDisposable {
    private readonly record struct WorldSelectorSnapshot(List<AutoLoginWorldEntry> Worlds, int SelectedWorldIndex);

    private enum LoginState {
        Idle,
        WaitingTitleMenu,
        WaitingWorldList,
        WaitingCharacterList,
        ConfirmingLogin,
    }

    private readonly Configuration _config;
    private readonly Stopwatch _stateTimer = new();
    private LoginState _state = LoginState.Idle;
    private int _stateDelayMs;
    private List<AutoLoginCandidate> _candidates = [];
    private List<string> _worldQueue = [];
    private int _worldIndex;
    private AutoLoginTarget? _target;
    private string _pendingCharacterName = string.Empty;
    private int _pendingCharacterIndex = -1;
    private bool _hasPendingCharacterSelection;
    private AutoLoginCharacterMatch? _pendingCharacterMatch;
    private bool _loggedWorldSelectorSnapshot;
    private bool _loggedCharacterListSnapshot;
    private bool _loggedDirectCharacterListMismatch;
    private bool _loginConfirmationSubmitted;
    private bool _preLoginSelectOkSubmitted;
    private bool _loggedWaitingLoginConfirmation;
    private bool _loggedWaitingWorldListAfterTitleAction;
    private bool _waitingForWorldSelectionSettle;
    private bool _loggedWaitingForWorldSelectionSettle;
    private readonly Stopwatch _lobbyWaitTimer = new();
    private bool _loggedWaitingForLobby;
    private bool _worldSelectionResent;
    private bool _scanInconclusive;
    private int _scanPass;
    private int _titleStartAttempts;
    private IActiveNotification? _cancelNotification;

    private const int StateTimeoutMs = 30_000;
    // started on plugin load: the title can take long to show up (several clients booting at once, slow disks)
    private const int TitleMenuTimeoutMs = 180_000;
    private const int ConfirmingLoginTimeoutMs = 120_000;
    // the title Start callback can be dropped (title still fading in, lobby error back to title): resend it like Lifestream/AutoRetainer
    private const string TitleStartThrottleKey = "AutoLogin.TitleStart";
    private const int TitleStartRetryIntervalMs = 3_000;
    private const int TitleStartMaxAttempts = 5;
    private const int CharacterSelectDelayMinMs = 2_000;
    private const int CharacterSelectDelayMaxMs = 4_000;
    private const int WorldSelectSettleMs = 1_000;
    // no world is selected before the lobby data arrives, unless it takes longer than this
    private const int LobbyDataTimeoutMs = 15_000;
    private const int MaxScanPasses = 2;

    private static AtkArrayDataHolder* AtkArrayDataHolder =>
        &Framework.Instance()->GetUIModule()->GetRaptureAtkModule()->AtkModule.AtkArrayDataHolder;

    private static NumberArrayData** NumberArrays => AtkArrayDataHolder->NumberArrays;
    private static StringArrayData** StringArrays => AtkArrayDataHolder->StringArrays;

    public bool IsRunning => _state != LoginState.Idle;
    /// <summary>True when the last run was stopped by the user (Shift or the notification's Cancel button).</summary>
    public bool LastRunCancelledByUser { get; private set; }


    public void Start() {
        if (IsRunning || DalamudApi.ClientState.IsLoggedIn)
            return;

        _candidates = GetLoginCandidates();
        if (_candidates.Count == 0) {
            DalamudApi.PluginLog.Debug("[AutoLogin] Not starting: no enabled login characters configured.");
            return;
        }

        LastRunCancelledByUser = false;
        _target = null;
        _worldQueue = [];
        _worldIndex = 0;
        _loggedWorldSelectorSnapshot = false;
        _loggedCharacterListSnapshot = false;
        _loggedDirectCharacterListMismatch = false;
        _loginConfirmationSubmitted = false;
        _preLoginSelectOkSubmitted = false;
        _loggedWaitingLoginConfirmation = false;
        _loggedWaitingWorldListAfterTitleAction = false;
        _waitingForWorldSelectionSettle = false;
        _loggedWaitingForWorldSelectionSettle = false;
        _titleStartAttempts = 0;
        ResetScanProgress();
        EzThrottler.Reset(TitleStartThrottleKey);
        ClearPendingCharacterSelection();
        DalamudApi.PluginLog.Information(
            $"[AutoLogin] Starting with candidates: {string.Join(", ", _candidates.Select(FormatCandidate))}.");
        ShowCancelNotification();
        SetState(LoginState.WaitingTitleMenu);
        DalamudApi.Framework.Update += OnFrameworkUpdate;
    }

    public void Stop() => Stop(dismissNotification: true);

    private void Stop(bool dismissNotification) {
        if (!IsRunning)
            return;

        DalamudApi.Framework.Update -= OnFrameworkUpdate;
        _state = LoginState.Idle;
        _stateDelayMs = 0;
        _stateTimer.Reset();
        _candidates = [];
        _worldQueue = [];
        _worldIndex = 0;
        _target = null;
        _loggedWorldSelectorSnapshot = false;
        _loggedCharacterListSnapshot = false;
        _loggedDirectCharacterListMismatch = false;
        _loginConfirmationSubmitted = false;
        _preLoginSelectOkSubmitted = false;
        _loggedWaitingLoginConfirmation = false;
        _loggedWaitingWorldListAfterTitleAction = false;
        _waitingForWorldSelectionSettle = false;
        _loggedWaitingForWorldSelectionSettle = false;
        _titleStartAttempts = 0;
        ResetScanProgress();
        EzThrottler.Reset(TitleStartThrottleKey);
        ClearPendingCharacterSelection();
        if (dismissNotification)
            DismissCancelNotification();
    }

    private void OnFrameworkUpdate(IFramework framework) {
        try {
            if (ImGui.GetIO().KeyShift) {
                DalamudApi.PluginLog.Information("[AutoLogin] Cancelled by Shift.");
                LastRunCancelledByUser = true;
                Stop();
                return;
            }

            if (DalamudApi.ClientState.IsLoggedIn) {
                Stop();
                return;
            }

            if (!AutoLoginPlanner.HasEnabledCandidates(_config.Characters)) {
                DalamudApi.PluginLog.Information("[AutoLogin] Stopping: no enabled login characters configured.");
                Stop();
                return;
            }

            if (_stateTimer.ElapsedMilliseconds > GetStateTimeoutMs()) {
                LogTimeout();
                Stop();
                return;
            }

            if (!_loginConfirmationSubmitted && TryClearPreLoginSelectOk())
                return;

            switch (_state) {
                case LoginState.WaitingTitleMenu:
                    HandleWaitingTitleMenu();
                    break;
                case LoginState.WaitingWorldList:
                    HandleWaitingWorldList();
                    break;
                case LoginState.WaitingCharacterList:
                    HandleWaitingCharacterList();
                    break;
                case LoginState.ConfirmingLogin:
                    HandleConfirmingLogin();
                    break;
            }
        } catch (Exception ex) {
            DalamudApi.PluginLog.Warning(ex, "[AutoLogin] Failed.");
            Stop();
        }
    }

    private bool TryClearPreLoginSelectOk() {
        if (_preLoginSelectOkSubmitted)
            return false;

        if (!GameDialogManager.TryGetSelectOkText(out var text))
            return false;

        if (!AutoLoginDialogMatcher.IsMissingLastLoggedOutCharacterSelectOk(text))
            return false;

        if (!GameDialogManager.ClickOk())
            return true;

        _preLoginSelectOkSubmitted = true;
        _loggedWaitingLoginConfirmation = false;
        _stateTimer.Restart();
        DalamudApi.PluginLog.Debug(
            $"[AutoLogin] Cleared pre-login SelectOk before login confirmation: \"{LogValue(text)}\".");
        return true;
    }

    private void HandleWaitingTitleMenu() {
        if (!IsTitleMenuReadyForAutoLogin())
            return;

        if (TrySendTitleStart())
            SetState(LoginState.WaitingWorldList);
    }

    /// <summary>Sends the title menu Start action, at most once every <see cref="TitleStartRetryIntervalMs"/>.</summary>
    private bool TrySendTitleStart() {
        if (!EzThrottler.Throttle(TitleStartThrottleKey, TitleStartRetryIntervalMs))
            return false;

        if (!SendTitleAction("_TitleMenu", 3, 4))
            return false;

        _titleStartAttempts++;
        DalamudApi.PluginLog.Debug($"[AutoLogin] Sent title menu character select action (attempt {_titleStartAttempts}/{TitleStartMaxAttempts}).");
        return true;
    }

    /// <summary>
    /// The Start action was sent but the title menu is ready again with no character select open:
    /// the callback was dropped or the lobby went back to title after an error, so send it again.
    /// </summary>
    private void RetryTitleStartIfDropped() {
        if (!IsTitleMenuReadyForAutoLogin() || GameDialogManager.IsAddonVisible(GameDialogManager.AddonName.Dialogue))
            return;

        if (_titleStartAttempts >= TitleStartMaxAttempts) {
            if (!_loggedWaitingWorldListAfterTitleAction) {
                _loggedWaitingWorldListAfterTitleAction = true;
                DalamudApi.PluginLog.Warning($"[AutoLogin] Title menu still ready after {_titleStartAttempts} Start attempt(s); waiting for the world list without resubmitting.");
            }

            return;
        }

        if (!EzThrottler.Check(TitleStartThrottleKey))
            return;

        DalamudApi.PluginLog.Information("[AutoLogin] Title menu is ready again but the world list did not open; resending Start.");
        if (TrySendTitleStart())
            _stateTimer.Restart();
    }

    private void HandleWaitingWorldList() {
        if (TryResumeFromOpenCharacterList())
            return;

        if (!GameDialogManager.IsAddonOpen("_CharaSelectWorldServer")) {
            RetryTitleStartIfDropped();
            return;
        }

        var worldSelectorSnapshot = ReadWorldSelectorSnapshot();
        var visibleWorlds = worldSelectorSnapshot.Worlds;
        if (visibleWorlds.Count == 0)
            return;

        var lobbyEntries = ReadLobbyEntries();
        if (!IsLobbyDataReady(lobbyEntries))
            return;

        LogWorldSelectorSnapshot(worldSelectorSnapshot, lobbyEntries);
        if (_worldQueue.Count == 0) {
            var currentLobbyWorlds = GetCurrentLobbyWorlds(lobbyEntries);
            var queueResult = AutoLoginPlanner.BuildWorldQueueWithDiagnostics(_candidates, lobbyEntries, visibleWorlds, currentLobbyWorlds);
            _worldQueue = queueResult.Worlds;
            _worldIndex = 0;
            DalamudApi.PluginLog.Debug(
                $"[AutoLogin] World selector: selectedWorldIndex={worldSelectorSnapshot.SelectedWorldIndex}; currentLobbyWorlds=[{(currentLobbyWorlds.Count == 0 ? "<empty>" : string.Join(", ", currentLobbyWorlds))}].");
            foreach (var diagnostic in queueResult.Diagnostics)
                DalamudApi.PluginLog.Debug($"[AutoLogin] World scan diagnostic: {diagnostic}");
            DalamudApi.PluginLog.Information(
                $"[AutoLogin] World scan queue (lobby current worlds first, then configured home worlds, then visible fallback): {(_worldQueue.Count == 0 ? "<empty>" : string.Join(", ", _worldQueue))}.");
        }

        if (_worldQueue.Count == 0) {
            DalamudApi.PluginLog.Warning("[AutoLogin] Could not build an auto-login world scan queue.");
            DalamudApi.PluginLog.Warning($"[AutoLogin] World selector snapshot: worlds={visibleWorlds.Count} [{FormatWorldSelectorSnapshot(visibleWorlds)}]; lobby={FormatLobbySnapshot(lobbyEntries)}; candidates=[{string.Join(", ", _candidates.Select(FormatCandidate))}]");
            Stop();
            return;
        }

        SelectNextWorldCandidate();
    }

    /// <summary>
    /// The world list opens before the lobby sends the character data. Selecting worlds meanwhile finds nothing
    /// (characters cannot be identified) and may disturb the loading, so wait for it first.
    /// </summary>
    private bool IsLobbyDataReady(IReadOnlyList<AutoLoginLobbyEntry> lobbyEntries) {
        if (!_lobbyWaitTimer.IsRunning) {
            _lobbyWaitTimer.Restart();
            _stateTimer.Restart(); // the state timeout must not cut this wait short
        }

        if (lobbyEntries.Count == 0 && _lobbyWaitTimer.ElapsedMilliseconds < LobbyDataTimeoutMs) {
            if (!_loggedWaitingForLobby) {
                _loggedWaitingForLobby = true;
                DalamudApi.PluginLog.Information("[AutoLogin] World list is open but the lobby character data is empty; waiting for it before selecting a world.");
            }

            return false;
        }

        if (lobbyEntries.Count == 0)
            DalamudApi.PluginLog.Warning($"[AutoLogin] Lobby character data still empty after {_lobbyWaitTimer.ElapsedMilliseconds}ms; scanning worlds anyway.");
        else
            DalamudApi.PluginLog.Information($"[AutoLogin] Lobby character data ready {_lobbyWaitTimer.ElapsedMilliseconds}ms after the world list opened ({lobbyEntries.Count} entries).");

        return true;
    }

    private bool TryResumeFromOpenCharacterList() {
        if (!GameDialogManager.IsAddonVisible("_CharaSelectListMenu"))
            return false;

        var visibleCharacters = CharacterNames;
        if (visibleCharacters.Count == 0)
            return false;

        var lobbyEntries = ReadLobbyEntries();
        LogCharacterListSnapshot(CurrentWorldLabel, visibleCharacters, lobbyEntries);

        if (!AutoLoginPlanner.TryResolveDirectCharacterListMatch(
                _candidates,
                lobbyEntries,
                visibleCharacters,
                out var match,
                out var reason)) {
            if (!_loggedDirectCharacterListMismatch) {
                _loggedDirectCharacterListMismatch = true;
                DalamudApi.PluginLog.Warning(
                    $"[AutoLogin] Character list is open, but no whitelisted auto-login character is selectable yet: {reason}. Continuing to wait for world selector. Checked: {string.Join(", ", _candidates.Select(FormatCandidate))}. Visible: {string.Join(", ", visibleCharacters)}. Lobby: {FormatLobbySnapshot(lobbyEntries)}.");
            }

            return false;
        }

        _target = match.Target;
        DalamudApi.PluginLog.Information(
            $"[AutoLogin] Character list already open; {FormatCharacterMatch(match)}.");
        SetState(LoginState.WaitingCharacterList);
        return true;
    }

    private void HandleWaitingCharacterList() {
        if (_waitingForWorldSelectionSettle && _stateTimer.ElapsedMilliseconds < WorldSelectSettleMs) {
            if (!_loggedWaitingForWorldSelectionSettle) {
                _loggedWaitingForWorldSelectionSettle = true;
                DalamudApi.PluginLog.Debug(
                    $"[AutoLogin] Waiting {WorldSelectSettleMs}ms for character list to settle after selecting {CurrentWorldLabel}.");
            }

            return;
        }

        _waitingForWorldSelectionSettle = false;

        // hidden list: same as no characters yet, GetWorldScanStep decides how long to wait
        List<string> visibleCharacters = GameDialogManager.IsAddonVisible("_CharaSelectListMenu") ? CharacterNames : [];
        var lobbyEntries = ReadLobbyEntries();
        if (visibleCharacters.Count > 0)
            LogCharacterListSnapshot(CurrentWorldLabel, visibleCharacters, lobbyEntries);

        if (!_hasPendingCharacterSelection ||
            _pendingCharacterIndex < 0 ||
            _pendingCharacterIndex >= visibleCharacters.Count ||
            !visibleCharacters[_pendingCharacterIndex].Equals(_pendingCharacterName, StringComparison.InvariantCultureIgnoreCase)) {
            if (_hasPendingCharacterSelection) {
                // the list changed during the selection delay: evaluate it as a freshly selected world
                ClearPendingCharacterSelection();
                _stateTimer.Restart();
            }

            if (!AutoLoginPlanner.TryFindVisibleCandidateMatch(
                    _candidates,
                    lobbyEntries,
                    visibleCharacters,
                    CurrentWorldLabel,
                    out var match,
                    out var reason)) {
                HandleNoMatchOnWorld(visibleCharacters, lobbyEntries, reason);
                return;
            }

            _pendingCharacterName = match.Target.CharacterName;
            _pendingCharacterIndex = match.Index;
            _pendingCharacterMatch = match;
            _target = match.Target;
            _hasPendingCharacterSelection = true;
            _stateDelayMs = Random.Shared.Next(CharacterSelectDelayMinMs, CharacterSelectDelayMaxMs + 1);
            _stateTimer.Restart();
            DalamudApi.PluginLog.Debug(
                $"[AutoLogin] Found {_pendingCharacterName}; {FormatCharacterMatch(match)}; waiting {_stateDelayMs}ms before character selection.");
            return;
        }

        if (_stateTimer.ElapsedMilliseconds < _stateDelayMs) {
            DalamudApi.PluginLog.Debug(
                $"[AutoLogin] Waiting before selecting character: {_stateTimer.ElapsedMilliseconds}/{_stateDelayMs}ms.");
            return;
        }

        var selected = SendTitleAction("_CharaSelectListMenu", 3, 29, 3, 0, 3, _pendingCharacterIndex);
        DalamudApi.PluginLog.Debug(
            $"[AutoLogin] Character callback success={selected}; checked={string.Join(", ", _candidates.Select(FormatCandidate))}; visible={string.Join(", ", visibleCharacters)}; selected={_pendingCharacterName}; index={_pendingCharacterIndex}; match={FormatPendingCharacterMatch()}.");
        if (selected) {
            DalamudApi.PluginLog.Information(
                $"[AutoLogin] Selected character {_pendingCharacterName} at index {_pendingCharacterIndex} after {_stateTimer.ElapsedMilliseconds}ms. Match: {FormatPendingCharacterMatch()}.");
            SetState(LoginState.ConfirmingLogin);
        } else {
            DalamudApi.PluginLog.Warning(
                $"[AutoLogin] No checked character was visible. Checked: {string.Join(", ", _candidates.Select(FormatCandidate))}. Visible: {string.Join(", ", visibleCharacters)}. Match: {FormatPendingCharacterMatch()}.");
            Stop();
        }
    }

    private void HandleNoMatchOnWorld(IReadOnlyList<string> visibleCharacters, IReadOnlyList<AutoLoginLobbyEntry> lobbyEntries, string reason) {
        var elapsedMs = _stateTimer.ElapsedMilliseconds;
        var step = AutoLoginPlanner.GetWorldScanStep(
            CurrentWorldLabel,
            visibleCharacters,
            lobbyEntries,
            CurrentLobbyWorldName.Equals(CurrentWorldLabel, StringComparison.InvariantCultureIgnoreCase),
            _worldSelectionResent,
            elapsedMs);

        switch (step) {
            case AutoLoginWorldScanStep.Wait:
                return;
            case AutoLoginWorldScanStep.ResendSelection:
                _worldSelectionResent = true;
                var resent = SelectWorld(CurrentWorldLabel, out var worldIndex);
                DalamudApi.PluginLog.Information(
                    $"[AutoLogin] Game still on world '{LogValue(CurrentLobbyWorldName)}' {elapsedMs}ms after selecting {CurrentWorldLabel}; selection sent again at world index {worldIndex} (success={resent}).");
                return;
        }

        if (step == AutoLoginWorldScanStep.AdvanceInconclusive)
            _scanInconclusive = true;

        DalamudApi.PluginLog.Information(
            $"[AutoLogin] No whitelisted character found on {CurrentWorldLabel} after {elapsedMs}ms ({step}; lobby world: {LogValue(CurrentLobbyWorldName)}). Reason: {reason}. Checked: {string.Join(", ", _candidates.Select(FormatCandidate))}. Visible: {string.Join(", ", visibleCharacters)}. Lobby: {FormatLobbySnapshot(lobbyEntries)}.");
        SelectNextWorldCandidate();
    }

    private void HandleConfirmingLogin() {
        if (_loginConfirmationSubmitted)
            return;

        if (!GameDialogManager.IsAddonVisible(GameDialogManager.AddonName.SelectYesno)) {
            if (!_loggedWaitingLoginConfirmation) {
                _loggedWaitingLoginConfirmation = true;
                DalamudApi.PluginLog.Debug("[AutoLogin] Waiting for login confirmation SelectYesno.");
            }

            return;
        }

        _loginConfirmationSubmitted = true;
        _stateTimer.Restart();
        if (SendTitleAction(GameDialogManager.AddonName.SelectYesno, 3, 0)) {
            DalamudApi.PluginLog.Debug("[AutoLogin] Submitted login confirmation SelectYesno once; waiting for login completion.");
        } else {
            DalamudApi.PluginLog.Warning("[AutoLogin] Login confirmation SelectYesno was visible, but callback submission failed; waiting for login completion.");
        }
    }

    private void SelectNextWorldCandidate() {
        ClearPendingCharacterSelection();
        while (_worldIndex < _worldQueue.Count) {
            var world = _worldQueue[_worldIndex++];
            if (!SelectWorld(world, out var selectedWorldIndex)) {
                DalamudApi.PluginLog.Debug($"[AutoLogin] World '{world}' was not selectable from the current world list.");
                continue;
            }

            _target = new AutoLoginTarget(string.Empty, world);
            _loggedCharacterListSnapshot = false;
            DalamudApi.PluginLog.Information(
                $"[AutoLogin] Checking whitelisted characters on {world} at world index {selectedWorldIndex} ({_worldIndex}/{_worldQueue.Count}).");
            _waitingForWorldSelectionSettle = true;
            _loggedWaitingForWorldSelectionSettle = false;
            _worldSelectionResent = false;
            SetState(LoginState.WaitingCharacterList);
            return;
        }

        if (_scanInconclusive && _scanPass < MaxScanPasses) {
            DalamudApi.PluginLog.Information("[AutoLogin] Some worlds did not finish loading; scanning the worlds again.");
            _scanPass++;
            _scanInconclusive = false;
            _worldQueue = [];
            _worldIndex = 0;
            _loggedWorldSelectorSnapshot = false;
            _loggedWaitingForLobby = false;
            _lobbyWaitTimer.Reset();
            SetState(LoginState.WaitingWorldList);
            return;
        }

        DalamudApi.PluginLog.Warning(
            $"[AutoLogin] None of the configured characters were found on the current data center. Checked worlds: {(_worldQueue.Count == 0 ? "<empty>" : string.Join(", ", _worldQueue))}. Candidates: {string.Join(", ", _candidates.Select(FormatCandidate))}.");
        Stop();
    }

    private int GetStateTimeoutMs() => _state switch {
        LoginState.WaitingTitleMenu => TitleMenuTimeoutMs,
        LoginState.ConfirmingLogin => ConfirmingLoginTimeoutMs,
        _ => StateTimeoutMs,
    };

    private void LogTimeout() {
        if (_state == LoginState.ConfirmingLogin) {
            DalamudApi.PluginLog.Information(
                $"[AutoLogin] Login confirmation still pending after {ConfirmingLoginTimeoutMs}ms; stopping auto-login watcher after character selection was submitted.");
            return;
        }

        DalamudApi.PluginLog.Warning(BuildStateDiagnostics());
        DalamudApi.PluginLog.Warning($"[AutoLogin] Timed out in state {_state}.");
    }

    private string BuildStateDiagnostics() {
        var worldSelectorSnapshot = TryRead(() => ReadWorldSelectorSnapshot());
        var worldSelectorWorlds = worldSelectorSnapshot.Worlds ?? [];
        var characterNames = TryReadList(() => CharacterNames);
        var lobbyEntries = TryReadList(ReadLobbyEntries);

        return
            $"[AutoLogin] State diagnostics: state={_state}; " +
            $"{FormatAddonState("_TitleMenu")}; " +
            $"{FormatAddonState("_CharaSelectWorldServer")}; " +
            $"{FormatAddonState("_CharaSelectListMenu")}; " +
            $"{FormatAddonState(GameDialogManager.AddonName.SelectYesno)}; " +
            $"{FormatAddonState(GameDialogManager.AddonName.SelectOk)}; " +
            $"lobbyWorld={LogValue(TryReadLobbyWorldName())}; " +
            $"selectedWorldIndex={worldSelectorSnapshot.SelectedWorldIndex}; " +
            $"worlds={worldSelectorWorlds.Count} [{FormatWorldSelectorSnapshot(worldSelectorWorlds)}]; " +
            $"characters={characterNames.Count} [{Preview(characterNames)}]; " +
            $"lobbyEntries={lobbyEntries.Count} [{FormatLobbySnapshot(lobbyEntries)}]; " +
            $"worldQueueIndex={_worldIndex}; worldQueue=[{string.Join(", ", _worldQueue)}]; " +
            $"titleStartAttempts={_titleStartAttempts}; " +
            $"loginConfirmationSubmitted={_loginConfirmationSubmitted}; " +
            $"candidates=[{string.Join(", ", _candidates.Select(FormatCandidate))}]";
    }

    private void LogWorldSelectorSnapshot(WorldSelectorSnapshot snapshot, IReadOnlyList<AutoLoginLobbyEntry> lobbyEntries) {
        if (_loggedWorldSelectorSnapshot)
            return;

        _loggedWorldSelectorSnapshot = true;
        DalamudApi.PluginLog.Information(
            $"[AutoLogin] World selector snapshot: lobbyWorld={LogValue(CurrentLobbyWorldName)}; addonOrder=[{Preview(ReadAddonWorldNames())}]; selectedWorldIndex={snapshot.SelectedWorldIndex}; worlds={snapshot.Worlds.Count} [{FormatWorldSelectorSnapshot(snapshot.Worlds)}]; lobbyEntries={lobbyEntries.Count} [{FormatLobbySnapshot(lobbyEntries)}].");
    }

    private void LogCharacterListSnapshot(string selectedWorldName, IReadOnlyList<string> characterNames, IReadOnlyList<AutoLoginLobbyEntry> lobbyEntries) {
        if (_loggedCharacterListSnapshot)
            return;

        _loggedCharacterListSnapshot = true;
        DalamudApi.PluginLog.Debug(
            $"[AutoLogin] Character list decision input: selectedWorld=\"{LogValue(selectedWorldName)}\"; candidates=[{string.Join(", ", _candidates.Select(FormatCandidate))}]; characters={characterNames.Count} [{Preview(characterNames)}]; lobbyEntries={lobbyEntries.Count} [{FormatLobbySnapshot(lobbyEntries)}].");
    }

    private static string FormatAddonState(string addonName) {
        try {
            return $"{addonName}=open:{GameDialogManager.IsAddonOpen(addonName)},visible:{GameDialogManager.IsAddonVisible(addonName)}";
        } catch (Exception ex) {
            return $"{addonName}=error:{ex.GetType().Name}";
        }
    }

    private static List<T> TryReadList<T>(Func<List<T>> read) {
        try {
            return read();
        } catch {
            return [];
        }
    }

    private static T TryRead<T>(Func<T> read) where T : struct {
        try {
            return read();
        } catch {
            return default;
        }
    }

    private static string Preview(IReadOnlyList<string> values) =>
        string.Join(", ", values.Take(8));

    private static string FormatLobbySnapshot(IReadOnlyList<AutoLoginLobbyEntry> entries) {
        if (entries.Count == 0)
            return "<empty>";

        return string.Join("; ", entries.Select(FormatLobbyEntry));
    }

    private static string FormatWorldSelectorSnapshot(IReadOnlyList<AutoLoginWorldEntry> entries) {
        if (entries.Count == 0)
            return "<empty>";

        return string.Join("; ", entries.Take(16).Select(FormatWorldSelectorEntry));
    }

    private static string FormatWorldSelectorEntry(AutoLoginWorldEntry entry) {
        var countText = entry.CharacterCount == null ? "unknown" : entry.CharacterCount.ToString();
        return $"idx={entry.SelectorIndex} id={entry.WorldId} name=\"{LogValue(entry.Name)}\" count={countText}";
    }

    private static string FormatLobbyEntry(AutoLoginLobbyEntry entry, int index) {
        var rawJsonLength = string.IsNullOrEmpty(entry.RawJson) ? 0 : entry.RawJson.Length;
        return
            $"idx={index} cid={entry.ContentId} " +
            $"name=\"{LogValue(entry.Name)}\" " +
            $"current=\"{LogValue(entry.CurrentWorldName)}\" currentId={entry.CurrentWorldId} " +
            $"home=\"{LogValue(entry.HomeWorldName)}\" homeId={entry.HomeWorldId} " +
            $"clientSelectWorld=\"{LogValue(entry.ClientSelectWorldName)}\" rawJsonLen={rawJsonLength}";
    }

    private static string LogValue(string value) =>
        string.IsNullOrWhiteSpace(value)
            ? "<blank>"
            : value.Replace("\"", "\\\"", StringComparison.Ordinal);

    private static string FormatCandidate(AutoLoginCandidate candidate) =>
        string.IsNullOrWhiteSpace(candidate.HomeWorldName)
            ? $"{candidate.Name}({candidate.ContentId})"
            : $"{candidate.Name}@{candidate.HomeWorldName}({candidate.ContentId})";

    private string FormatPendingCharacterMatch() =>
        _pendingCharacterMatch == null
            ? $"method=<unknown>; selectedWorld=\"{LogValue(CurrentWorldLabel)}\""
            : FormatCharacterMatch(_pendingCharacterMatch.Value);

    private static string FormatCharacterMatch(AutoLoginCharacterMatch match) =>
        $"method={match.Confidence}; candidate={FormatCandidate(match.Candidate)}; target={FormatTarget(match.Target)}; visibleIndex={match.Index}; reason=\"{LogValue(match.Reason)}\"";

    private static string FormatTarget(AutoLoginTarget target) =>
        string.IsNullOrWhiteSpace(target.WorldName)
            ? $"\"{LogValue(target.CharacterName)}\""
            : $"\"{LogValue(target.CharacterName)}@{LogValue(target.WorldName)}\"";

    private List<AutoLoginCandidate> GetLoginCandidates() {
        return AutoLoginPlanner.BuildCandidates(_config.Characters);
    }

    private void SetState(LoginState state) {
        _state = state;
        _stateDelayMs = 0;
        if (state == LoginState.WaitingCharacterList)
            ClearPendingCharacterSelection();
        if (state == LoginState.ConfirmingLogin) {
            _loginConfirmationSubmitted = false;
            _loggedWaitingLoginConfirmation = false;
        }
        _stateTimer.Restart();
    }

    private static bool SelectWorld(string worldName, out int index) {
        var entry = ReadWorldSelectorSnapshot().Worlds.FirstOrDefault(i => i.Name.Equals(worldName, StringComparison.InvariantCultureIgnoreCase));
        index = entry.Name == null ? -1 : entry.SelectorIndex;
        if (index < 0)
            return false;

        if (!GameDialogManager.IsAddonOpen("_CharaSelectWorldServer"))
            return false;

        return SendTitleAction("_CharaSelectWorldServer", 3, 25, 3, 0, 3, index);
    }

    private string CurrentWorldLabel => _target == null || string.IsNullOrWhiteSpace(_target.Value.WorldName)
        ? "the selected world"
        : _target.Value.WorldName;

    /// <summary>World the lobby agent has selected, empty when unknown.</summary>
    private static string CurrentLobbyWorldName {
        get {
            var lobby = AgentLobby.Instance();
            if (lobby == null || lobby->WorldId == 0)
                return string.Empty;

            return WorldHelper.GetWorld(lobby->WorldId)?.Name.ToString() ?? string.Empty;
        }
    }

    private static string TryReadLobbyWorldName() {
        try {
            return CurrentLobbyWorldName;
        } catch {
            return string.Empty;
        }
    }

    private void ResetScanProgress() {
        _lobbyWaitTimer.Reset();
        _loggedWaitingForLobby = false;
        _worldSelectionResent = false;
        _scanInconclusive = false;
        _scanPass = 1;
    }

    private void ClearPendingCharacterSelection() {
        _pendingCharacterName = string.Empty;
        _pendingCharacterIndex = -1;
        _hasPendingCharacterSelection = false;
        _pendingCharacterMatch = null;
        _stateDelayMs = 0;
    }

    private void ShowCancelNotification() {
        DismissCancelNotification();

        _cancelNotification = DalamudApi.NotificationManager.AddNotification(new Notification {
            Title = "Master Of Puppets",
            Content = "Auto-login running. Hold Shift or click Cancel to stop.",
            Type = NotificationType.Info,
            InitialDuration = TimeSpan.MaxValue,
            HardExpiry = DateTime.MaxValue,
            UserDismissable = true,
        });

        _cancelNotification.DrawActions += _ => {
            if (ImGui.Button("Cancel")) {
                DalamudApi.PluginLog.Information("[AutoLogin] Cancelled from notification.");
                LastRunCancelledByUser = true;
                Stop();
            }
        };

        _cancelNotification.Dismiss += _ => {
            if (IsRunning) {
                LastRunCancelledByUser = true;
                Stop(dismissNotification: false);
            }
            _cancelNotification = null;
        };
    }

    private void DismissCancelNotification() {
        var notification = _cancelNotification;
        _cancelNotification = null;
        notification?.DismissNow();
    }

    // TODO: replace by GameDialogManager.FireCallback?
    private static bool SendTitleAction(string addonName, params long[] args) {
        if (args.Length % 2 != 0)
            throw new ArgumentException("The parameter length must be an integer multiple of 2.", nameof(args));

        var addon = (AtkUnitBase*)DalamudApi.GameGui.GetAddonByName(addonName, 1).Address;
        if (addon == null)
            return false;

        fixed (long* values = args) {
            addon->FireCallback((uint)args.Length / 2u, (AtkValue*)values, true);
        }

        return true;
    }

    /// <summary>
    /// Always read from the string array, whose order is the index the select callback is given (same as Lifestream and
    /// SimpleTweaks). The addon's own WorldEntries can fill in later and in another order, so it is only logged.
    /// </summary>
    private static WorldSelectorSnapshot ReadWorldSelectorSnapshot() {
        var worlds = WorldNames
            .Select((world, index) => new AutoLoginWorldEntry(world, 0, index, null))
            .ToList();
        return new WorldSelectorSnapshot(worlds, SelectedWorldIndex);
    }

    private static List<string> WorldNames {
        get {
            var result = new List<string>();
            for (var i = 0; i < 128; i++) {
                var text = ReadStringArray(1, i);
                if (string.IsNullOrWhiteSpace(text))
                    break;
                result.Add(text);
            }
            return result;
        }
    }

    private static List<string> ReadAddonWorldNames() {
        if (!GameDialogManager.IsAddonOpen("_CharaSelectWorldServer"))
            return [];

        var addonAddress = DalamudApi.GameGui.GetAddonByName("_CharaSelectWorldServer", 1).Address;
        if (addonAddress == 0)
            return [];

        var addon = (AddonCharaSelectWorldServer*)addonAddress;
        var entries = addon->WorldEntries;
        var result = new List<string>((int)entries.Count);
        for (var i = 0; i < entries.Count; i++) {
            var entry = entries[i];
            var name = entry.DisplayName.ToString();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            result.Add($"{name}({entry.CharacterCount})");
        }

        return result;
    }

    private static List<string> CharacterNames {
        get {
            var result = new List<string>();
            var count = CharacterCount;
            var limit = count > 0 ? Math.Min(count, 40) : 40;
            for (var i = 0; i < limit; i++) {
                var text = ReadStringArray(1, 60 + i);
                if (string.IsNullOrWhiteSpace(text))
                    break;
                result.Add(text);
            }
            return result;
        }
    }

    private static List<AutoLoginLobbyEntry> ReadLobbyEntries() {
        var lobby = AgentLobby.Instance();
        if (lobby == null)
            return [];

        var entries = lobby->LobbyData.CharaSelectEntries;
        var result = new List<AutoLoginLobbyEntry>((int)entries.Count);
        for (var i = 0; i < entries.Count; i++) {
            var entry = entries[i].Value;
            if (entry == null)
                continue;

            result.Add(new AutoLoginLobbyEntry(
                entry->ContentId,
                entry->NameString,
                entry->CurrentWorldNameString,
                entry->CurrentWorldId,
                entry->HomeWorldNameString,
                entry->HomeWorldId,
                entry->RawJsonString,
                entry->ClientSelectData.WorldNameString));
        }

        return result;
    }

    private static int CharacterCount {
        get {
            var numberArray = NumberArrays[2];
            return numberArray == null ? 0 : numberArray->IntArray[1];
        }
    }

    private static int SelectedWorldIndex {
        get {
            var numberArray = NumberArrays[2];
            return numberArray == null ? -1 : numberArray->IntArray[167];
        }
    }

    private static string ReadStringArray(int arrayIndex, int stringIndex) {
        var stringArray = StringArrays[arrayIndex];
        if (stringArray == null || stringIndex < 0 || stringIndex >= stringArray->Size)
            return string.Empty;

        return (*(CStringPointer*)((byte*)stringArray->StringArray + stringIndex * (nint)Unsafe.SizeOf<CStringPointer>())).ToString();
    }

    internal static bool IsTitleMenuReadyForAutoLogin() {
        if (DalamudApi.ClientState.IsLoggedIn || DalamudApi.Condition.Any())
            return false;

        if (GameDialogManager.IsAddonOpen("TitleDCWorldMap") || GameDialogManager.IsAddonOpen("TitleConnect"))
            return false;

        if (!IsScreenReady())
            return false;

        var titleAddress = DalamudApi.GameGui.GetAddonByName("_TitleMenu", 1).Address;
        if (titleAddress == 0)
            return false;

        // same checks as AutoRetainer/ECommons (_TitleMenu.IsReady): the menu is drawn before its buttons take input
        var title = (AtkUnitBase*)titleAddress;
        return title->IsVisible
               && title->IsReady
               && GameDialogManager.IsAddonReady(title)
               && title->UldManager.NodeListCount > 7
               && title->UldManager.NodeList[3] != null
               && title->UldManager.NodeList[3]->Color.A == 0xFF
               && title->UldManager.NodeList[7] != null
               && title->UldManager.NodeList[7]->IsVisible();
    }

    /// <summary>No loading screen or fade running (ECommons GenericHelpers.IsScreenReady).</summary>
    private static bool IsScreenReady() =>
        !GameDialogManager.IsAddonVisible("NowLoading")
        && !GameDialogManager.IsAddonVisible("FadeMiddle")
        && !GameDialogManager.IsAddonVisible("FadeBack");

    private static List<string> GetCurrentLobbyWorlds(IReadOnlyList<AutoLoginLobbyEntry> lobbyEntries) {
        var result = new List<string>();
        foreach (var entry in lobbyEntries) {
            if (string.IsNullOrWhiteSpace(entry.CurrentWorldName) ||
                result.Contains(entry.CurrentWorldName, StringComparer.InvariantCultureIgnoreCase))
                continue;

            result.Add(entry.CurrentWorldName);
        }

        return result;
    }

    public void Dispose() {
        Stop();
    }

}
