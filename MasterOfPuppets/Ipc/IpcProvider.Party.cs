using MasterOfPuppets.Extensions.Dalamud;

namespace MasterOfPuppets.Ipc;

internal partial class IpcProvider {
    /// <summary>
    /// Broadcasts a request asking all peers to send their character info,
    /// then invites each respondent to the party (master-initiated).
    /// </summary>
    public void RequestInviteAllToParty() {
        BroadCast(IpcMessage.Create(IpcMessageType.RequestInviteAllToParty).Serialize(), includeSelf: false);
    }

    /// <summary>
    /// Sends our character info to all peers so they can invite us to their party
    /// </summary>
    public void RequestInviteMe() {
        DalamudApi.Framework.RunOnFrameworkThread(() => BroadcastCharacterData(IpcMessageType.InviteToParty));
    }

    // Party management
    // /partycmd breakup
    // /partycmd join

    /// <summary>Broadcasts a request to all peers to leave their current party.</summary>
    public void RequestDisbandParty() {
        BroadCast(IpcMessage.Create(IpcMessageType.DisbandParty).Serialize(), includeSelf: true);
    }

    /// <summary>Requests the current party leader to promote us to leader.</summary>
    public void RequestPartyLeader() {
        if (DalamudApi.PartyList.IsPartyLeader() || !DalamudApi.PlayerState.IsLoaded) return;
        BroadCast(IpcMessage.Create(IpcMessageType.RequestPartyLeader, DalamudApi.PlayerState.ContentId).Serialize(), includeSelf: false);
    }
}
