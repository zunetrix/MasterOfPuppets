using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;

namespace MasterOfPuppets;

/// <summary>Slash Commands page: the plugin's chat commands (/mop, /mop subcommands, /mopbr*).</summary>
internal class SlashCommandsWidget : Widget {
    private readonly WindowManager _windows;
    private readonly CommandReferenceView _view = new("SlashCommands", () => MopCommandsHelper.SlashCommands) {
        Run = RunCommand,
        NeedsCtrl = a => a.SubCategory == MopActionSubCategory.ExitActions || a.TextCommand.Contains("killxivlauncher"),
        TryHint = "Runs on this client, like typing it in chat.",
    };

    public SlashCommandsWidget(WindowManager windows) {
        _windows = windows;
    }

    // same path as typing in chat: the game's command handler finds the registered plugin command
    private static void RunCommand(string text) {
        if (!DalamudApi.CommandManager.ProcessCommand(text))
            DalamudApi.ShowNotification($"Not a plugin command: {text}", NotificationType.Warning, 5000);
    }

    public override string? Subtitle => "Type in the game chat or use in macros. They only reach clients on this computer; /mopbr sends one to all of them.";

    public override void Draw() => _view.Draw(DrawHeaderButtons);

    private void DrawHeaderButtons() {
        if (ImUi.IconButton(FontAwesomeIcon.BookOpen, "##OpenMacroCommands", "Macro Commands"))
            _windows.OpenPage(Pages.Help);

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Bullhorn, "##ShowChangelogBtn", "What's new (/mop changelog)"))
            _windows.Toggle<ChangelogWindow>();
    }
}
