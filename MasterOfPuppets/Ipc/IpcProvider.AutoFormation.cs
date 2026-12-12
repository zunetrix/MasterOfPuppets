namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    /// <summary>Sends an auto formation to every client, this one included (see <see cref="AutoFormationPayload"/>).</summary>
    public void ExecuteAutoFormation(AutoFormationPayload payload) {
        BroadCast(IpcMessage.Create(IpcMessageType.ExecuteAutoFormation, payload.ProtoSerialize()).Serialize(), includeSelf: true);
    }
}
