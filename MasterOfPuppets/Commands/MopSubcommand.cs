using System;
using System.Collections.Generic;

namespace MasterOfPuppets;

/// <summary>
/// One "/mop &lt;name&gt;" subcommand: aliases, required argument count, handler, nested subcommands and its help entries.
/// Declared once in a Commands/Subcommands/*Commands.cs file; the help page and autocomplete read <see cref="Docs"/>.
/// </summary>
public sealed class MopSubcommand {
    private readonly List<string> _aliases = new();
    private string? _usage;

    public string Name { get; }
    public MopSubcommand? Parent { get; private init; }
    public IReadOnlyList<string> Aliases => _aliases;

    /// <summary>Arguments required after the subcommand name (checked before the handler runs).</summary>
    public int RequiredArgs { get; private set; }
    public Action<CommandContext>? Handler { get; private set; }

    public Dictionary<string, MopSubcommand> Children { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<MopAction> Docs { get; } = new();

    /// <summary>Usage line printed on invalid arguments: explicit, else the first help entry's command, else the path.</summary>
    public string Usage => _usage ?? (Docs.Count > 0 ? Docs[0].TextCommand : Path);

    /// <summary>"/mop name" or "/mop parent name".</summary>
    public string Path => Parent == null ? $"/mop {Name}" : $"{Parent.Path} {Name}";

    /// <summary>Index of this command's name in the parsed arguments (0 for "/mop x", 1 for "/mop parent x").</summary>
    public int Depth => Parent == null ? 0 : Parent.Depth + 1;

    public MopSubcommand(string name, Action<CommandContext>? handler = null) {
        Name = name;
        Handler = handler;
    }

    public MopSubcommand Alias(params string[] aliases) {
        _aliases.AddRange(aliases);
        return this;
    }

    public MopSubcommand Requires(int args) {
        RequiredArgs = args;
        return this;
    }

    public MopSubcommand WithUsage(string usage) {
        _usage = usage;
        return this;
    }

    public MopSubcommand Doc(MopAction doc) {
        Docs.Add(doc);
        return this;
    }

    /// <summary>Help entry for a command without a hand-written one (category, one-line description).</summary>
    public MopSubcommand Doc(MopActionSubCategory subCategory, string notes, string? example = null,
        MopActionCategory category = MopActionCategory.PluginCommand) => Doc(new MopAction {
        Category = category,
        SubCategory = subCategory,
        TextCommand = Usage,
        SuggestionCommand = $"{Path} ",
        Example = example ?? Usage,
        Notes = $"* This is a plugin command (works only on local clients)\n{notes}",
    });

    /// <summary>Nested subcommand, e.g. "/mop plugin update".</summary>
    public MopSubcommand Sub(string name, Action<CommandContext> handler, Action<MopSubcommand>? configure = null) {
        var child = new MopSubcommand(name, handler) { Parent = this };
        configure?.Invoke(child);
        Children[name] = child;
        foreach (var alias in child.Aliases)
            Children[alias] = child;
        return this;
    }
}
