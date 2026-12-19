using System;
using System.Collections.Generic;

using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

using Lumina.Text.ReadOnly;

namespace MasterOfPuppets;

/// <summary>
/// Reads and drives the NPC shop windows used by <see cref="NpcPurchaseMirror"/>.
/// <list type="bullet">
/// <item><c>Shop</c> (gil shops): item count in AtkValues[2], item ids from AtkValues[441]; buy = callback (0, index, quantity, 0).</item>
/// <item><c>ShopExchangeCurrency</c> / <c>ShopExchangeItem</c> (SpecialShop: scrips, tomestones, item exchange):
/// items from <see cref="AgentShop.ItemReceiveSpan"/>; buy = callback (0, index, quantity, 0).</item>
/// </list>
/// Offsets and callbacks as used by GatherBuddy Reborn (Vulcan vendors) and ECommons' AddonMaster.
/// </summary>
internal static unsafe class NpcShopUi {
    public const string GilShop = "Shop";
    public const string CurrencyShop = "ShopExchangeCurrency";
    public const string ItemShop = "ShopExchangeItem";
    public const string CurrencyDialog = "ShopExchangeCurrencyDialog";
    public const string ItemDialog = "ShopExchangeItemDialog";
    public const string SelectYesno = GameDialogManager.AddonName.SelectYesno;
    public const string SelectString = GameDialogManager.AddonName.SelectString;
    public const string SelectIconString = GameDialogManager.AddonName.SelectIconString;
    public const string Talk = "Talk";

    public static readonly string[] Shops = [GilShop, CurrencyShop, ItemShop];
    public static readonly string[] Dialogs = [CurrencyDialog, ItemDialog];
    public static readonly string[] Menus = [SelectIconString, SelectString];

    /// <summary>Windows whose callbacks are written to the log while the mirror is on (diagnostic).</summary>
    public static readonly HashSet<string> Watched = [GilShop, CurrencyShop, ItemShop, CurrencyDialog, ItemDialog, SelectYesno, SelectString, SelectIconString, "InputNumeric"];

    private const int GilShopCountIndex = 2;
    private const int GilShopItemIdIndex = 441;
    private const int MaxShopItems = 60;

    /// <summary>First shop window that is open and ready, or null.</summary>
    public static string GetOpenShop() {
        foreach (var name in Shops)
            if (GameDialogManager.IsAddonReady(name)) return name;
        return null;
    }

    /// <summary>First shop window that is visible (ready or not), or null.</summary>
    public static string GetVisibleShop() {
        foreach (var name in Shops)
            if (GameDialogManager.IsAddonVisible(name)) return name;
        return null;
    }

    /// <summary>First NPC menu (SelectIconString, SelectString) that is open and ready, or null.</summary>
    public static string GetOpenMenu() {
        foreach (var name in Menus)
            if (GameDialogManager.IsAddonReady(name)) return name;
        return null;
    }

    /// <summary>Whether any window of an NPC interaction is visible (shop, dialog, menu, talk, yes/no).</summary>
    public static bool AnyInteractionWindowVisible() {
        foreach (var name in Shops) if (GameDialogManager.IsAddonVisible(name)) return true;
        foreach (var name in Dialogs) if (GameDialogManager.IsAddonVisible(name)) return true;
        foreach (var name in Menus) if (GameDialogManager.IsAddonVisible(name)) return true;
        return GameDialogManager.IsAddonVisible(Talk) || GameDialogManager.IsAddonVisible(SelectYesno);
    }

    /// <summary>Item ids of the open shop in list order (the position is the index the buy callback takes).</summary>
    public static List<uint> GetItemIds(string shop) {
        var ids = new List<uint>();
        if (shop == GilShop) {
            var addon = RaptureAtkUnitManager.Instance()->GetAddonByName(GilShop);
            if (addon == null || !addon->IsVisible) return ids;
            var count = Math.Min((int)ReadUInt(addon, GilShopCountIndex), MaxShopItems);
            for (var i = 0; i < count; i++)
                ids.Add(ReadUInt(addon, GilShopItemIdIndex + i));
            return ids;
        }

        if (shop is CurrencyShop or ItemShop) {
            var agent = (AgentShop*)AgentModule.Instance()->GetAgentByInternalId(AgentId.Shop);
            if (agent == null || agent->ItemReceive == null || agent->ItemReceiveCount <= 0) return ids;
            foreach (var item in agent->ItemReceiveSpan)
                ids.Add(item.ItemId);
        }
        return ids;
    }

    /// <summary>Index of <paramref name="itemId"/> in the open shop (-1 when it is not sold there).</summary>
    public static int FindItemIndex(string shop, uint itemId) => GetItemIds(shop).IndexOf(itemId);

    /// <summary>Selects <paramref name="quantity"/> of the item at <paramref name="index"/> (opens the confirmation, if the shop has one).</summary>
    public static bool Buy(string shop, int index, int quantity) =>
        GameDialogManager.FireCallback(shop, 0, index, quantity, 0);

    /// <summary>
    /// Confirms the purchase dialog that is open: exchange dialog, or yes/no (ticking its confirmation box first when
    /// it has one). Returns whether something was clicked.
    /// </summary>
    public static bool TryConfirm() {
        foreach (var name in Dialogs) {
            var dialog = RaptureAtkUnitManager.Instance()->GetAddonByName(name);
            if (dialog == null || !dialog->IsVisible || !GameDialogManager.IsAddonReady(dialog)) continue;
            GameDialogManager.FireCallback(name, 0);
            dialog->Close(true);
            return true;
        }

        var yesno = (AddonSelectYesno*)RaptureAtkUnitManager.Instance()->GetAddonByName(SelectYesno);
        if (yesno == null || !yesno->AtkUnitBase.IsVisible || !GameDialogManager.IsAddonReady(&yesno->AtkUnitBase)) return false;
        if (TickConfirmCheckBox(yesno)) return true;
        return GameDialogManager.ClickYes();
    }

    /// <summary>Closes one level of the interaction (dialog, shop, menu, yes/no). Returns false when nothing was open.</summary>
    public static bool CloseOne() {
        var manager = RaptureAtkUnitManager.Instance();
        foreach (var name in Dialogs) {
            var dialog = manager->GetAddonByName(name);
            if (dialog != null && dialog->IsVisible) { dialog->Close(true); return true; }
        }
        if (GameDialogManager.IsAddonVisible(SelectYesno)) return GameDialogManager.FireCallback(SelectYesno, 1);
        if (GameDialogManager.IsAddonVisible(GilShop)) return GameDialogManager.FireCallback(GilShop, -1);
        foreach (var name in new[] { CurrencyShop, ItemShop }) {
            var shop = manager->GetAddonByName(name);
            if (shop != null && shop->IsVisible) { shop->Close(true); return true; }
        }
        foreach (var name in Menus)
            if (GameDialogManager.IsAddonVisible(name)) return GameDialogManager.FireCallback(name, -1);
        return false;
    }

    /// <summary>Text of entry <paramref name="index"/> of a SelectString / SelectIconString window.</summary>
    public static string ReadMenuEntry(AtkUnitBase* addon, string name, int index) {
        PopupMenu* menu = name switch {
            SelectString => &((AddonSelectString*)addon)->PopupMenu.PopupMenu,
            SelectIconString => &((AddonSelectIconString*)addon)->PopupMenu.PopupMenu,
            _ => null,
        };
        if (menu == null || index < 0 || index >= menu->EntryCount) return string.Empty;
        var ptr = menu->EntryNames[index].Value;
        return ptr == null ? string.Empty : new ReadOnlySeStringSpan(ptr).ExtractText().Trim();
    }

    /// <summary>
    /// Mouse over / out of a shop row (gil Shop: (6, row) / (7, row)): fired many times a second, left out of the log.
    /// </summary>
    public static bool IsHoverCallback(string name, uint count, AtkValue* values) =>
        name == GilShop && count > 0 && values[0].Type == AtkValueType.Int && values[0].Int is 6 or 7;

    /// <summary>Readable form of callback values, for the log.</summary>
    public static string FormatValues(uint count, AtkValue* values) {
        var parts = new string[count];
        for (var i = 0; i < count; i++) {
            var v = values[i];
            parts[i] = v.Type switch {
                AtkValueType.Int => v.Int.ToString(),
                AtkValueType.UInt => $"{v.UInt}u",
                AtkValueType.Bool => (v.Byte != 0).ToString(),
                AtkValueType.Float => v.Float.ToString("0.###"),
                AtkValueType.String or AtkValueType.ManagedString => $"\"{v.String}\"",
                _ => $"<{v.Type}>",
            };
        }
        return string.Join(", ", parts);
    }

    private static uint ReadUInt(AtkUnitBase* addon, int index) {
        if (index < 0 || index >= addon->AtkValuesCount) return 0;
        var value = addon->AtkValues[index];
        return value.Type switch {
            AtkValueType.UInt => value.UInt,
            AtkValueType.Int => (uint)Math.Max(0, value.Int),
            _ => 0,
        };
    }

    /// <summary>Ticks the "I understand" box some yes/no prompts have (big purchases); the Yes button stays disabled until then.</summary>
    private static bool TickConfirmCheckBox(AddonSelectYesno* addon) {
        var checkbox = addon->ConfirmCheckBox;
        if (checkbox == null || checkbox->AtkResNode == null || !checkbox->AtkResNode->IsVisible() || checkbox->IsChecked || !checkbox->IsEnabled)
            return false;
        var owner = checkbox->OwnerNode;
        if (owner == null || owner->AtkResNode.AtkEventManager.Event == null) return false;
        var evt = owner->AtkResNode.AtkEventManager.Event;
        var data = stackalloc AtkEventData[1];
        data[0] = default;
        addon->AtkUnitBase.ReceiveEvent(evt->State.EventType, (int)evt->Param, evt, data);
        checkbox->SetChecked(true);
        return true;
    }
}
