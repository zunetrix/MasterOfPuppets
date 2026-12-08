using System;
using System.Collections.Generic;
using System.Linq;

using Lumina.Excel.Sheets;

namespace MasterOfPuppets.Bars;

/// <summary>
/// Runs button text as a local inline macro: /mopwait, /mopif, variables and /mop run work in a button.
/// It goes to the macro queue, so it waits for a macro this client is already running.
/// </summary>
internal sealed class MopBarCommandRunner : IBarCommandRunner {
    public const string MacroId = "#mop-bar";

    private readonly MacroHandler _macroHandler;

    public MopBarCommandRunner(MacroHandler macroHandler) {
        _macroHandler = macroHandler;
    }

    public void Run(string text, BarItem source) =>
        _macroHandler.EnqueueMacroActions(MacroId, text.Split('\n'), delayBetweenActions: 0);
}

/// <summary>Bar conditions are /mopif expressions, evaluated for the local character with the configured groups.</summary>
internal sealed class MopBarConditionEvaluator : IBarConditionEvaluator {
    private readonly Configuration _config;

    public MopBarConditionEvaluator(Configuration config) {
        _config = config;
    }

    public bool Evaluate(string condition) =>
        MacroConditionEvaluator.Evaluate(condition, ConditionContext.FromLocalPlayer(_config.CidsGroups));
}

/// <summary>
/// The rows the bar editor's condition builder offers. Each writes a /mopif expression and reads it back.
/// The character row stores the content id, so it keeps working after a name change or a world transfer.
/// </summary>
internal sealed class MopBarConditionCatalog : IBarConditionCatalog {
    private List<BarConditionValue>? _jobs;

    public MopBarConditionCatalog(Configuration config)
        : this(() => config.Characters, () => config.CidsGroups) { }

    /// <param name="characters">Read each time the character combo opens, so new characters show up.</param>
    internal MopBarConditionCatalog(Func<IEnumerable<Character>> characters, Func<IEnumerable<CidGroup>> groups) {
        Kinds = [
            BarConditionKind.WithValue("character", "Character", BarConditionValueMode.List,
                value => $"cid == {value}", @"cid\s*==\s*""?(\d+)""?",
                () => characters().Select(c => new BarConditionValue(c.Cid.ToString(), c.Name)).ToList()),
            BarConditionKind.WithValue("group", "In character group", BarConditionValueMode.List,
                value => $"ingroup \"{value}\"", @"ingroup\s+""([^""]*)""",
                () => groups().Select(g => new BarConditionValue(g.Name, g.Name)).ToList()),
            BarConditionKind.WithValue("job", "Job", BarConditionValueMode.List,
                value => $"job == \"{value}\"", @"(?:job|class)\s*==\s*""?([A-Za-z]+)""?",
                Jobs),
            BarConditionKind.Keyword("incombat", "In combat", "incombat", "inbattle"),
            BarConditionKind.Keyword("inparty", "In a party", "inparty"),
            BarConditionKind.Keyword("isleader", "Party leader", "isleader", "leader"),
            BarConditionKind.Keyword("isperforming", "Performing", "isperforming", "performing"),
            BarConditionKind.Keyword("hastarget", "Has a target", "hastarget", "target", "has_target", "hast"),
            BarConditionKind.Keyword("targetisplayer", "Target is a player", "targetisplayer", "targetispc"),
            BarConditionKind.Keyword("hasfocustarget", "Has a focus target", "hasfocustarget", "focustarget", "has_focustarget"),
            BarConditionKind.Keyword("isdead", "Dead", "isdead", "dead"),
            BarConditionKind.WithValue("targetname", "Target name is", BarConditionValueMode.Text,
                value => $"target == \"{value}\"", @"(?:target|target\.name|<t>)\s*==\s*""([^""]*)"""),
            BarConditionKind.WithValue("visible", "Nearby (by name)", BarConditionValueMode.Text,
                value => $"visible \"{value}\"", @"(?:visible|exists)\s+""([^""]*)"""),
        ];
    }

    public IReadOnlyList<BarConditionKind> Kinds { get; }

    // classes and jobs with an abbreviation, read once from the game data
    private IReadOnlyList<BarConditionValue> Jobs() =>
        _jobs ??= DalamudApi.DataManager.GetExcelSheet<ClassJob>()
            .Where(job => job.RowId > 0 && !job.Abbreviation.IsEmpty)
            .Select(job => job.Abbreviation.ToString())
            .Distinct()
            .Select(abbreviation => new BarConditionValue(abbreviation, abbreviation))
            .ToList();
}
