using System;

using MasterOfPuppets.Extensions.Dalamud;

namespace MasterOfPuppets.Ipc;

/// <summary>Applies the party messages: invites, leaving and leader requests.</summary>
internal sealed class PartyIpcHandler : IIpcHandler {
    private readonly IpcProvider _ipc;

    public PartyIpcHandler(IpcProvider ipc) {
        _ipc = ipc;
    }

    [IpcHandle(IpcMessageType.RequestInviteAllToParty)]
    private void HandleRequestInviteAllToParty(IpcMessage message) {
        var leaderCid = message.BroadcasterId;
        DalamudApi.Framework.RunOnFrameworkThread(() => _ipc.BroadcastTargetedCharacterData(IpcMessageType.InviteToParty, leaderCid));
    }

    [IpcHandle(IpcMessageType.InviteToParty)]
    private void HandleInviteToParty(IpcMessage message) {
        if (message.StringData?.Length >= 4 && ulong.TryParse(message.StringData[3], out var targetCid)) {
            if (targetCid != DalamudApi.PlayerState.ContentId) return;
        }

        var info = IpcProvider.ParseCharacterInfo(message);
        if (string.IsNullOrEmpty(info.CharacterName)) return;

        _ipc.PeerCharacterData[message.BroadcasterId] = info with { LastSeen = DateTime.UtcNow };
        DalamudApi.Framework.RunOnTick(() => PartyActions.InviteByName(info.CharacterName, (ushort)info.HomeWorldId));
    }

    [IpcHandle(IpcMessageType.DisbandParty)]
    private void HandleDisbandParty(IpcMessage message) {
        DalamudApi.Framework.RunOnTick(() => {
            if (DalamudApi.PartyList.IsInParty())
                Chat.SendMessage("/leave");
        });
    }

    [IpcHandle(IpcMessageType.RequestPartyLeader)]
    private void HandleRequestPartyLeader(IpcMessage message) {
        var requesterCid = message.DataStruct<ulong>();

        DalamudApi.Framework.RunOnFrameworkThread(() => {
            if (!DalamudApi.PartyList.IsPartyLeader()) return;

            var partyMember = DalamudApi.PartyList.GetPartyMemberFromCid(requesterCid);
            if (partyMember == null) return;

            PartyActions.Promote(partyMember.Name.ToString(), requesterCid);
            Coroutine.StartRunOnFramework(
                runFunction: () => { },
                timeoutMs: 500,
                callback: () => DalamudApi.Framework.RunOnTick(GameDialogManager.ClickYes));
        });
    }
}
