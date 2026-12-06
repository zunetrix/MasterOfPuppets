using System;

namespace MasterOfPuppets.Formations;

public static class FormationCharacterName {
    /// <summary>Cross-world glyphs as '@' (see <see cref="ChatSender.NormalizeWorldSeparator"/>).</summary>
    public static string NormalizeWorldSeparator(string name) => ChatSender.NormalizeWorldSeparator(name);

    /// <summary>"Name@World", or the fallback when the world is unknown (see <see cref="ChatSender.FormatNameWorld"/>).</summary>
    public static string FormatPlayerNameWorld(string playerName, string? worldName, string? fallbackName = null) =>
        ChatSender.FormatNameWorld(playerName, worldName, fallbackName);

    public static int MatchScore(string configName, string actorName) {
        configName = NormalizeWorldSeparator(configName);
        actorName = NormalizeWorldSeparator(actorName);

        if (string.Equals(configName, actorName, StringComparison.OrdinalIgnoreCase))
            return int.MaxValue;

        var configBaseName = GetBaseCharacterName(configName);
        var actorBaseName = GetBaseCharacterName(actorName);

        if (string.Equals(configBaseName, actorBaseName, StringComparison.OrdinalIgnoreCase))
            return int.MaxValue - 1;

        if (actorBaseName.Contains(configBaseName, StringComparison.OrdinalIgnoreCase))
            return configBaseName.Length;

        if (configBaseName.Contains(actorBaseName, StringComparison.OrdinalIgnoreCase))
            return actorBaseName.Length;

        return -1;
    }

    public static string GetBaseCharacterName(string fullName) {
        fullName = NormalizeWorldSeparator(fullName);
        if (fullName.Length == 0)
            return string.Empty;

        var atIndex = fullName.LastIndexOf('@');
        return atIndex >= 0 ? fullName[..atIndex].Trim() : fullName.Trim();
    }
}
