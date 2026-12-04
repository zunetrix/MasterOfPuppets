using System.Linq;

using Dalamud.Plugin.Services;

namespace MasterOfPuppets;

/// <summary>
/// Answers party invite and teleport dialogs once per framework tick, when auto-accept is on
/// (globally and for the logged-in character).
/// </summary>
internal sealed class GameDialogAutoAcceptTicker : IFrameworkTickable {
    private readonly Configuration _config;

    public GameDialogAutoAcceptTicker(Configuration config) {
        _config = config;
    }

    public void Tick(IFramework framework) {
        if (!DalamudApi.ClientState.IsLoggedIn) return;
        if (!_config.AutoAcceptPartyInvite && !_config.AutoAcceptTeleport) return;

        var charConfig = _config.Characters.FirstOrDefault(c => c.Cid == DalamudApi.PlayerState.ContentId);
        GameDialogManager.AutoAcceptUpdate(
            _config.AutoAcceptPartyInvite && (charConfig?.AutoAcceptPartyInvite ?? true),
            _config.AutoAcceptTeleport && (charConfig?.AutoAcceptTeleport ?? true),
            _config.AutoAcceptPartyInviteOnlyFromCharacters,
            _config.Characters);
    }
}
