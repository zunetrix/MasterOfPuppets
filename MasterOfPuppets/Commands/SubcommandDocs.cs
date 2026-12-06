using System.Linq;

namespace MasterOfPuppets;

/// <summary>
/// "/mop" help entries (<see cref="MopAction"/>) on top of ZuneCommon's <see cref="Subcommand"/>:
/// stored as subcommand metadata, read by the help page and autocomplete via <c>SubcommandRegistry.Metadata&lt;MopAction&gt;()</c>.
/// </summary>
internal static class SubcommandDocs {
    /// <summary>Adds a help entry. The first one also gives the usage line, unless one was set with WithUsage.</summary>
    public static Subcommand Doc(this Subcommand command, MopAction doc) {
        if (!command.HasCustomUsage && !command.Metadata.OfType<MopAction>().Any())
            command.WithUsage(doc.TextCommand);
        return command.WithMetadata(doc);
    }

    /// <summary>Help entry for a command without a hand-written one (category, one-line description).</summary>
    public static Subcommand Doc(this Subcommand command, MopActionSubCategory subCategory, string notes, string? example = null,
        MopActionCategory category = MopActionCategory.PluginCommand) => command.Doc(new MopAction {
        Category = category,
        SubCategory = subCategory,
        TextCommand = command.Usage,
        SuggestionCommand = $"{command.Path} ",
        Example = example ?? command.Usage,
        Notes = $"* This is a plugin command (works only on local clients)\n{notes}",
    });
}
