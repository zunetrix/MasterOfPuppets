namespace MasterOfPuppets;

/// <summary>/mop subcommands: Party and duty.</summary>
internal static class PartyCommands {
    public static void Register(SubcommandRegistry r, Plugin plugin) {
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
