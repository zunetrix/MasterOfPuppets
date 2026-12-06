using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;

using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.ImGuiNotification;

using FFXIVClientStructs.FFXIV.Client.Game;

using Lumina.Excel.Sheets;

using MasterOfPuppets.Movement;

using ObjectKind = Dalamud.Game.ClientState.Objects.Enums.ObjectKind;

namespace MasterOfPuppets;

/// <summary>
/// Gear repair at a mender NPC (no self repair with dark matter).
/// Flow: find the nearest mender (or the current target) → dismount → target + walk into range → interact (retried) →
/// pick the repair entry of the NPC menu (SelectIconString, when the NPC has one) → Repair All → confirm → close.
/// A mender is any event NPC whose ENpcBase lists the repair CustomTalk handler.
/// </summary>
[AutoConstruct]
internal sealed partial class GameRepairManager : IDisposable
{
    private readonly MovementManager _movementManager;

    /// <summary>CustomTalk row of the menders repair option (event handler id in ENpcBase.ENpcData).</summary>
    private const uint RepairHandlerId = 720915;

    private const uint DismountGeneralActionId = 23;

    /// <summary>Max distance a mender is searched for when the command runs.</summary>
    private const float SearchDistance = 10f;

    /// <summary>Distance the player walks to before interacting.</summary>
    private const float InteractDistance = 3.5f;

    /// <summary>Full condition of an equipped item (100.00%).</summary>
    private const ushort FullCondition = 30000;

    private const long InteractRetryMs = 1500;
    private const int MaxInteractAttempts = 4;
    private const long ClickRetryMs = 500;
    private const long RepairWaitMs = 3000;
    private const int FlowTimeoutMs = 25000;

    // ENpcBase row → index of the repair handler in ENpcData (-1 = not a mender)
    private static readonly Dictionary<uint, int> RepairHandlerIndexes = [];

    private CancellationTokenSource? _flowCts;

    /// <summary>Menu text of the repair option in the client language.</summary>
    private static string? RepairMenuText =>
        DalamudApi.DataManager.GetExcelSheet<CustomTalk>().GetRowOrDefault(RepairHandlerId)?.MainOption.ExtractText();

    // sensors

    /// <summary>Whether any equipped item is below 100% condition.</summary>
    public static unsafe bool NeedsRepair()
    {
        var container = InventoryManager.Instance()->GetInventoryContainer(FFXIVClientStructs.FFXIV.Client.Game.InventoryType.EquippedItems);
        if (container == null) return false;
        for (var i = 0; i < container->Size; i++)
        {
            var item = container->GetInventorySlot(i);
            if (item != null && item->ItemId != 0 && item->Condition < FullCondition) return true;
        }
        return false;
    }

    public static bool IsMender(IGameObject obj) =>
        obj.ObjectKind == ObjectKind.EventNpc && GetRepairHandlerIndex(obj.BaseId) >= 0;

    /// <summary>Current target when it is a mender in range, otherwise the nearest mender within <paramref name="maxDistance"/>.</summary>
    public static IGameObject? FindNearestMender(float maxDistance, out float distance)
    {
        distance = float.MaxValue;
        var player = DalamudApi.ObjectTable.LocalPlayer;
        if (player == null) return null;

        if (DalamudApi.TargetManager.Target is { IsTargetable: true } target && IsMender(target))
        {
            var targetDistance = Distance2D(player.Position, target.Position);
            if (targetDistance <= maxDistance)
            {
                distance = targetDistance;
                return target;
            }
        }

        IGameObject? nearest = null;
        foreach (var obj in DalamudApi.ObjectTable)
        {
            if (obj == null || obj.ObjectKind != ObjectKind.EventNpc || !obj.IsTargetable) continue;
            var dist = Distance2D(player.Position, obj.Position);
            if (dist > maxDistance || dist >= distance || !IsMender(obj)) continue;
            nearest = obj;
            distance = dist;
        }
        return nearest;
    }

    /// <summary>
    /// Index of the repair handler in the NPC's ENpcBase.ENpcData (-1 when the NPC is not a mender).
    /// ENpcData lists the NPC's event handlers in menu order, so this index is also the position of the repair
    /// option in the NPC's SelectIconString menu. Used as fallback when the option text does not match: handlers the
    /// game hides (e.g. quest-locked ones) shift the menu, so the text match comes first.
    /// </summary>
    private static int GetRepairHandlerIndex(uint baseId)
    {
        if (RepairHandlerIndexes.TryGetValue(baseId, out var cached)) return cached;

        var index = -1;
        var row = DalamudApi.DataManager.GetExcelSheet<ENpcBase>().GetRowOrDefault(baseId);
        if (row != null)
        {
            var i = 0;
            foreach (var handler in row.Value.ENpcData)
            {
                if (handler.RowId == RepairHandlerId)
                {
                    index = i;
                    break;
                }
                i++;
            }
        }
        return RepairHandlerIndexes[baseId] = index;
    }

    private static float Distance2D(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z));

    // flow
    private enum Phase { Dismount, Approach, Target, Interact, Menu, RepairAll, Confirm, Wait }

    /// <summary>Repairs all equipped gear at the nearest mender (walks to it when it is within a few yalms).</summary>
    public void RepairAtNearestMender()
    {
        DalamudApi.Framework.RunOnFrameworkThread(() =>
        {
            _flowCts?.Cancel();
            var cts = _flowCts = new CancellationTokenSource();
            const string tag = "[Repair]";

            if (!NeedsRepair())
            {
                DalamudApi.ShowNotification("Nothing to repair", NotificationType.Info);
                return;
            }

            var npc = FindNearestMender(SearchDistance, out _);
            if (npc == null)
            {
                DalamudApi.PluginLog.Warning($"{tag} no mender within {SearchDistance}y");
                DalamudApi.ShowNotification("No repair NPC nearby", NotificationType.Warning);
                return;
            }

            var menuText = RepairMenuText;
            var menuIndex = GetRepairHandlerIndex(npc.BaseId);
            var phase = Phase.Dismount;
            var phaseStartMs = Environment.TickCount64;
            long lastActionMs = 0;
            var interactAttempts = 0;
            var moveIssued = false;
            var done = false;

            void SetPhase(Phase next)
            {
                phase = next;
                phaseStartMs = Environment.TickCount64;
                lastActionMs = 0;
            }

            Coroutine.StartRunOnFramework(
                runFunction: () =>
                {
                    var player = DalamudApi.ObjectTable.LocalPlayer;
                    if (player == null || DalamudApi.Condition[ConditionFlag.BetweenAreas]) return;
                    var now = Environment.TickCount64;
                    var canAct = now - lastActionMs > ClickRetryMs;

                    switch (phase)
                    {
                        case Phase.Dismount:
                            if (!DalamudApi.Condition[ConditionFlag.Mounted]) { SetPhase(Phase.Target); break; }
                            if (now - lastActionMs > 1000)
                            {
                                lastActionMs = now;
                                GameActionManager.UseGeneralAction(DismountGeneralActionId);
                            }
                            break;

                        case Phase.Target:
                            if (!npc.IsValid()) { Fail("NPC no longer valid"); break; }
                            if (DalamudApi.TargetManager.Target?.GameObjectId == npc.GameObjectId) { SetPhase(Phase.Approach); break; }
                            DalamudApi.TargetManager.Target = npc;
                            break;

                        case Phase.Approach:
                            if (!npc.IsValid()) { Fail("NPC no longer valid"); break; }
                            if (Distance2D(player.Position, npc.Position) <= InteractDistance)
                            {
                                if (moveIssued) _movementManager.StopMove();
                                SetPhase(Phase.Interact);
                                break;
                            }
                            if (!moveIssued)
                            {
                                moveIssued = true;
                                _movementManager.MoveToTarget();
                            }
                            break;

                        case Phase.Interact:
                            if (GameDialogManager.IsAddonReady(GameDialogManager.AddonName.Repair)) { SetPhase(Phase.RepairAll); break; }
                            if (GameDialogManager.IsAddonReady(GameDialogManager.AddonName.SelectIconString)) { SetPhase(Phase.Menu); break; }
                            if (now - lastActionMs <= InteractRetryMs) break;
                            if (interactAttempts++ >= MaxInteractAttempts) { Fail("NPC menu did not open"); break; }
                            lastActionMs = now;
                            npc.Interact();
                            break;

                        case Phase.Menu:
                            if (GameDialogManager.IsAddonReady(GameDialogManager.AddonName.Repair)) { SetPhase(Phase.RepairAll); break; }
                            if (!canAct || !GameDialogManager.IsAddonReady(GameDialogManager.AddonName.SelectIconString)) break;
                            lastActionMs = now;
                            if (!GameDialogManager.SelectIconStringByTextOrIndex(menuText, menuIndex))
                                Fail($"repair option not found in the NPC menu (\"{menuText}\", index {menuIndex})");
                            break;

                        case Phase.RepairAll:
                            if (GameDialogManager.IsAddonReady(GameDialogManager.AddonName.SelectYesno)) { SetPhase(Phase.Confirm); break; }
                            if (!NeedsRepair()) { Finish(); break; }
                            if (!canAct || !GameDialogManager.IsAddonReady(GameDialogManager.AddonName.Repair)) break;
                            lastActionMs = now;
                            GameDialogManager.ClickRepairAll(); // no-op while the button is disabled (not enough gil...)
                            break;

                        case Phase.Confirm:
                            if (!GameDialogManager.IsAddonReady(GameDialogManager.AddonName.SelectYesno))
                            {
                                // closed: by our click (wait for the repair) or by someone else (click Repair All again)
                                SetPhase(lastActionMs > 0 ? Phase.Wait : Phase.RepairAll);
                                break;
                            }
                            if (!canAct) break;
                            lastActionMs = now;
                            GameDialogManager.ClickYes();
                            break;

                        case Phase.Wait:
                            if (!NeedsRepair() || now - phaseStartMs > RepairWaitMs) Finish();
                            break;
                    }
                },
                stopWhen: () => done || cts.IsCancellationRequested,
                callback: () =>
                {
                    if (_flowCts == cts) _flowCts = null;
                    if (done) return;
                    if (moveIssued) _movementManager.StopMove();
                    if (cts.IsCancellationRequested) return;
                    DalamudApi.PluginLog.Warning($"{tag} timeout in phase {phase}");
                    DalamudApi.ShowNotification($"Repair timed out ({phase})", NotificationType.Warning);
                },
                timeoutMs: FlowTimeoutMs);

            void Finish()
            {
                GameDialogManager.CloseRepair();
                if (DalamudApi.TargetManager.Target?.GameObjectId == npc.GameObjectId)
                    DalamudApi.TargetManager.Target = null;
                if (NeedsRepair()) DalamudApi.PluginLog.Warning($"{tag} finished but some gear is still damaged");
                done = true;
            }

            void Fail(string reason)
            {
                DalamudApi.PluginLog.Warning($"{tag} {reason}");
                DalamudApi.ShowNotification($"Repair failed: {reason}", NotificationType.Warning);
                cts.Cancel();
            }
        });
    }

    /// <summary>Cancels the running flow, so it does not outlive the plugin.</summary>
    public void Dispose()
    {
        _flowCts?.Cancel();
    }
}
