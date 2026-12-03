using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

using Lumina.Text.ReadOnly;

namespace MasterOfPuppets;

internal static unsafe partial class GameDialogManager {

    public static class AddonName {
        // common
        public const string SelectYesno = "SelectYesno";
        public const string SelectOk = "SelectOk";
        public const string Dialogue = "Dialogue"; // lobby error dialog (message + OK)
        public const string Repair = "Repair";
        public const string SelectString = "SelectString";
        public const string SelectIconString = "SelectIconString"; // NPC talk menu with icons (menders, vendors...)
        // teleport
        public const string HousingMenu = "HousingMenu";
        public const string HousingSelectBlock = "HousingSelectBlock";
        public const string WorldTravelSelect = "WorldTravelSelect";
        public const string TeleportHousingFriend = "TeleportHousingFriend";
        public const string TeleportTown = "TeleportTown";
        public const string TelepotTown = "TelepotTown"; // aethernet list (game typo)
        public const string ContentsFinderConfirm = "ContentsFinderConfirm";
    }

    public static bool IsAddonVisible(string name) {
        var addon = RaptureAtkUnitManager.Instance()->GetAddonByName(name);
        return addon != null && addon->IsVisible;
    }

    public static bool IsAddonOpen(string name) {
        var addon = RaptureAtkUnitManager.Instance()->GetAddonByName(name);
        return addon != null;
    }

    public static bool IsAddonReady(string name) {
        var addon = RaptureAtkUnitManager.Instance()->GetAddonByName(name);
        return addon != null && addon->IsVisible && addon->IsReady && addon->IsFullyLoaded(); //&& addon->UldManager.LoadedState != AtkLoadState.Loaded;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsAddonReady(AtkUnitBase* Addon)
    => Addon->IsVisible && Addon->UldManager.LoadedState == AtkLoadState.Loaded && Addon->IsFullyLoaded();

    public static bool IsReady(this ref AtkUnitBase Addon)
        => Addon.IsVisible && Addon.UldManager.LoadedState == AtkLoadState.Loaded && Addon.IsFullyLoaded();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsAddonReady(AtkComponentNode* Addon)
        => Addon->AtkResNode.IsVisible() && Addon->Component->UldManager.LoadedState == AtkLoadState.Loaded;


    /// <summary>Finds and clicks the first entry whose text contains <paramref name="searchText"/> in <paramref name="addonName"/>.</summary>
    public static bool SelectStringByText(string searchText, string addonName = AddonName.SelectString) {
        var addon = (AddonSelectString*)GetAddonByName(addonName);
        if (addon == null) return false;
        var count = addon->PopupMenu.PopupMenu.EntryCount;
        if (count == 0) return false;
        for (var i = 0; i < count; i++) {
            var ptr = addon->PopupMenu.PopupMenu.EntryNames[i].Value;
            if (ptr == null) continue;
            var text = new ReadOnlySeStringSpan(ptr).ExtractText();
            if (string.IsNullOrEmpty(text)) continue;
            if (text.Contains(searchText, System.StringComparison.OrdinalIgnoreCase))
                return FireCallback(addonName, i);
        }
        return false;
    }

    /// <summary>
    /// Clicks the SelectString entry matching <paramref name="text"/> (exact first, then contains).
    /// Falls back to <paramref name="fallbackIndex"/> when no text matches.
    /// </summary>
    public static bool SelectStringByTextOrIndex(string? text, int fallbackIndex, string addonName = AddonName.SelectString) {
        var addon = (AddonSelectString*)GetAddonByName(addonName);
        if (addon == null) return false;
        var count = addon->PopupMenu.PopupMenu.EntryCount;
        if (count == 0) return false;

        if (!string.IsNullOrWhiteSpace(text)) {
            var needle = text.Trim();
            var entries = new string[count];
            for (var i = 0; i < count; i++) {
                var ptr = addon->PopupMenu.PopupMenu.EntryNames[i].Value;
                entries[i] = ptr == null ? string.Empty : new ReadOnlySeStringSpan(ptr).ExtractText().Trim();
            }
            for (var i = 0; i < count; i++)
                if (string.Equals(entries[i], needle, System.StringComparison.OrdinalIgnoreCase))
                    return FireCallback(addonName, i);
            for (var i = 0; i < count; i++)
                if (entries[i].Contains(needle, System.StringComparison.OrdinalIgnoreCase))
                    return FireCallback(addonName, i);
        }

        // fallbackIndex < 0: text match only
        return fallbackIndex >= 0 && count > fallbackIndex && FireCallback(addonName, fallbackIndex);
    }

    /// <summary>Clicks the entry at zero-based <paramref name="index"/> in <paramref name="addonName"/>. Locale-independent.</summary>
    public static bool SelectStringAtIndex(int index, string addonName = AddonName.SelectString) {
        var addon = (AddonSelectString*)GetAddonByName(addonName);
        if (addon == null) return false;
        var count = addon->PopupMenu.PopupMenu.EntryCount;
        // for (var i = 0; i < count; i++) {
        //     var ptr = addon->PopupMenu.PopupMenu.EntryNames[i].Value;
        //     if (ptr == null) continue;
        //     var text = new ReadOnlySeStringSpan(ptr).ExtractText();
        //     if (string.IsNullOrEmpty(text)) continue;
        //     DalamudApi.PluginLog.Warning($"i: {i} - {text}");
        // }
        return count > index && FireCallback(addonName, index);
    }

    public static void LogSelectString(string addonName = AddonName.SelectString) {
        var addon = (AddonSelectString*)GetAddonByName(addonName);
        if (addon == null) return;
        var count = addon->PopupMenu.PopupMenu.EntryCount;

        for (var i = 0; i < count; i++) {
            var ptr = addon->PopupMenu.PopupMenu.EntryNames[i].Value;
            if (ptr == null) continue;
            var text = new ReadOnlySeStringSpan(ptr).ExtractText();
            if (string.IsNullOrEmpty(text)) continue;
            DalamudApi.PluginLog.Warning($"i: {i} - {text}");
        }
    }

    public static bool ClickYes() => FireCallback(AddonName.SelectYesno, 0);
    // public static bool ClickYes() => ClickAddonButton<AddonSelectYesno>(AddonName.SelectYesno, a => a->YesButton);
    public static bool ClickNo() => FireCallback(AddonName.SelectYesno, 1);
    // public static bool ClickNo() => ClickAddonButton<AddonSelectYesno>(AddonName.SelectYesno, a => a->NoButton);
    public static bool ClickOk() => ClickAddonButton<AddonSelectOk>(AddonName.SelectOk, a => a->OkButton);
    public static bool TryGetSelectYesnoText(out string text) {
        text = string.Empty;
        var addon = (AddonSelectYesno*)GetAddonByName(AddonName.SelectYesno);
        if (addon == null || addon->PromptText == null)
            return false;

        text = new ReadOnlySeStringSpan(addon->PromptText->NodeText.AsSpan()).ExtractText();
        if (string.IsNullOrWhiteSpace(text))
            text = addon->PromptText->NodeText.ToString();

        return !string.IsNullOrWhiteSpace(text);
    }

    public static bool TryGetSelectOkText(out string text) {
        text = string.Empty;
        var addon = (AddonSelectOk*)GetAddonByName(AddonName.SelectOk);
        if (addon == null || addon->PromptText == null)
            return false;

        var rawText = addon->PromptText->NodeText.ToString();
        text = new ReadOnlySeStringSpan(addon->PromptText->NodeText.AsSpan()).ExtractText();
        if (string.IsNullOrWhiteSpace(text))
            text = rawText;

        return !string.IsNullOrWhiteSpace(text);
    }

    private const uint DialogueOkButtonNodeId = 4; // ECommons AddonMaster.Dialogue: GetComponentButtonById(4)

    /// <summary>
    /// Clicks the OK button of the lobby "Dialogue" addon (title screen error window).
    /// Uses button node id 4 (as ECommons/Lifestream); falls back to the first visible, enabled
    /// button in the NodeList when that node is missing or has no OwnerNode.
    /// </summary>
    public static bool ClickDialogueOk() {
        var addon = GetAddonByName(AddonName.Dialogue);
        if (addon == null) return false;

        var okButton = addon->GetComponentButtonById(DialogueOkButtonNodeId);
        if (okButton != null && okButton->AtkComponentBase.OwnerNode != null) {
            if (!okButton->IsEnabled || !okButton->AtkResNode->IsVisible()) return false;
            var okRes = okButton->AtkComponentBase.OwnerNode->AtkResNode;
            var okEvt = okRes.AtkEventManager.Event;
            if (okEvt == null) return false;
            addon->ReceiveEvent(okEvt->State.EventType, (int)okEvt->Param, okEvt);
            return true;
        }

        for (var i = 0; i < addon->UldManager.NodeListCount; i++) {
            var node = addon->UldManager.NodeList[i];
            if (node == null || (int)node->Type < 1000 || !node->IsVisible()) continue;

            var componentNode = (AtkComponentNode*)node;
            var component = componentNode->Component;
            if (component == null || component->GetComponentType() != ComponentType.Button) continue;

            var button = (AtkComponentButton*)component;
            if (!button->IsEnabled) continue;

            var evt = node->AtkEventManager.Event;
            if (evt == null) continue;

            addon->ReceiveEvent(evt->State.EventType, (int)evt->Param, evt);
            return true;
        }

        return false;
    }

    /// <summary>Reads the visible text of the lobby "Dialogue" addon (for logging).</summary>
    public static bool TryGetDialogueText(out string text) {
        text = string.Empty;
        var addon = GetAddonByName(AddonName.Dialogue);
        if (addon == null) return false;

        var sb = new StringBuilder();
        for (var i = 0; i < addon->UldManager.NodeListCount; i++) {
            var node = addon->UldManager.NodeList[i];
            if (node == null || node->Type != NodeType.Text || !node->IsVisible()) continue;

            var textNode = (AtkTextNode*)node;
            var value = new ReadOnlySeStringSpan(textNode->NodeText.AsSpan()).ExtractText().Trim();
            if (string.IsNullOrEmpty(value)) continue;
            if (sb.Length > 0) sb.Append(" | ");
            sb.Append(value);
        }

        text = sb.ToString();
        return text.Length > 0;
    }

    public static bool ClickRepairAll() => ClickAddonButton<AddonRepair>(AddonName.Repair, a => a->RepairAllButton);

    /// <summary>Closes the NPC repair window (and the talk that opened it).</summary>
    public static void CloseRepair() {
        var agent = AgentModule.Instance()->GetAgentByInternalId(AgentId.Repair);
        if (agent != null && agent->IsAgentActive()) agent->Hide();
    }

    /// <summary>
    /// Clicks the SelectIconString entry matching <paramref name="text"/> (exact first, then contains),
    /// falling back to <paramref name="fallbackIndex"/> (ignored when negative).
    /// </summary>
    public static bool SelectIconStringByTextOrIndex(string? text, int fallbackIndex) {
        var addon = (AddonSelectIconString*)GetAddonByName(AddonName.SelectIconString);
        if (addon == null) return false;
        var count = addon->PopupMenu.PopupMenu.EntryCount;
        if (count == 0) return false;

        if (!string.IsNullOrWhiteSpace(text)) {
            var needle = text.Trim();
            var entries = new string[count];
            for (var i = 0; i < count; i++) {
                var ptr = addon->PopupMenu.PopupMenu.EntryNames[i].Value;
                entries[i] = ptr == null ? string.Empty : new ReadOnlySeStringSpan(ptr).ExtractText().Trim();
            }
            for (var i = 0; i < count; i++)
                if (string.Equals(entries[i], needle, System.StringComparison.OrdinalIgnoreCase))
                    return FireCallback(AddonName.SelectIconString, i);
            for (var i = 0; i < count; i++)
                if (entries[i].Contains(needle, System.StringComparison.OrdinalIgnoreCase))
                    return FireCallback(AddonName.SelectIconString, i);
        }

        return fallbackIndex >= 0 && count > fallbackIndex && FireCallback(AddonName.SelectIconString, fallbackIndex);
    }
    public static bool ClickContentsFinderConfirm() => ClickAddonButton<AddonContentsFinderConfirm>(AddonName.ContentsFinderConfirm, a => a->CommenceButton);
    // ContentsFinderConfirm // addon->ReceiveEvent(AtkEventType.ButtonClick, 8, &eventData, &inputData);

    // Private
    private static AtkUnitBase* GetAddonByName(string name) {
        var addon = RaptureAtkUnitManager.Instance()->GetAddonByName(name);
        return addon != null && addon->IsVisible ? addon : null;
    }

    public static void ShowMoogleCollection() {
        var agent = AgentModule.Instance()->GetAgentByInternalId(AgentId.MoogleCollection);
        if (agent == null) return;
        agent->Show();
    }

    /// <summary>
    /// Attempts to get first instance of addon by name.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="Addon"></param>
    /// <param name="AddonPtr"></param>
    /// <returns></returns>
    public static bool TryGetAddonByName<T>(string name, out T* AddonPtr) where T : unmanaged {
        var addon = RaptureAtkUnitManager.Instance()->GetAddonByName(name);
        if (addon != null && addon->IsVisible) {
            AddonPtr = (T*)addon;
            return true;
        } else {
            AddonPtr = null;
            return false;
        }
    }

    private delegate AtkComponentButton* ButtonSelector<T>(T* addon) where T : unmanaged;
    private static bool ClickAddonButton<T>(string name, ButtonSelector<T> selector)
            where T : unmanaged {
        var addon = GetAddonByName(name);
        if (addon == null) return false;
        // if (!IsAddonReady(name)) return false;
        var btn = selector((T*)addon);
        if (btn == null || !btn->IsEnabled || !btn->AtkResNode->IsVisible()) return false;
        var btnRes = btn->AtkComponentBase.OwnerNode->AtkResNode;
        var evt = (AtkEvent*)btnRes.AtkEventManager.Event;
        addon->ReceiveEvent(evt->State.EventType, (int)evt->Param, btnRes.AtkEventManager.Event);
        return true;
    }

    // C# type → AtkValue.Type: int→Int, uint→UInt, float→Float, bool→Bool, string→String
    // Uses Marshal.AllocHGlobal so string values can be allocated and freed safely (supports string args).
    internal static bool FireCallback(string addonName, params object[] args) {
        var addon = GetAddonByName(addonName);
        if (addon == null) return false;

        var atkValues = (AtkValue*)Marshal.AllocHGlobal(args.Length * sizeof(AtkValue));
        try {
            for (var i = 0; i < args.Length; i++) {
                atkValues[i] = args[i] switch {
                    int v => new AtkValue { Type = AtkValueType.Int, Int = v },
                    uint v => new AtkValue { Type = AtkValueType.UInt, UInt = v },
                    float v => new AtkValue { Type = AtkValueType.Float, Float = v },
                    bool v => new AtkValue { Type = AtkValueType.Bool, Byte = (byte)(v ? 1 : 0) },
                    string v => AllocStringValue(v),
                    _ => default,
                };
            }
            addon->FireCallback((uint)args.Length, atkValues, true);
            return true;
        } finally {
            for (var i = 0; i < args.Length; i++) {
                if (atkValues[i].Type == AtkValueType.String)
                    Marshal.FreeHGlobal((nint)(byte*)atkValues[i].String);
            }
            Marshal.FreeHGlobal((nint)atkValues);
        }
    }

    private static AtkValue AllocStringValue(string s) {
        var bytes = Encoding.UTF8.GetBytes(s);
        var ptr = Marshal.AllocHGlobal(bytes.Length + 1);
        Marshal.Copy(bytes, 0, ptr, bytes.Length);
        Marshal.WriteByte(ptr, bytes.Length, 0);
        return new AtkValue { Type = AtkValueType.String, String = (byte*)ptr };
    }
}
