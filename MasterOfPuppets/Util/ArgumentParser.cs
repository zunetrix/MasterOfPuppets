using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace MasterOfPuppets.Util;

public static partial class ArgumentParser {
    private const string InlineVarsFlag = "-var=";
    private const string EscapedQuote = "\\\"";

    // A quoted group may contain escaped quotes (\"), as produced by EscapeQuotedArgument.
    [GeneratedRegex("\"(?:\\\\\"|[^\"])*\"|[^ ]+")]
    private static partial Regex TokenRegex();

    [GeneratedRegex(@"\$(?<name>[A-Za-z_]\w*)\s*=\s*(?<value>""[^""]*""|'[^']*'|[^;$]+)")]
    private static partial Regex InlineVarRegex();

    [GeneratedRegex(@"\[(1|2|3|4|5|6|7|8|t|me|tt)\]", RegexOptions.IgnoreCase)]
    private static partial Regex ChatPlaceholderRegex();

    /// <summary>
    /// Scans for the first occurrence of ` -var=` outside double-quoted groups (escaped
    /// quotes inside a group do not close it). Returns the index of the space, or -1.
    /// Only the known inline-vars flag is recognized, so chat text such as
    /// "/s hello -world" is left intact.
    /// </summary>
    private static int IndexOfFlagsStart(string input) {
        bool inQuotes = false;
        for (int i = 0; i < input.Length; i++) {
            char c = input[i];
            if (inQuotes && c == '\\' && i + 1 < input.Length && input[i + 1] == '"') { i++; continue; }
            if (c == '"') { inQuotes = !inQuotes; continue; }
            if (!inQuotes && c == ' ' &&
                input.AsSpan(i + 1).StartsWith(InlineVarsFlag, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }

    /// <summary>
    /// Escapes double quotes so the value can be embedded in a double-quoted argument.
    /// ParseCommandArgs and ParseMacroArgs turn <c>\"</c> inside a quoted group back into <c>"</c>.
    /// </summary>
    public static string EscapeQuotedArgument(string value) =>
        value.Replace("\"", EscapedQuote, StringComparison.Ordinal);

    private static string UnescapeQuotedArgument(string value) =>
        value.Replace(EscapedQuote, "\"", StringComparison.Ordinal);

    /// <summary>
    /// Parses a full chat message into tokens, delegating to ParseCommandArgs
    /// and applying FFXIV token transpilation ([t] -> <t>, [me] -> <me>, etc.)
    /// to all argument tokens (everything after the command).
    ///
    /// Examples:
    ///   "moprun \"My Macro\""              -> ["moprun", "My Macro"]
    ///   "mopbr /ac heal [t]"               -> ["mopbr", "/ac heal <t>"]
    ///   "mopbrc \"Character Name\" /clap"  -> ["mopbrc", "Character Name", "/clap"]
    /// </summary>
    public static List<string> ParseChatArgs(string input) {
        var result = ParseCommandArgs(input);
        for (int i = 1; i < result.Count; i++)
            result[i] = TranspileChatTextCommand(result[i]);
        return result;
    }

    /// <summary>
    /// Replaces FFXIV chat macro tokens from bracket notation to angle bracket notation,
    /// e.g. [t] -> <t>, [me] -> <me>, [tt] -> <tt>, [1]..[8] -> <1>..<8>.
    /// Used so commands typed in chat can include target placeholders.
    /// </summary>
    public static string TranspileChatTextCommand(string textCommand) {
        return ChatPlaceholderRegex().Replace(textCommand, m => $"<{m.Groups[1].Value}>");
    }

    /// <summary>
    /// Parses a command argument string into tokens, respecting double-quoted groups
    /// and treating everything from the first slash-prefixed token onwards as a single
    /// raw token (preserving inner quotes for nested game commands). A `-var=` flag
    /// (outside quotes) and everything after it is extracted as one raw trailing token.
    /// Escaped quotes (\") inside a quoted group are unescaped in the resulting token.
    ///
    /// Text is split on spaces; quotes are needed only for a value with spaces.
    ///
    /// Examples:
    ///   "performance on nameplates"                     -> ["performance", "on", "nameplates"]
    ///   "run \"Macro Name\""                            -> ["run", "Macro Name"]
    ///   "\"Character Name\" /clap"                      -> ["Character Name", "/clap"]
    ///   "\"Character Name\" /moptarget \"Name2\""       -> ["Character Name", "/moptarget \"Name2\""]
    ///   "mopbr /ac heal [t]"                            -> ["mopbr", "/ac heal [t]"]
    ///   "run \"My Macro\" -var=$x=1;$y=2"              -> ["run", "My Macro", "-var=$x=1;$y=2"]
    /// </summary>
    public static List<string> ParseCommandArgs(string input) {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(input))
            return result;

        input = input.Trim();

        // Extract the -var= portion as a single raw trailing token before tokenization.
        string? flagsToken = null;
        int flagsIdx = IndexOfFlagsStart(input);
        if (flagsIdx >= 0) {
            flagsToken = input[(flagsIdx + 1)..];
            input = input[..flagsIdx];
        }

        var rawMatches = TokenRegex().Matches(input);
        var tokens = new List<string>();
        foreach (Match m in rawMatches) {
            string token = m.Value;
            if (token.StartsWith('"') && token.EndsWith('"') && token.Length >= 2)
                token = UnescapeQuotedArgument(token[1..^1]);
            tokens.Add(token);
        }

        // Everything from the first slash-prefixed token onwards becomes a single raw token,
        // preserving inner quotes so nested commands like /moptarget "Name" are passed intact.
        int slashIndex = tokens.FindIndex(t => t.StartsWith("/"));
        if (slashIndex != -1) {
            string rest = input[rawMatches[slashIndex].Index..].TrimStart();
            tokens = tokens.Take(slashIndex).ToList();
            tokens.Add(rest);
        }

        result.AddRange(tokens);
        if (flagsToken != null) result.Add(flagsToken);
        return result;
    }

    /// <summary>
    /// Parses inline variable overrides from a <c>-var=</c> flags token into a dictionary.
    /// Pairs are semicolon-separated: <c>$name=value</c> where quoted values preserve spaces.
    /// Keys are returned without the leading <c>$</c> (consistent with variable extraction).
    ///
    /// Example: <c>-var=$emote=/clap;$delay=0.5;$target="Character Name"</c>
    ///   -> <c>{ "emote": "/clap", "delay": "0.5", "target": "Character Name" }</c>
    /// </summary>
    public static Dictionary<string, string> ParseInlineVars(string flagsToken) {
        if (!flagsToken.StartsWith(InlineVarsFlag, StringComparison.OrdinalIgnoreCase))
            return new Dictionary<string, string>();

        var vars = new Dictionary<string, string>();
        foreach (Match m in InlineVarRegex().Matches(flagsToken[InlineVarsFlag.Length..])) {
            var name = m.Groups["name"].Value;
            var value = m.Groups["value"].Value;
            if ((value.StartsWith('"') && value.EndsWith('"')) ||
                (value.StartsWith('\'') && value.EndsWith('\'')))
                value = value[1..^1];
            else
                value = value.TrimEnd();
            vars[name] = value;
        }
        return vars;
    }

    /// <summary>
    /// Parses a macro argument string by splitting on whitespace while preserving
    /// double-quoted groups as single tokens (quotes are stripped from the result).
    /// Used for macro commands like /mopmove, /mopmoverelativeto where arguments
    /// may contain spaces (e.g. character names or coordinate groups).
    ///
    /// Examples:
    ///   "10.01 11.02 12.03"             -> ["10.01", "11.02", "12.03"]
    ///   "\"Character Name\" 1.0 2.0"    -> ["Character Name", "1.0", "2.0"]
    ///   "\"My \\\"Cool\\\" F\" 1"       -> ["My \"Cool\" F", "1"]   (escaped quotes inside a group)
    /// </summary>
    public static List<string> ParseMacroArgs(string args) {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(args))
            return result;

        var sb = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < args.Length; i++) {
            char c = args[i];
            if (inQuotes && c == '\\' && i + 1 < args.Length && args[i + 1] == '"') {
                sb.Append('"');
                i++;
                continue;
            }

            if (c == '"') {
                inQuotes = !inQuotes;
                continue;
            }

            if (char.IsWhiteSpace(c) && !inQuotes) {
                if (sb.Length > 0) {
                    result.Add(sb.ToString());
                    sb.Clear();
                }
            } else {
                sb.Append(c);
            }
        }

        if (sb.Length > 0)
            result.Add(sb.ToString());

        return result;
    }

    /// <summary>Reads the offset of the /mop move commands: X Y Z [angle], with or without quotes around X Y Z.</summary>
    /// <param name="args">From <see cref="ParseCommandArgs"/>, with the name of the command first.</param>
    public static bool TryParseOffset(IReadOnlyList<string> args, out Vector3 offset, out float? angle) {
        offset = default;
        angle = null;
        if (args.Count < 2)
            return false;

        // "X Y Z" is one argument, and what comes after it is the angle or is ignored
        var quoted = args[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var isQuoted = quoted.Length > 1;
        var numbers = isQuoted ? quoted : args.Skip(1).Take(3).ToArray();
        if (numbers.Length != 3
            || !TryNumber(numbers[0], out var x) || !TryNumber(numbers[1], out var y) || !TryNumber(numbers[2], out var z))
            return false;

        var angleIndex = isQuoted ? 2 : 4;
        if (args.Count > angleIndex) {
            if (TryNumber(args[angleIndex], out var degrees))
                angle = degrees;
            else if (!isQuoted)
                return false;
        }
        if (!isQuoted && args.Count > 5)
            return false;

        offset = new Vector3(x, y, z);
        return true;
    }

    /// <summary>A number of a movement command: NaN and infinity, which float.TryParse accepts, are no place to go to.</summary>
    internal static bool TryNumber(string text, out float value) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);
}
