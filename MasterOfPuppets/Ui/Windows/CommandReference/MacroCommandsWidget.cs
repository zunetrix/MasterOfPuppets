using System;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace MasterOfPuppets;

/// <summary>Macro Commands page: what can be written in a macro's action lines (macro actions, chat sync, game commands).</summary>
internal class MacroCommandsWidget : Widget {
    private readonly WindowManager _windows;
    private readonly MacroHandler _macroHandler;
    private readonly CommandReferenceView _view;

    public MacroCommandsWidget(WindowManager windows, MacroHandler macroHandler) {
        _windows = windows;
        _macroHandler = macroHandler;
        _view = new("MacroCommands", () => MopCommandsHelper.MacroCommands) {
            Run = RunActions,
            // chat sync commands are read from chat messages, so the macro queue would not run them
            CanRun = a => a.Category != MopActionCategory.ChatSyncCommand && a.SuggestionCommand.TrimStart().StartsWith('/'),
            Multiline = true,
            TryHint = "Runs on this client through the macro queue, one action per line.",
            DrawTryButtons = DrawStopButton,
        };
    }

    private void RunActions(string text) {
        var actions = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (actions.Length > 0)
            _macroHandler.EnqueueMacroActions("#mop-help-try", actions, delayBetweenActions: 0);
    }

    private void DrawStopButton() {
        if (ImUi.IconButton(FontAwesomeIcon.Stop, "##TryStop", "Stop this client's macro, loop and broadcast queues (/mop stopmacro)"))
            _macroHandler.StopMacroQueueExecution();
    }

    public override string? Subtitle => "Commands for macro action lines. Plugin slash commands (/mop ...) work in macros too.";

    public override void Draw() => _view.Draw(DrawHeaderButtons);

    private void DrawHeaderButtons() {
        if (ImUi.IconButton(FontAwesomeIcon.Terminal, "##OpenSlashCommands", "Slash Commands (/mop ...)"))
            _windows.OpenPage(Pages.SlashCommands);

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Bullhorn, "##ShowChangelogBtn", "What's new (/mop changelog)"))
            _windows.Toggle<ChangelogWindow>();
    }
}
