using System;
using System.Collections.Generic;
using System.Linq;

using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;

using Lumina.Text.ReadOnly;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Ipc;
using MasterOfPuppets.Util;

namespace MasterOfPuppets;

internal class ChatWatcher : IDisposable {
    private readonly Configuration _config;
    private readonly MacroManager _macroManager;
    private readonly MacroHandler _macroHandler;
    private readonly IpcProvider _ipcProvider;
    private readonly FormationLocalMovementExecutor _formationExecutor;
    // private bool _isRegistered;

    public readonly HashSet<XivChatType> AllowedChatTypes = new()
    {
        // XivChatType.Say,
        XivChatType.Party,
        // XivChatType.CrossParty,
        XivChatType.FreeCompany,
        // XivChatType.Alliance,
        XivChatType.Ls1,
        XivChatType.Ls2,
        XivChatType.Ls3,
        XivChatType.Ls4,
        XivChatType.Ls5,
        XivChatType.Ls6,
        XivChatType.Ls7,
        XivChatType.Ls8,
        XivChatType.CrossLinkShell1,
        XivChatType.CrossLinkShell2,
        XivChatType.CrossLinkShell3,
        XivChatType.CrossLinkShell4,
        XivChatType.CrossLinkShell5,
        XivChatType.CrossLinkShell6,
        XivChatType.CrossLinkShell7,
        XivChatType.CrossLinkShell8,
    };

    private readonly ChatCommandRouter _router;

    public ChatWatcher(
        Configuration config,
        MacroManager macroManager,
        MacroHandler macroHandler,
        IpcProvider ipcProvider,
        FormationLocalMovementExecutor formationExecutor) {
        _config = config;
        _macroManager = macroManager;
        _macroHandler = macroHandler;
        _ipcProvider = ipcProvider;
        _formationExecutor = formationExecutor;
        _router = new ChatCommandRouter(DalamudApi.ChatGui, DalamudApi.PluginLog) {
            Enabled = () => _config.UseChatSync,
            ChannelFilter = type => AllowedChatTypes.Contains(type) && _config.ListenedChatTypes.Contains(type),
            SenderResolver = GetSenderName,
            SenderFilter = IsAllowedSender,
            Tokenizer = ArgumentParser.ParseChatArgs,
        };

        Register("moprun", HandleRunMacro);
        Register("mopstop", HandleStopMacroExecution);
        Register("mopbr", HandleBroadcastCommandExecution);
        Register("mopbrn", HandleBroadcastNotMeCommandExecution);
        Register("mopbrc", HandleBroadcastCharacterCommandExecution);
        Register("mopbrg", HandleBroadcastGroupCommandExecution);
        Register("mopformation", HandleFormationCommand);
    }

    private void Register(string command, Action<string[], string> handler) =>
        _router.Register(command, ctx => handler(ctx.Args, ctx.Sender));

    public void Dispose() {
        _router.Dispose();
    }

    private void HandleRunMacro(string[] args, string senderName) {
        if (args.Length < 1) {
            Chat.PrintError($"Invalid command arguments expected 1 <macro name>");
            return;
        }

        var inlineVars = args.Length > 1
            ? ArgumentParser.ParseInlineVars(args[1])
            : null;

        if (!string.IsNullOrWhiteSpace(senderName)) {
            inlineVars ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!inlineVars.ContainsKey("mop_origin"))
                inlineVars["mop_origin"] = senderName;
        }

        string macroNameOrIndex = args[0];
        int macroIndex = _macroManager.FindMacroIndex(macroNameOrIndex);
        // Keep action templates and their variable context intact. Resolving to strings here
        // would freeze every variable and prevent later ChatSync updates from taking effect.
        _macroHandler.ExecuteMacro(macroIndex, inlineVars);
    }

    public void SendChatStopMacroExecution() {
        var message = $"/p mopstop";
        Chat.SendMessage(message);
    }

    private void HandleStopMacroExecution(string[] args, string senderName) {
        _ipcProvider.StopMacroExecution();
    }

    private void HandleBroadcastCommandExecution(string[] args, string senderName) {
        if (args.Length < 1) {
            Chat.PrintError($"Invalid command arguments expected 1 <command>");
            return;
        }

        var textCommand = string.Join(" ", args);
        if (TryHandleImmediateMacroVariableUpdate(textCommand))
            return;
        _macroHandler.EnqueueMacroActions("#mopbr-inline-macro", actions: [textCommand], delayBetweenActions: 0);
    }

    private void HandleBroadcastNotMeCommandExecution(string[] args, string senderName) {
        if (args.Length < 1) {
            Chat.PrintError($"Invalid command arguments expected 1 <command>");
            return;
        }

        var localPlayerName = DalamudApi.PlayerState.CharacterName;
        if (string.Equals(localPlayerName, senderName, StringComparison.OrdinalIgnoreCase)) return;

        var textCommand = string.Join(" ", args);
        if (TryHandleImmediateMacroVariableUpdate(textCommand))
            return;
        _macroHandler.EnqueueMacroActions("#mopbrn-inline-macro", actions: [textCommand], delayBetweenActions: 0);
    }

    private void HandleBroadcastCharacterCommandExecution(string[] args, string senderName) {
        if (args.Length < 2) {
            Chat.PrintError($"Invalid command arguments expected 2 \"Character Name\" <command>");
            return;
        }

        var characterName = args[0];
        var textCommand = string.Join(" ", args.Skip(1));
        var localPlayerName = $"{DalamudApi.PlayerState.CharacterName}@{DalamudApi.PlayerState.HomeWorld.Value.Name}";
        if (!localPlayerName.Contains(characterName, StringComparison.InvariantCultureIgnoreCase)) return;

        if (TryHandleImmediateMacroVariableUpdate(textCommand))
            return;
        _macroHandler.EnqueueMacroActions("#mopbrc-inline-macro", actions: [textCommand], delayBetweenActions: 0);
    }

    private void HandleBroadcastGroupCommandExecution(string[] args, string senderName) {
        if (args.Length < 2) {
            Chat.PrintError($"Invalid command arguments expected 2 \"Group Name\" <command>");
            return;
        }

        var groupName = args[0];
        var textCommand = string.Join(" ", args.Skip(1));
        bool groupHasCid = _config.CidsGroups.Any(group =>
            group.Name.Equals(groupName, StringComparison.InvariantCultureIgnoreCase) &&
            group.Cids.Contains(DalamudApi.PlayerState.ContentId)
        );
        if (!groupHasCid) return;
        if (TryHandleImmediateMacroVariableUpdate(textCommand))
            return;
        _macroHandler.EnqueueMacroActions("#mop-inline-macro-group", actions: [textCommand], delayBetweenActions: 0);
    }

    /// <summary>
    /// Handles live-variable control messages outside the action queues. This is essential
    /// when the queue being controlled is already occupied by a long-running macro.
    /// </summary>
    private bool TryHandleImmediateMacroVariableUpdate(string textCommand) {
        const string mopPrefix = "/mop ";
        textCommand = textCommand.Trim();
        if (!textCommand.StartsWith(mopPrefix, StringComparison.OrdinalIgnoreCase))
            return false;

        var parsedArgs = ArgumentParser.ParseCommandArgs(textCommand[mopPrefix.Length..]);
        if (parsedArgs.Count == 0 ||
            (!parsedArgs[0].Equals("setvar", StringComparison.OrdinalIgnoreCase) &&
             !parsedArgs[0].Equals("setvars", StringComparison.OrdinalIgnoreCase)))
            return false;

        if (parsedArgs.Count < 2) {
            Chat.PrintError("Invalid ChatSync variable update. Usage: mopbr /mop setvar -var=$name=value[;$other=value]");
            return true;
        }

        var variables = ArgumentParser.ParseInlineVars(parsedArgs[1]);
        if (variables.Count == 0) {
            Chat.PrintError("ChatSync variable update contained no valid variables.");
            return true;
        }

        int updated = _macroHandler.UpdateActiveMacroVariables(variables);
        DalamudApi.PluginLog.Debug($"[ChatSync] Updated {variables.Count} variable(s) on {updated} active macro queue(s)");
        return true;
    }

    private void HandleFormationCommand(string[] args, string senderName) {
        if (args.Length < 1) {
            Chat.PrintError("Invalid command arguments expected 1 <formation name>");
            return;
        }

        var anchor = FormationAnchorArgumentParser.ParseAnchorAndArrival(
            args.Skip(1),
            FormationAnchorReference.Sender);
        if (anchor.InvalidArgument != null) {
            Chat.PrintError($"Invalid command argument: {anchor.InvalidArgument}");
            return;
        }

        if (anchor.Anchor.Kind == FormationAnchorKind.Sender && string.IsNullOrWhiteSpace(anchor.Anchor.Name)) {
            anchor = anchor with { Anchor = anchor.Anchor with { Name = senderName } };
        }

        if (anchor.Anchor.Kind == FormationAnchorKind.FocusTarget) {
            Chat.PrintError(
                "Focus target anchor is not supported for chat-sync formation commands. Use /mopformationmove or /mop formation instead.");
            return;
        }

        var fallbackAnchor = string.IsNullOrWhiteSpace(senderName)
            ? null
            : FormationAnchorReference.Named(senderName);

        _ = DalamudApi.Framework.RunOnFrameworkThread(() =>
            _formationExecutor.ExecuteChatSyncedFormation(
                args[0],
                anchor.Anchor,
                anchor.MovementMode,
                fallbackAnchor));
    }

    private static string SanitizeSenderName(string raw) {
        var i = 0;
        while (i < raw.Length && !char.IsLetter(raw[i])) i++;
        return i > 0 ? raw[i..] : raw;
    }

    private bool IsAllowedSender(string senderName) {
        if (!_config.UseChatCommandSenderWhitelist)
            return true;

        return _config.ChatCommandSenderWhitelist.Any(allowed =>
            string.Equals(
                FormationCharacterName.NormalizeWorldSeparator(allowed),
                senderName,
                StringComparison.OrdinalIgnoreCase));
    }

    private static string GetSenderName(IChatMessage message) {
        var senderName = GetPlayerPayloadSenderName(message.Sender);
        if (!string.IsNullOrWhiteSpace(senderName))
            return senderName;

        senderName = GetExtractedSenderName(message.OriginalSender);
        if (!string.IsNullOrWhiteSpace(senderName))
            return senderName;

        return GetSenderTextName(message.Sender);
    }

    private static string GetPlayerPayloadSenderName(SeString sender) {
        foreach (var payload in sender.Payloads.OfType<PlayerPayload>()) {
            var formattedName = FormationCharacterName.FormatPlayerNameWorld(
                payload.PlayerName,
                payload.World.ValueNullable?.Name.ToString(),
                payload.DisplayedName);

            if (!string.IsNullOrWhiteSpace(formattedName))
                return formattedName;
        }

        return string.Empty;
    }

    private static string GetExtractedSenderName(ReadOnlySeString sender) =>
        FormationCharacterName.NormalizeWorldSeparator(SanitizeSenderName(sender.ExtractText()));

    private static string GetSenderTextName(SeString sender) {
        var senderName = FormationCharacterName.NormalizeWorldSeparator(SanitizeSenderName(sender.ToTextWithWorldSeparator()));
        return !string.IsNullOrWhiteSpace(senderName)
            ? senderName
            : FormationCharacterName.NormalizeWorldSeparator(SanitizeSenderName(sender.ToTextWithWorldSeparator()));
    }
}
