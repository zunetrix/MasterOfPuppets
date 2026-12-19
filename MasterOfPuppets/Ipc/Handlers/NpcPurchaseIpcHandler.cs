using System;

namespace MasterOfPuppets.Ipc;

/// <summary>Applies the shop mirror messages: replays a purchase, closes the shop.</summary>
[AutoConstruct]
internal sealed partial class NpcPurchaseIpcHandler : IIpcHandler {
    private readonly NpcPurchaseMirror _mirror;

    [IpcHandle(IpcMessageType.NpcPurchase)]
    private void HandleNpcPurchase(IpcMessage message) {
        NpcPurchasePayload payload;
        try {
            payload = message.Data.ProtoDeserialize<NpcPurchasePayload>();
        } catch (Exception e) {
            DalamudApi.PluginLog.Warning(e, "[ShopMirror] invalid payload");
            return;
        }
        _mirror.EnqueuePurchase(payload);
    }

    [IpcHandle(IpcMessageType.NpcShopClose)]
    private void HandleNpcShopClose(IpcMessage message) {
        _mirror.RequestClose();
    }
}
