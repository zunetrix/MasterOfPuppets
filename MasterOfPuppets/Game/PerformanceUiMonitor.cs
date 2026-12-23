using System;
using System.Collections.Generic;

using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;

using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace MasterOfPuppets;

/// <summary>
/// Debug only: reads everything that decides whether the chat menus, targeting and nameplates work, and records its
/// changes on request. It never writes to the game; <see cref="PerformanceUiManager"/> does that.
/// </summary>
internal sealed unsafe class PerformanceUiMonitor : IFrameworkTickable {
    internal readonly record struct Snapshot(
        bool Performing,
        ushort InputFlags,
        byte InputBlock,
        int LockStateA,
        int LockStateB,
        uint HiddenUi,
        bool MenuExists,
        bool MenuVisible,
        uint MenuUiFlags,
        byte MenuHideCount,
        byte TargetFlags
    ) {
        public ushort MissingFlags => (ushort)(PerformanceUiManager.RequiredMask & ~InputFlags);
        public bool FlagsPass => MissingFlags == 0 && (InputBlock & 1) == 0;
        // same rule as the game: 2 and 4 block, and so does any value with bit 3
        public bool LockPass => !IsLocked(LockStateA) && !IsLocked(LockStateB);
        public bool TargetLocked => (TargetFlags & PerformanceUiManager.TargetLockBit) != 0;
        public bool NameplatesHidden => (HiddenUi & (uint)UiFlags.Nameplates) != 0;
        public bool ChatMenuAllowed => FlagsPass && LockPass;

        private static bool IsLocked(int state) => state is 2 or 4 || (state & 8) != 0;
    }

    internal sealed record Entry(DateTime Time, Snapshot State, bool Forced, bool TargetForced);

    private const int MaxEntries = 200;

    private readonly PerformanceUiManager _manager;
    private readonly ICondition _condition;
    // oldest first; only touched on the framework thread, which also draws the UI
    private readonly List<Entry> _entries = [];
    private Snapshot? _last;
    private bool _recording;

    public PerformanceUiMonitor(PerformanceUiManager manager, ICondition condition) {
        _manager = manager;
        _condition = condition;
    }

    public IReadOnlyList<Entry> Entries => _entries;

    /// <summary>Records every change of the state, also while the Debug window is closed.</summary>
    public bool Recording {
        get => _recording;
        set {
            _recording = value;
            _last = null;
        }
    }

    public void Clear() => _entries.Clear();

    public Snapshot? Read() {
        var uiModule = UIModule.Instance();
        if (uiModule == null) return null;
        var input = (UIInputModuleEx*)uiModule->GetUIInputModule();
        var atkModule = (RaptureAtkModuleEx*)uiModule->GetRaptureAtkModule();
        var unitManager = RaptureAtkUnitManager.Instance();
        var target = (TargetSystemEx*)TargetSystem.Instance();
        if (target == null || input == null || atkModule == null || unitManager == null) return null;

        var menu = unitManager->GetAddonByName("ContextMenu");
        return new Snapshot(
            _condition[ConditionFlag.Performing],
            input->Flags,
            input->Block,
            atkModule->LockStateA,
            atkModule->LockStateB,
            (uint)unitManager->UiFlags & PerformanceUiManager.UiGroupMask,
            menu != null,
            menu != null && menu->IsVisible,
            menu != null ? (uint)menu->UiFlags : 0,
            menu != null ? menu->UiFlagsHideCount : (byte)0,
            target->Flags);
    }

    /// <summary>Runs before the manager's tick: the log shows what the game wrote, and what MoP changed on the next frame.</summary>
    public void Tick(IFramework framework) {
        if (!_recording || Read() is not { } state || state == _last) return;

        _last = state;
        _entries.Add(new Entry(DateTime.Now, state, _manager.ForcedBits != 0, _manager.TargetUnlocked));
        if (_entries.Count > MaxEntries)
            _entries.RemoveRange(0, _entries.Count - MaxEntries);
    }
}
