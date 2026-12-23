using System;

using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;

using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace MasterOfPuppets;

/// <summary>The parts of <see cref="PerformanceUiManager"/>; the names are the arguments of "/mop performance".</summary>
[Flags]
internal enum PerformanceOptions {
    None = 0,
    Chat = 1,
    Target = 2,
    Nameplates = 4,
    All = Chat | Target | Nameplates,
}

/// <summary>
/// Gives back what the game takes away while performing, each part with its own setting: the chat's context menus,
/// changing target, and the nameplates. The settings are this client's only and start off (see
/// <see cref="Configuration.PerformanceChatMenu"/>). <see cref="PerformanceUiMonitor"/> shows the state for the Debug window.
/// <para>
/// The chat only builds its menus when every <see cref="RequiredMask"/> bit of the UIInputModule flags is set, its
/// block byte is clear, and the UI lock state is 0. Performance mode hides UI groups, which clears one of those bits.
/// </para>
/// <para>Changing target has its own lock, a TargetSystem bit that performance mode also sets.</para>
/// </summary>
internal sealed unsafe class PerformanceUiManager : IFrameworkTickable, IDisposable {
    /// <summary>Bits the chat requires before it opens a menu.</summary>
    public const ushort RequiredMask = 0xA4;

    // UIInputModule: ((Flags & 0xA4) == 0xA4) && !(Block & 1). The field offsets (0x16, 0x14) are kept in the
    // signature on purpose: if a patch moves them it no longer matches, and UIInputModuleEx is never used.
    private const string CanUseChatMenusSig = "F6 41 16 01 74 ?? 32 C0 C3 0F B6 41 14 24 A4 3C A4 0F 94 C0 C3";

    // TargetSystem: Flags |= 0x20 and forgets the hovered object. Same reason to keep the offset (0x135).
    private const string LockTargetSig = "80 89 35 01 00 00 20 33 C0 48 89 81 ?? ?? ?? ?? 48 89 81 ?? ?? ?? ?? C3";
    public const byte TargetLockBit = 0x20;

    // groups whose hiding clears the flag: the game ignores ActionBars (0x10) here
    private const uint BlockingUiGroups = 0x2F;
    public const uint UiGroupMask = 0x7F;
    // what performance mode hides: Hud, Nameplates and ActionBars
    private const uint PerformanceHiddenUi = 0x16;

    private readonly Configuration _config;
    private readonly ICondition _condition;
    // the group stayed hidden after one try: do not undo hides made by something else
    private bool _nameplatesGaveUp;

    public PerformanceUiManager(Configuration config, ICondition condition, ISigScanner sigScanner) {
        _config = config;
        _condition = condition;

        ChatMenuAvailable = sigScanner.TryScanText(CanUseChatMenusSig, out _);
        if (!ChatMenuAvailable)
            DalamudApi.PluginLog.Warning("[PerformanceUi] chat menu check not found, chat menu option disabled");

        TargetAvailable = sigScanner.TryScanText(LockTargetSig, out _);
        if (!TargetAvailable)
            DalamudApi.PluginLog.Warning("[PerformanceUi] target lock not found, target option disabled");
    }

    /// <summary>False when the game code changed: the input flags are never written then.</summary>
    public bool ChatMenuAvailable { get; }

    /// <summary>False when the game code changed: the target lock is never written then.</summary>
    public bool TargetAvailable { get; }

    /// <summary>Input flags currently held on.</summary>
    public ushort ForcedBits { get; private set; }

    /// <summary>True while the game's target lock is held off.</summary>
    public bool TargetUnlocked { get; private set; }

    /// <summary>True while the nameplates are kept on screen.</summary>
    public bool NameplatesShown { get; private set; }

    /// <summary>The settings turned on for this client.</summary>
    public PerformanceOptions Enabled =>
        (_config.PerformanceChatMenu ? PerformanceOptions.Chat : 0)
        | (_config.PerformanceTarget ? PerformanceOptions.Target : 0)
        | (_config.PerformanceNameplates ? PerformanceOptions.Nameplates : 0);

    /// <summary>Turns the given settings on or off for this client; the others stay as they are.</summary>
    public void SetEnabled(PerformanceOptions options, bool enabled) {
        if (options.HasFlag(PerformanceOptions.Chat)) _config.PerformanceChatMenu = enabled;
        if (options.HasFlag(PerformanceOptions.Target)) _config.PerformanceTarget = enabled;
        if (options.HasFlag(PerformanceOptions.Nameplates)) _config.PerformanceNameplates = enabled;

        var name = options == PerformanceOptions.All ? "Performance" : $"Performance {options}";
        DalamudApi.ChatGui.Print("", $"MOP: {name} {(enabled ? "ON" : "OFF")}", enabled ? Style.Colors.SeGreen : Style.Colors.SeRed);

        if (enabled && ((options.HasFlag(PerformanceOptions.Chat) && !ChatMenuAvailable)
                || (options.HasFlag(PerformanceOptions.Target) && !TargetAvailable)))
            DalamudApi.ChatGui.PrintError("MOP: some Performance options are unavailable (signature not found)");
    }

    /// <summary>Turns the given settings off when all of them are on, otherwise on.</summary>
    public void Toggle(PerformanceOptions options) => SetEnabled(options, (Enabled & options) != options);

    private bool WantsChatMenu => _config.PerformanceChatMenu && ChatMenuAvailable;
    private bool WantsTarget => _config.PerformanceTarget && TargetAvailable;
    private bool WantsNameplates => _config.PerformanceNameplates;
    // something to undo or reset, even with every option off
    private bool HasState => ForcedBits != 0 || TargetUnlocked || NameplatesShown || _nameplatesGaveUp;

    private bool Performing => _condition[ConditionFlag.Performing];

    public void Tick(IFramework framework) {
        if (!WantsChatMenu && !WantsTarget && !WantsNameplates && !HasState) return;

        if (!Performing) {
            // the game sets the bits again when it shows the UI, and drops its target lock: nothing of ours to undo
            ForcedBits = 0;
            TargetUnlocked = false;
            NameplatesShown = false;
            _nameplatesGaveUp = false;
            return;
        }

        // first: toggling a UI group makes the game recompute the input flags
        UpdateNameplates();
        UpdateChatMenu();
        UpdateTarget();
    }

    public void Dispose() {
        RestoreFlags();
        RestoreTargetLock();
        // nameplates are left visible: the game shows them itself when the performance ends, and hiding them
        // again needs the framework thread
    }

    private void UpdateNameplates() {
        if (!WantsNameplates) {
            _nameplatesGaveUp = false;
            if (!NameplatesShown) return;

            NameplatesShown = false;
            if (HiddenUi() is { } hidden && (hidden & (uint)UiFlags.Nameplates) == 0) ToggleNameplates(false);
            return;
        }

        // only when exactly the performance groups are hidden, so a cutscene or another feature that hides more
        // keeps its own state
        if (_nameplatesGaveUp || HiddenUi() != PerformanceHiddenUi) return;

        ToggleNameplates(true);
        NameplatesShown = HiddenUi() is { } left && (left & (uint)UiFlags.Nameplates) == 0;
        _nameplatesGaveUp = !NameplatesShown;
    }

    private void UpdateChatMenu() {
        if (!WantsChatMenu) {
            RestoreFlags();
            return;
        }

        var input = InputModule();
        if (input == null) return;
        var missing = (ushort)(RequiredMask & ~input->Flags);
        if (missing == 0) return;
        ForcedBits |= missing;
        input->Flags |= missing;
    }

    private void UpdateTarget() {
        if (!WantsTarget) {
            RestoreTargetLock();
            return;
        }

        var target = Target();
        if (target == null || (target->Flags & TargetLockBit) == 0) return;
        TargetUnlocked = true;
        target->Flags &= unchecked((byte)~TargetLockBit);
    }

    /// <summary>
    /// Clears only the bits this class set, and only while the UI is still hidden: once it is shown they are
    /// the game's own, and clearing them would leave the chat menus blocked.
    /// </summary>
    private void RestoreFlags() {
        var bits = ForcedBits;
        ForcedBits = 0;
        if (bits == 0 || !Performing || HiddenUi() is not { } hidden || (hidden & BlockingUiGroups) == 0) return;

        var input = InputModule();
        if (input != null) input->Flags &= (ushort)~bits;
    }

    /// <summary>Locks again only what this class unlocked, and only while performing: leaving it unlocks for real.</summary>
    private void RestoreTargetLock() {
        var unlocked = TargetUnlocked;
        TargetUnlocked = false;
        if (!unlocked || !Performing) return;

        var target = Target();
        if (target != null) target->Flags |= TargetLockBit;
    }

    /// <summary>
    /// The game disables typed commands whenever part of the UI is hidden, and performance mode enables them again
    /// after hiding its groups. Toggling a group repeats the first step only, so that bit is put back here.
    /// </summary>
    private static void ToggleNameplates(bool show) {
        var uiModule = UIModule.Instance();
        var shell = uiModule->GetRaptureShellModule();
        var commandsUnavailable = shell->IsTextCommandUnavailable;
        uiModule->ToggleUi(UiFlags.Nameplates, show);
        shell->IsTextCommandUnavailable = commandsUnavailable;
    }

    /// <summary>The UI groups hidden now, or null while the UI is not loaded.</summary>
    private static uint? HiddenUi() {
        var unitManager = RaptureAtkUnitManager.Instance();
        return unitManager == null ? null : (uint)unitManager->UiFlags & UiGroupMask;
    }

    private static TargetSystemEx* Target() => (TargetSystemEx*)TargetSystem.Instance();

    private static UIInputModuleEx* InputModule() {
        var uiModule = UIModule.Instance();
        return uiModule == null ? null : (UIInputModuleEx*)uiModule->GetUIInputModule();
    }
}
