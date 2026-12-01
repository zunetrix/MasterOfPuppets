namespace MasterOfPuppets;

/// <summary>
/// What's new, newest first. Add an entry at the top for each update that users should hear about: the window opens
/// once per entry (on login), until the user ticks "don't show again" (<see cref="Configuration.LastSeenChangelogVersion"/>).
/// </summary>
internal static class Changelog {
    internal sealed record Entry(string Version, string Date, string[] Added, string[] Changed, string[] Removed);

    public static readonly Entry[] Entries = [
        new("1.15.0.261", "2026-12-01",
            Added: [
                "The login macro is now its own macro, kept apart from the macro list (Settings > Macros). Your previous login macro was copied there.",
                "Login macro template: one command for the main client (normal settings) and one for the other clients (lowest settings to save resources).",
                "/mop ridepillion (or /mop multimount): mounts the multi rider mount and makes the other clients ride pillion.",
                "/mop window <page> opens any main window page in its own window. Shortcuts: /mop emotes, mounts, minions, facewear, fashion, items, gearsets, teleport, characters.",
                "Teleport page: button to the overlay settings, now in their own Settings > Overlays tab.",
                "This What's new window. Open it again at any time with /mop changelog or from the Help page.",
            ],
            Changed: [
                "Macro editor: saving no longer shows the \"Macro saved\" notification twice.",
                "Game Settings Profile: clearer help on creating normal / low profiles and applying them on login.",
            ],
            Removed: [
                "The Actions Broadcast window and /mop actions: use the main window pages, or /mop emotes, /mop mounts... to open them in their own window.",
            ]),
    ];

    public static Entry Latest => Entries[0];

    public static bool HasUnseen(Configuration config) => config.LastSeenChangelogVersion != Latest.Version;
}
