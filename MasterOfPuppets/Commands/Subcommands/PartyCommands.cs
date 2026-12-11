using MasterOfPuppets.Ipc;

namespace MasterOfPuppets;

/// <summary>/mop subcommands: Party and duty.</summary>
[AutoConstruct]
internal sealed partial class PartyCommands : ISubcommandGroup {
    private readonly Configuration _config;
    private readonly IpcProvider _ipcProvider;

    public void Register(SubcommandRegistry r) {
        r.Add("ridepillion", _ => {
            if (_config.PreferredMultiRiderMountId == 0) {
                DalamudApi.ShowNotification("No multi rider mount selected. Choose one in Settings > Multibox", Dalamud.Interface.ImGuiNotification.NotificationType.Warning, 5000);
                return;
            }
            _ipcProvider.ExecuteRidePillion();
        })
            .Alias("multimount")
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Party,
                TextCommand = "/mop ridepillion",
                SuggestionCommand = "/mop ridepillion",
                Example = """
                /mop ridepillion
                /mop multimount
                """,
                Notes = """
                * This command already broadcasts: do not use it with /mopbr
                Mounts the preferred multi rider mount on this client and makes the other clients ride pillion.
                The mount is chosen in the settings (Multi Rider Mount)
                """
            });

        r.Add("invite", ctx => {
            if (ctx.Count == 2) {
                InviteFullName(ctx[1]);
                return;
            }
            _ipcProvider.RequestInviteAllToParty();
        })
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Party,
                TextCommand = "/mop invite [\"Character Name@World\"]",
                SuggestionCommand = "/mop invite \"Character Name@World\"",
                Example = """
                /mop invite "Character Name@World"

                Invites all local characters:
                /mop invite
                """,
                Notes = """
                With a name: invites that character (Name@World) to your party.
                Without arguments: invites every character on your local clients to your party.
                """
            });

        r.Add("disband", _ => _ipcProvider.RequestDisbandParty())
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Party,
                TextCommand = "/mop disband",
                SuggestionCommand = "/mop disband",
                Example = """
                /mop disband
                """,
                Notes = """
                Every local client leaves its party (/leave).
                """
            });

        r.Add("getleader", _ => _ipcProvider.RequestPartyLeader())
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Party,
                TextCommand = "/mop getleader",
                SuggestionCommand = "/mop getleader",
                Example = """
                /mop getleader
                """,
                Notes = """
                Asks the current party leader (a local client) to promote this client to party leader.
                Does nothing if this client already leads the party.
                """
            });

        r.Add("abandonduty", _ => GameFunctions.AbandonDuty())
            .Alias("ad")
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Party,
                TextCommand = "/mop abandonduty",
                SuggestionCommand = "/mop abandonduty",
                Example = """
                /mop abandonduty
                /mop ad
                """,
                Notes = """
                Leaves the current duty instance (this client only).

                Broadcast:
                /mopbr /mop abandonduty
                """
            });
    }

    /// <summary>Invites "Name@World" (the world is the character's home world) on the next tick.</summary>
    private static void InviteFullName(string characterFullName) {
        var atIndex = characterFullName.IndexOf('@');
        if (atIndex <= 0 || atIndex == characterFullName.Length - 1) return;

        var name = characterFullName[..atIndex].Trim();
        var worldId = WorldHelper.GetWorldId(characterFullName[(atIndex + 1)..].Trim());
        if (name.Length == 0 || worldId is null) return;

        DalamudApi.Framework.RunOnTick(() => PartyActions.InviteByName(name, (ushort)worldId.Value));
    }
}
