using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MasterOfPuppets;

/// <summary>
/// Arguments of a "/mop" subcommand call. Indexes match the parsed list: [0] is the subcommand name,
/// [1] its first argument (for a nested subcommand like "/mop plugin update", [1] is "update").
/// </summary>
public sealed class CommandContext {
    public IReadOnlyList<string> Args { get; }
    public MopSubcommand Command { get; }

    public CommandContext(IReadOnlyList<string> args, MopSubcommand command) {
        Args = args;
        Command = command;
    }

    public int Count => Args.Count;
    public string this[int index] => Args[index];

    public bool Has(int index) => index < Args.Count && !string.IsNullOrWhiteSpace(Args[index]);
    public string? Get(int index) => index < Args.Count ? Args[index] : null;

    /// <summary>Arguments from <paramref name="index"/> on, joined with spaces.</summary>
    public string Rest(int index) => index < Args.Count ? string.Join(' ', Args.Skip(index)) : string.Empty;

    public bool TryInt(int index, out int value) {
        value = 0;
        return index < Args.Count && int.TryParse(Args[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    public bool TryFloat(int index, out float value) {
        value = 0;
        return index < Args.Count && float.TryParse(Args[index], NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    public bool TryDouble(int index, out double value) {
        value = 0;
        return index < Args.Count && double.TryParse(Args[index], NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Parses "x y z" (one argument, space separated) into a vector.</summary>
    public bool TryVector3(int index, out System.Numerics.Vector3 value) {
        value = default;
        if (index >= Args.Count) return false;
        var parts = Args[index].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3) return false;
        if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
            || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
            || !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var z))
            return false;
        value = new(x, y, z);
        return true;
    }

    /// <summary>Dispatches an "on|off|toggle" argument at <paramref name="index"/>; prints the usage otherwise.</summary>
    public void Switch(int index, Action on, Action off, Action toggle) {
        switch (Get(index)?.ToLowerInvariant()) {
            case "on": on(); break;
            case "off": off(); break;
            case "toggle": toggle(); break;
            default: Fail(); break;
        }
    }

    /// <summary>Prints "Invalid arguments. Usage: ..." (plus <paramref name="detail"/>) to the chat.</summary>
    public void Fail(string? detail = null) =>
        DalamudApi.ChatGui.PrintError($"Invalid arguments. Usage: {Command.Usage}{(detail != null ? $" | {detail}" : string.Empty)}");

    public void Error(string message) => DalamudApi.ChatGui.PrintError(message);
}
