using System;
using System.Collections.Generic;

using Dalamud.Memory;
using Dalamud.Utility;

using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

using Lumina.Text.ReadOnly;
namespace MasterOfPuppets;

// based on: Lifestream Utils
internal static unsafe partial class GameDialogManager {

    internal static List<string> GetAddonEntries(AddonSelectString* addon) {
        var list = new List<string>();
        for (var i = 0; i < addon->PopupMenu.PopupMenu.EntryCount; i++) {
            list.Add(MemoryHelper.ReadSeStringNullTerminated((nint)addon->PopupMenu.PopupMenu.EntryNames[i].Value).ToString().Trim());
        }
        //PluginLog.Debug($"{list.Print()}");
        return list;
    }

    // WorldTranslate string array: world names start at 3 when there are no tabs,
    // or at (2 + tabCount) when tabs are present (JP/NA have 4 tabs -> offset 6; EU has 2 tabs -> offset 4).
    // The list ends at the first empty entry: 8 worlds on a regular DC, every world of the region on CN
    // (single merged DC, no tabs, ~27 entries). Capped by the array size, never by a fixed count.
    private const int WorldNamesOffset = 3;

    private static int GetWorldNamesOffset() {
        var tabCount = WorldCatalog.GetCurrentWorldTravelTabCount();
        return tabCount > 1 ? 2 + tabCount : WorldNamesOffset;
    }

    internal static List<string> GetAvailableWorldDestinations() {
        var ret = new List<string>();
        var stringArray = RaptureAtkModule.Instance()->AtkArrayDataHolder.StringArrays[(int)StringArrayType.WorldTranslate];
        if (stringArray != null) {
            var start = GetWorldNamesOffset();
            for (var i = start; i < stringArray->Size; i++) {
                var str = stringArray->StringArray[i];
                if (str.HasValue) {
                    var worldName = MemoryHelper.ReadStringNullTerminated((nint)str.Value).Trim();
                    if (worldName.IsNullOrEmpty()) break;
                    ret.Add(worldName);
                }
            }
        }
        return ret;
    }

    internal static string[] GetAvailableAethernetDestinations() {
        if (TryGetAddonByName<AtkUnitBase>("TelepotTown", out var addon) && IsAddonReady(addon)) {
            List<string> arr = [];
            for (var i = 1; i <= 52; i++) {
                var item = addon->UldManager.NodeList[16]->GetAsAtkComponentNode()->Component->UldManager.NodeList[i];
                var text = new ReadOnlySeStringSpan(item->GetAsAtkComponentNode()->Component->UldManager.NodeList[3]->GetAsAtkTextNode()->NodeText.AsSpan()).ExtractText().Trim();
                if (text == "") break;
                arr.Add(text);
            }
            return [.. arr];
        }
        return Array.Empty<string>();
    }

    // internal static bool TrySelectSpecificEntry(string text, Func<bool> Throttle) {
    //     return TrySelectSpecificEntry(new string[] { text }, Throttle);
    // }

    // internal static bool TrySelectSpecificEntry(IEnumerable<string> text, Func<bool> Throttle) {
    //     if (TryGetAddonByName<AddonSelectString>("SelectString", out var addon) && IsAddonReady(&addon->AtkUnitBase)) {
    //         var entry = GetEntries(addon).FirstOrDefault(x => x.EqualsAny(text));
    //         if (entry != null) {
    //             var index = GetEntries(addon).IndexOf(entry);
    //             if (index >= 0 && Throttle()) {
    //                 FireCallback("SelectString", index);
    //                 DalamudApi.PluginLog.Debug($"TrySelectSpecificEntry: selecting {entry}/{index} as requested by {string.Join(", ", text)}");
    //                 return true;
    //             }
    //         }
    //     }
    //     return false;
    // }

    // internal static List<string> GetEntries(AddonSelectString* addon) {
    //     var list = new List<string>();
    //     for (var i = 0; i < addon->PopupMenu.PopupMenu.EntryCount; i++) {
    //         var ptr = addon->PopupMenu.PopupMenu.EntryNames[i].Value;
    //         if (ptr == null) continue;
    //         var text = new ReadOnlySeStringSpan(ptr).ExtractText().Trim();
    //         if (string.IsNullOrEmpty(text)) continue;
    //         list.Add(text);
    //     }
    //     return list;
    // }
}
