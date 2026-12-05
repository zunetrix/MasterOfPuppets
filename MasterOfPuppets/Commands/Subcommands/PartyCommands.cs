namespace MasterOfPuppets;

/// <summary>/mop subcommands: Party and duty.</summary>
internal sealed class PartyCommands : ISubcommandGroup {
    private readonly Plugin _plugin;

    public PartyCommands(Plugin plugin) {
        _plugin = plugin;
    }

    public void Register(SubcommandRegistry r) => Register(r, _plugin);

    private static void Register(SubcommandRegistry r, Plugin plugin) {
        r.Add("ridepillion", _ => {
            if (plugin.Config.PreferredMultiRiderMountId == 0) {
                DalamudApi.ShowNotification("No multi rider mount selected. Choose one in Settings > Multibox", Dalamud.Interface.ImGuiNotification.NotificationType.Warning, 5000);
                return;
            }
            plugin.IpcProvider.ExecuteRidePillion();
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
                // character full name: name@world
                PartyManager.Invite(ctx[1]);
                return;
            }
            plugin.IpcProvider.RequestInviteAllToParty();
        })
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Party,
                TextCommand = "/mop invite",
                SuggestionCommand = "/mop invite \"Character Name@World\"",
                Example = """
                /mop invite "Character Name@World"

                Invites all local characters:
                /mop invite
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Invites a character by Name@World to your party
                """
            });

        r.Add("disband", _ => plugin.IpcProvider.RequestDisbandParty())
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Party,
                TextCommand = "/mop disband",
                SuggestionCommand = "/mop disband",
                Example = """
                /mop disband
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Disbands the current party.
                """
            });

        r.Add("getleader", _ => plugin.IpcProvider.RequestPartyLeader())
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Party,
                TextCommand = "/mop getleader",
                SuggestionCommand = "/mop getleader",
                Example = """
                /mop getleader
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Promotes the main client to party leader.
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
                * This is a plugin command (works only on local clients)
                Leave the current duty instance.
                """
            });
    }
}
