namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    /// <summary>Asks the other clients to make the same purchase (see <see cref="NpcPurchasePayload"/>).</summary>
    public void BroadcastNpcPurchase(NpcPurchasePayload payload) {
        BroadCast(IpcMessage.Create(IpcMessageType.NpcPurchase, payload.ProtoSerialize()).Serialize(), includeSelf: false);
    }

    /// <summary>Asks the other clients to close the shop the mirrored purchases were made in.</summary>
    public void BroadcastNpcShopClose() {
        BroadCast(IpcMessage.Create(IpcMessageType.NpcShopClose).Serialize(), includeSelf: false);
    }
}
