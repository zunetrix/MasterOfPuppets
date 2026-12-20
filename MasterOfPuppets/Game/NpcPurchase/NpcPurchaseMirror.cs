using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;

using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Inventory.InventoryEventArgTypes;
using Dalamud.Hooking;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Plugin.Services;

using FFXIVClientStructs.FFXIV.Component.GUI;

using MasterOfPuppets.Ipc;
using MasterOfPuppets.Movement;

using InventoryType = FFXIVClientStructs.FFXIV.Client.Game.InventoryType;
using ObjectKind = Dalamud.Game.ClientState.Objects.Enums.ObjectKind;

namespace MasterOfPuppets;

/// <summary>
/// Shop mirror: the purchases made at NPC shops on the client that has it on are made by every other client.
/// <para>
/// Sender (mirror on): records the NPC it talks to and the menu entries it picks (FireCallback hook on
/// SelectString / SelectIconString). While a shop window is open, items of that shop that enter the inventory are a
/// purchase: after a short quiet time they are sent as <see cref="NpcPurchasePayload"/> (item id + units received,
/// so gear bought one at a time and stacks of any size both come out right). Closing the shop sends
/// <see cref="IpcMessageType.NpcShopClose"/>.
/// </para>
/// <para>
/// Receivers (any client): queue the purchases and replay each one: open the same shop (target the nearest NPC
/// with the same id, walk up, interact, pick the menu entries by text, index as fallback), find the item by id in
/// its own list, buy it in batches (1 for items that do not stack), confirm, and check the units in the inventory.
/// The shop stays open for the next purchase until the sender closes its own.
/// </para>
/// </summary>
internal sealed unsafe class NpcPurchaseMirror : IFrameworkTickable, IDisposable {
    private const string Tag = "[ShopMirror]";

    /// <summary>Quiet time after the last inventory change before a purchase is sent (one purchase can change several slots).</summary>
    private const long PurchaseSettleMs = 700;
    /// <summary>Max distance of the vendor from a receiver.</summary>
    private const float SearchDistance = 30f;
    private const float InteractDistance = 3.5f;
    private const uint DismountGeneralActionId = 23;
    private const int MaxBatch = 99;
    private const long ActionRetryMs = 400;
    private const long InteractRetryMs = 1500;
    private const int MaxInteractAttempts = 4;
    private const long StepTimeoutMs = 6000;
    private const int FlowTimeoutMs = 60000;
    private const int CloseTimeoutMs = 4000;

    private readonly IpcProvider _ipc;
    private readonly MovementManager _movement;
    private readonly Hook<AtkUnitBase.Delegates.FireCallback> _fireCallbackHook;

    // sender
    private bool _enabled;
    private readonly List<NpcMenuStep> _path = [];
    private IGameObject _npc;
    private string _openShop;
    private readonly Dictionary<uint, int> _pending = [];
    private long _lastInventoryChangeMs;

    // receiver
    private readonly Queue<NpcPurchasePayload> _queue = new();
    private CancellationTokenSource _flowCts;
    private bool _flowRunning;
    private bool _closeRequested;
    /// <summary>Units of an item received while a replay runs (positive inventory changes only).</summary>
    private readonly Dictionary<uint, int> _received = [];

    public bool Enabled => _enabled;

    /// <summary>Raised after <see cref="Enabled"/> changes through <see cref="SetEnabled"/>.</summary>
    public event Action? EnabledChanged;

    public NpcPurchaseMirror(IpcProvider ipc, MovementManager movement) {
        _ipc = ipc;
        _movement = movement;
        _fireCallbackHook = DalamudApi.GameInteropProvider.HookFromAddress<AtkUnitBase.Delegates.FireCallback>(
            (nint)AtkUnitBase.MemberFunctionPointers.FireCallback, FireCallbackDetour);
        DalamudApi.GameInventory.InventoryChangedRaw += OnInventoryChanged;
    }

    public void Dispose() {
        DalamudApi.GameInventory.InventoryChangedRaw -= OnInventoryChanged;
        _fireCallbackHook.Dispose();
        _flowCts?.Cancel();
    }

    // sender

    public void SetEnabled(bool enabled) {
        if (_enabled == enabled) return;
        _enabled = enabled;
        ResetSession();
        if (enabled) _fireCallbackHook.Enable();
        else _fireCallbackHook.Disable();
        DalamudApi.PluginLog.Info($"{Tag} {(enabled ? "on" : "off")}");
        if (enabled) DalamudApi.ChatGui.Print("", "MOP: Shop Mirror ON", Style.Colors.SeGreen);
        else DalamudApi.ChatGui.Print("", "MOP: Shop Mirror OFF", Style.Colors.SeRed);
        EnabledChanged?.Invoke();
    }

    public void Toggle() => SetEnabled(!_enabled);

    private bool Capturing => _enabled && !_flowRunning;

    private bool FireCallbackDetour(AtkUnitBase* addon, uint valueCount, AtkValue* values, bool close) {
        try {
            if (Capturing && addon != null) OnCallback(addon, valueCount, values);
        } catch (Exception ex) {
            DalamudApi.PluginLog.Error(ex, $"{Tag} callback capture");
        }
        return _fireCallbackHook.Original(addon, valueCount, values, close);
    }

    private void OnCallback(AtkUnitBase* addon, uint valueCount, AtkValue* values) {
        var name = addon->NameString;
        if (!NpcShopUi.Watched.Contains(name)) return;
        if (!NpcShopUi.IsHoverCallback(name, valueCount, values))
            DalamudApi.PluginLog.Debug($"{Tag} callback {name}: {NpcShopUi.FormatValues(valueCount, values)}");

        if (name is not (NpcShopUi.SelectString or NpcShopUi.SelectIconString)) return;
        if (_openShop != null || valueCount == 0 || values[0].Type != AtkValueType.Int) return;
        var index = values[0].Int;
        if (index < 0) return; // cancel
        _npc ??= FindInteractedNpc();
        var step = new NpcMenuStep { Addon = name, Index = index, Text = NpcShopUi.ReadMenuEntry(addon, name, index) };
        _path.Add(step);
        DalamudApi.PluginLog.Debug($"{Tag} menu step {step} (npc {_npc?.Name.TextValue ?? "?"})");
    }

    private void OnInventoryChanged(IReadOnlyCollection<InventoryEventArgs> events) {
        var collect = Capturing && _openShop != null;
        if (!collect && !_flowRunning) return;
        // read now: the shop is open while its purchase lands
        var shopItems = collect ? NpcShopUi.GetItemIds(_openShop) : null;

        foreach (var e in events) {
            if (!IsPlayerContainer((int)e.Item.ContainerType)) continue;
            switch (e) {
                case InventoryItemAddedArgs added:
                    Record(added.Item.BaseItemId, added.Item.Quantity);
                    break;
                case InventoryItemRemovedArgs removed:
                    Record(removed.Item.BaseItemId, -removed.Item.Quantity);
                    break;
                case InventoryItemChangedArgs changed:
                    if (changed.OldItemState.BaseItemId == changed.Item.BaseItemId) {
                        Record(changed.Item.BaseItemId, changed.Item.Quantity - changed.OldItemState.Quantity);
                    } else {
                        Record(changed.OldItemState.BaseItemId, -changed.OldItemState.Quantity);
                        Record(changed.Item.BaseItemId, changed.Item.Quantity);
                    }
                    break;
            }
        }

        void Record(uint itemId, int delta) {
            if (itemId == 0 || delta == 0) return;
            if (_flowRunning) {
                if (delta > 0) _received[itemId] = _received.GetValueOrDefault(itemId) + delta;
                return;
            }
            if (!collect || !shopItems.Contains(itemId)) return;
            _pending[itemId] = _pending.GetValueOrDefault(itemId) + delta;
            _lastInventoryChangeMs = Environment.TickCount64;
        }
    }

    /// <summary>Main inventory, crystals, currency and armoury chest (where purchases can land).</summary>
    private static bool IsPlayerContainer(int type) =>
        (InventoryType)type is >= InventoryType.Inventory1 and <= InventoryType.Inventory4
            or InventoryType.Crystals or InventoryType.Currency
        || type is >= (int)InventoryType.ArmoryOffHand and <= (int)InventoryType.ArmoryMainHand;

    public void Tick(IFramework framework) {
        if (!Capturing) return;

        // visible, not ready: a shop is briefly not ready while it refreshes after a purchase
        var shop = NpcShopUi.GetVisibleShop();
        if (shop != null && _openShop != shop) {
            _openShop = shop;
            _npc ??= FindInteractedNpc();
            DalamudApi.PluginLog.Info($"{Tag} {shop} opened at {_npc?.Name.TextValue ?? "unknown NPC"} ({_npc?.BaseId ?? 0}), " +
                $"menu: [{string.Join(" > ", _path)}]");
        }

        var now = Environment.TickCount64;
        if (_pending.Count > 0 && (now - _lastInventoryChangeMs > PurchaseSettleMs || shop == null))
            FlushPurchases();

        if (shop == null && _openShop != null) {
            DalamudApi.PluginLog.Debug($"{Tag} {_openShop} closed");
            _ipc.BroadcastNpcShopClose();
            _openShop = null;
            _path.Clear(); // the NPC menu opens again at its first level
        }

        if (_openShop == null && !DalamudApi.Condition[ConditionFlag.OccupiedInEvent] && !NpcShopUi.AnyInteractionWindowVisible())
            ResetSession();
    }

    private void FlushPurchases() {
        foreach (var (itemId, quantity) in _pending) {
            if (quantity <= 0) continue;
            if (_npc == null) {
                DalamudApi.PluginLog.Warning($"{Tag} bought {quantity}x {itemId} but the NPC is unknown: not sent");
                continue;
            }
            var payload = new NpcPurchasePayload {
                TerritoryId = DalamudApi.ClientState.TerritoryType,
                NpcBaseId = _npc.BaseId,
                NpcName = _npc.Name.TextValue,
                NpcX = _npc.Position.X,
                NpcY = _npc.Position.Y,
                NpcZ = _npc.Position.Z,
                ShopAddon = _openShop ?? string.Empty,
                ItemId = itemId,
                Quantity = quantity,
                Menu = [.. _path],
            };
            DalamudApi.PluginLog.Info($"{Tag} sending purchase {quantity}x {ItemName(itemId)} ({itemId}) in {payload.ShopAddon} " +
                $"at {payload.NpcName} ({payload.NpcBaseId}), menu: [{string.Join(" > ", payload.Menu)}]");
            _ipc.BroadcastNpcPurchase(payload);
        }
        _pending.Clear();
    }

    private void ResetSession() {
        if (_path.Count == 0 && _npc == null && _openShop == null && _pending.Count == 0) return;
        _path.Clear();
        _npc = null;
        _openShop = null;
        _pending.Clear();
    }

    /// <summary>The NPC being talked to: the target when it is an event NPC, otherwise the nearest one within a few yalms.</summary>
    private static IGameObject FindInteractedNpc() {
        if (DalamudApi.TargetManager.Target is { ObjectKind: ObjectKind.EventNpc } target) return target;
        var player = DalamudApi.ObjectTable.LocalPlayer;
        if (player == null) return null;
        return DalamudApi.ObjectTable
            .Where(o => o != null && o.ObjectKind == ObjectKind.EventNpc && o.IsTargetable)
            .Select(o => (Obj: o, Dist: Vector3.Distance(o.Position, player.Position)))
            .Where(x => x.Dist <= 8f)
            .OrderBy(x => x.Dist)
            .Select(x => x.Obj)
            .FirstOrDefault();
    }

    // receiver

    /// <summary>Queues a purchase made by the sender; runs it now if nothing else is running.</summary>
    public void EnqueuePurchase(NpcPurchasePayload payload) {
        DalamudApi.Framework.RunOnFrameworkThread(() => {
            if (!DalamudApi.PlayerState.IsLoaded) return;
            if (payload.TerritoryId != DalamudApi.ClientState.TerritoryType) {
                DalamudApi.PluginLog.Info($"{Tag} purchase of {payload.ItemId} ignored: other zone");
                return;
            }
            if (payload.ItemId == 0 || payload.Quantity <= 0 || payload.NpcBaseId == 0) return;
            _queue.Enqueue(payload);
            if (!_flowRunning) RunNext();
        });
    }

    /// <summary>The sender closed its shop: close ours once the queued purchases are done.</summary>
    public void RequestClose() {
        DalamudApi.Framework.RunOnFrameworkThread(() => {
            if (_flowRunning || _queue.Count > 0) _closeRequested = true;
            else CloseInteraction();
        });
    }

    private void RunNext() {
        if (_queue.Count > 0) {
            RunPurchase(_queue.Dequeue());
            return;
        }
        if (_closeRequested) {
            _closeRequested = false;
            CloseInteraction();
        }
    }

    private enum Phase { Start, Close, Dismount, Target, Approach, Interact, Menu, Buy, Confirm }

    private void RunPurchase(NpcPurchasePayload p) {
        _flowCts?.Cancel();
        var cts = _flowCts = new CancellationTokenSource();
        _flowRunning = true;
        _received.Clear();

        var itemName = ItemName(p.ItemId);
        var stackSize = DalamudApi.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Item>().GetRowOrDefault(p.ItemId)?.StackSize ?? 1;
        var maxBatch = (int)Math.Clamp(stackSize, 1, MaxBatch);
        DalamudApi.PluginLog.Info($"{Tag} replaying {p.Quantity}x {itemName} ({p.ItemId}, stack {stackSize}) in {p.ShopAddon} " +
            $"at {p.NpcName} ({p.NpcBaseId}), menu: [{string.Join(" > ", p.Menu)}]");

        var phase = Phase.Start;
        var phaseStartMs = Environment.TickCount64;
        long lastActionMs = 0;
        var interactAttempts = 0;
        var menuStep = 0;
        var moveIssued = false;
        var bought = 0;
        var batch = 0;
        var batchTarget = 0;
        var done = false;
        IGameObject npc = null;

        void SetPhase(Phase next) {
            phase = next;
            phaseStartMs = Environment.TickCount64;
            lastActionMs = 0;
        }

        Coroutine.StartRunOnFramework(
            runFunction: () => {
                var player = DalamudApi.ObjectTable.LocalPlayer;
                if (player == null || DalamudApi.Condition[ConditionFlag.BetweenAreas]) return;
                var now = Environment.TickCount64;
                var canAct = now - lastActionMs > ActionRetryMs;
                var shop = NpcShopUi.GetOpenShop();

                switch (phase) {
                    case Phase.Start:
                        // shop already open (previous purchase): buy right away
                        if (shop != null && NpcShopUi.FindItemIndex(shop, p.ItemId) >= 0) { SetPhase(Phase.Buy); break; }
                        SetPhase(NpcShopUi.AnyInteractionWindowVisible() || DalamudApi.Condition[ConditionFlag.OccupiedInEvent] ? Phase.Close : Phase.Dismount);
                        break;

                    case Phase.Close:
                        if (!NpcShopUi.AnyInteractionWindowVisible() && !DalamudApi.Condition[ConditionFlag.OccupiedInEvent]) { SetPhase(Phase.Dismount); break; }
                        if (now - phaseStartMs > StepTimeoutMs) { Fail("could not close the open NPC window"); break; }
                        if (!canAct) break;
                        lastActionMs = now;
                        NpcShopUi.CloseOne();
                        break;

                    case Phase.Dismount:
                        if (!DalamudApi.Condition[ConditionFlag.Mounted]) { SetPhase(Phase.Target); break; }
                        if (now - lastActionMs > 1000) {
                            lastActionMs = now;
                            GameActionManager.UseGeneralAction(DismountGeneralActionId);
                        }
                        break;

                    case Phase.Target:
                        npc ??= FindVendor(p, player.Position);
                        if (npc == null) { Fail($"{p.NpcName} not found within {SearchDistance}y"); break; }
                        if (DalamudApi.TargetManager.Target?.GameObjectId == npc.GameObjectId) { SetPhase(Phase.Approach); break; }
                        DalamudApi.TargetManager.Target = npc;
                        break;

                    case Phase.Approach:
                        if (!npc.IsValid()) { Fail("NPC no longer valid"); break; }
                        if (Distance2D(player.Position, npc.Position) <= InteractDistance) {
                            if (moveIssued) _movement.StopMove();
                            SetPhase(Phase.Interact);
                            break;
                        }
                        if (!moveIssued) {
                            moveIssued = true;
                            _movement.MoveToTarget();
                        }
                        break;

                    case Phase.Interact:
                        if (shop != null || NpcShopUi.GetOpenMenu() != null) { SetPhase(Phase.Menu); break; }
                        if (now - lastActionMs <= InteractRetryMs) break;
                        if (interactAttempts++ >= MaxInteractAttempts) { Fail("NPC did not answer"); break; }
                        lastActionMs = now;
                        npc.Interact();
                        break;

                    case Phase.Menu:
                        if (shop != null) {
                            if (shop != p.ShopAddon) DalamudApi.PluginLog.Warning($"{Tag} opened {shop}, sender used {p.ShopAddon}");
                            SetPhase(Phase.Buy);
                            break;
                        }
                        if (now - phaseStartMs > StepTimeoutMs) { Fail(menuStep < p.Menu.Count ? $"menu entry \"{p.Menu[menuStep].Text}\" not found" : "shop did not open"); break; }
                        if (menuStep >= p.Menu.Count || !canAct) break;
                        var menu = NpcShopUi.GetOpenMenu();
                        if (menu == null) break;
                        var step = p.Menu[menuStep];
                        // the index only means something in the same kind of menu
                        var fallback = menu == step.Addon ? step.Index : -1;
                        var picked = menu == NpcShopUi.SelectIconString
                            ? GameDialogManager.SelectIconStringByTextOrIndex(step.Text, fallback)
                            : GameDialogManager.SelectStringByTextOrIndex(step.Text, fallback, menu);
                        lastActionMs = now;
                        if (picked) {
                            DalamudApi.PluginLog.Debug($"{Tag} picked {step}");
                            menuStep++;
                            phaseStartMs = now;
                        }
                        break;

                    case Phase.Buy:
                        if (shop == null) {
                            if (now - phaseStartMs > StepTimeoutMs) Fail("shop closed");
                            break;
                        }
                        if (!canAct) break;
                        var index = NpcShopUi.FindItemIndex(shop, p.ItemId);
                        if (index < 0) { Fail($"{itemName} is not sold here"); break; }
                        batch = Math.Min(maxBatch, p.Quantity - bought);
                        batchTarget = _received.GetValueOrDefault(p.ItemId) + batch;
                        lastActionMs = now;
                        if (!NpcShopUi.Buy(shop, index, batch)) break;
                        DalamudApi.PluginLog.Debug($"{Tag} buy {shop}[{index}] x{batch}");
                        SetPhase(Phase.Confirm);
                        lastActionMs = now;
                        break;

                    case Phase.Confirm:
                        if (_received.GetValueOrDefault(p.ItemId) >= batchTarget) {
                            bought += batch;
                            if (bought >= p.Quantity) { done = true; break; }
                            SetPhase(Phase.Buy);
                            break;
                        }
                        if (now - phaseStartMs > StepTimeoutMs) {
                            Fail($"bought {bought}/{p.Quantity}: purchase not completed (gil/currency, inventory space, unique item?)");
                            break;
                        }
                        if (!canAct) break;
                        if (NpcShopUi.TryConfirm()) lastActionMs = now;
                        break;
                }
            },
            stopWhen: () => done || cts.IsCancellationRequested,
            callback: () => {
                if (moveIssued && !done) _movement.StopMove();
                if (done) DalamudApi.PluginLog.Info($"{Tag} bought {bought}x {itemName}");
                else if (!cts.IsCancellationRequested) {
                    DalamudApi.PluginLog.Warning($"{Tag} timeout in phase {phase} ({bought}/{p.Quantity} {itemName})");
                    DalamudApi.ShowNotification($"Shop mirror: {itemName} timed out ({phase})", NotificationType.Warning);
                }
                if (_flowCts != cts) return; // replaced or disposed
                _flowCts = null;
                _flowRunning = false;
                RunNext();
            },
            timeoutMs: FlowTimeoutMs);

        void Fail(string reason) {
            DalamudApi.PluginLog.Warning($"{Tag} {itemName}: {reason}");
            DalamudApi.ShowNotification($"Shop mirror: {itemName}: {reason}", NotificationType.Warning);
            cts.Cancel();
            // Coroutine's callback runs on the next frame and continues with the queue
        }
    }

    /// <summary>Closes the shop and the NPC menus, one level per try.</summary>
    private void CloseInteraction() {
        if (!NpcShopUi.AnyInteractionWindowVisible()) return;
        DalamudApi.PluginLog.Debug($"{Tag} closing the shop");
        long lastMs = 0;
        Coroutine.StartRunOnFramework(
            runFunction: () => {
                var now = Environment.TickCount64;
                if (now - lastMs < ActionRetryMs) return;
                lastMs = now;
                NpcShopUi.CloseOne();
            },
            stopWhen: () => _flowRunning || !NpcShopUi.AnyInteractionWindowVisible(),
            timeoutMs: CloseTimeoutMs);
    }

    /// <summary>Nearest targetable event NPC with the sender's id within <see cref="SearchDistance"/>.</summary>
    private static IGameObject FindVendor(NpcPurchasePayload p, Vector3 playerPosition) =>
        DalamudApi.ObjectTable
            .Where(o => o != null && o.ObjectKind == ObjectKind.EventNpc && o.BaseId == p.NpcBaseId && o.IsTargetable)
            .Select(o => (Obj: o, Dist: Vector3.Distance(o.Position, playerPosition)))
            .Where(x => x.Dist <= SearchDistance)
            .OrderBy(x => x.Dist)
            .Select(x => x.Obj)
            .FirstOrDefault();

    private static float Distance2D(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z));

    private static string ItemName(uint itemId) =>
        DalamudApi.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Item>().GetRowOrDefault(itemId)?.Name.ExtractText() ?? itemId.ToString();
}
