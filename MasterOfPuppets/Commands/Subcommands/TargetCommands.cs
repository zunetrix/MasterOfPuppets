namespace MasterOfPuppets;

/// <summary>/mop subcommands: Targeting and interaction.</summary>
internal sealed class TargetCommands : ISubcommandGroup {
    private readonly Plugin _plugin;

    public TargetCommands(Plugin plugin) {
        _plugin = plugin;
    }

    public void Register(SubcommandRegistry r) => Register(r, _plugin);

    private static void Register(SubcommandRegistry r, Plugin plugin) {
        r.Add("target", ctx => GameTargetManager.TargetObject(ctx[1]))
            .Requires(1)
            .WithUsage("/mop target \"Name\"")
            .Doc(MopActionSubCategory.Target, "Targets the nearest object with that name.");

        r.Add("targetmytarget", _ => plugin.IpcProvider.ExecuteTargetMyTarget())
            .Alias("tmt")
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Target,
                TextCommand = "/mop targetmytarget",
                SuggestionCommand = "/mop targetmytarget",
                Example = """
                /mop targetmytarget

                Alias:
                /mop tmt
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                All local clients will target whatever your main client is currently targeting.
                Useful for syncing targets during event quests
                """
            });

        r.Add("interactwithmytarget", _ => plugin.IpcProvider.ExecuteInteractWithMyTarget())
            .Alias("iwmt")
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Target,
                TextCommand = "/mop interactwithmytarget",
                SuggestionCommand = "/mop interactwithmytarget",
                Example = """
                /mop interactwithmytarget

                Alias:
                /mop iwmt
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                All local clients interact with the main client's current target.
                Useful to complete event quests where all characters must interact with the same object
                """
            });

        r.Add("interactwithtarget", _ => plugin.IpcProvider.ExecuteInteractWithTarget())
            .Alias("iwt")
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Target,
                TextCommand = "/mop interactwithtarget",
                SuggestionCommand = "/mop interactwithtarget",
                Example = """
                /mop interactwithtarget

                Alias:
                /mop iwt
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Each local client interacts with their own current target.
                Useful for event quests where each character must interact with their own nearby object
                """
            });

        r.Add("targetclear", _ => plugin.IpcProvider.ExecuteTargetClear())
            .Alias("tc")
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Target,
                TextCommand = "/mop targetclear",
                SuggestionCommand = "/mop targetclear",
                Example = """
                /mop targetclear

                Alias:
                /mop tc
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Remove the target
                """
            });
    }
}
