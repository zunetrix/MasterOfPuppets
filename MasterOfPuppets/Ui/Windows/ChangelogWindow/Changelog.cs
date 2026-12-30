namespace MasterOfPuppets;

/// <summary>
/// What's new, newest first. Add an entry at the top for each update that users should hear about: the window opens
/// once per entry (on login), until the user ticks "don't show again" (<see cref="Configuration.LastSeenChangelogVersion"/>).
/// </summary>
internal static class Changelog {
    internal sealed record Entry(string Version, string Date, string[] Added, string[] Changed, string[] Removed);

    public static readonly Entry[] Entries = [
        new("1.15.0.296", "2026-12-29",
            Added: [
                "Macros: /moppath runs a whole path around a character in one command, at a constant speed and without stopping at each point, so no /mopwait is needed. It can loop, and it respects the walk setting. The points can come from a saved formation (formation=\"My Formation\"), the center can be your target or focus target, and turn makes the path turn with the leader. See the Macro Commands help page.",
                "Macro editor: the eye button previews the /moppath commands of the macro in the world, with the direction and a marker for each character moving at the speed of the command. Nobody moves, and it follows what you type before saving.",
                "Macro editor: Convert to path button, which turns the /mopmoverelativeto and /mopwait loops of a macro into /moppath at the same pace. Macros you do not convert keep working as before.",
                "Generate Commands: Draw path draws a new route on the ground, by clicks or freehand, and spreads the characters along it. Edit in the world drags, adds or removes the points of a route. Arrows show the direction. Generated shapes use /moppath by default.",
                "Formations: execute a saved formation at a point in the world. Ctrl + click its play button (or right click it), turn it with the mouse wheel and click the ground.",
                "Auto Formation: while picking in the world, the mouse wheel rotates the formation and Ctrl + wheel changes its size; hold Shift for finer steps.",
                "/mop movetotarget, /mop movetomytarget and /mopmovetotarget accept range, to stop as soon as the target is in interaction range.",
                "Macro editor: saving warns about lines after /moploop or a /moppath with loop, which never run. You can save anyway.",
                "/mop move works without quotes: /mop move 0 0 4, with an angle to face at the end if you want (/mop move 0 0 4 90). With quotes it works as before.",
            ],
            Changed: [
                "CHECK YOUR MACROS: /mopmove moves by an offset from where the character stands again, as its help says. It was going to a fixed map coordinate.",
                "Movement: new system for every move. It slows down on arrival, so characters stop closer to the exact point. Moving to a character or target now goes to its exact position",
                "Macro editor: saving no longer deletes lines by itself (/mop run, a repeated /moploop, all loop blocks but the last, variables written wrong). It tells you what to fix instead, so loops that work, like two /moploopstart blocks in a row, are kept.",
                "Movement modes: continuous and forward are obsolete and gone from the screens. Macros that use them keep working, with nothing to change. For new ones use precise, or /moppath to go through several points without stopping; saving a macro with an old mode suggests it.",
                "Auto Formation: in Natural mode the character the others follow stays free to move.",
                "Auto Formation: picking another point in the world keeps the rotation of the preview; it used to turn with your character's facing.",
                "Movement: moving to, or around, a player works also on clients where that player is hidden.",
                "Picking in the world: Esc cancels it without opening the game menu.",
                "Lines and markers drawn in the world have a dark outline, easier to see on bright ground.",
            ],
            Removed: []),
        new("1.15.0.295", "2026-12-27",
            Added: [
                "Bars: use your own images as button icons. In the bar editor, Custom image... > Add image... takes a png, jpg, bmp, gif, webp or tif file; one from another folder is copied to the plugin's icons folder. Clients with a separate config folder need the images copied there too.",
                "Bars: importing from QoL Bar brings its custom icons along. For an export string this is optional, because the string has only their numbers, not the images; the summary lists the ones to add by hand.",
            ],
            Changed: [
                "Bars: the game's icon 0 can be used as an icon; picking it used to leave a text button. Use the X next to the icon to remove it.",
            ],
            Removed: []),
        new("1.15.0.294", "2026-12-26",
            Added: [
                "Bars: show or hide the bars with /mop bars on|off|toggle, or a single one with /mop bars off \"My Bar\" (the exact name). It applies to this client only and is not saved: use /mopbr for every client, or add it to your login macro. The Bars page tells you when bars are hidden this way, with a Show all button.",
            ],
            Changed: [
                "Commands: quotes are needed only for a value with spaces, so /mop performance on nameplates works without them.",
            ],
            Removed: []),
        new("1.15.0.292", "2026-12-23",
            Added: [
                "Performance: while playing an instrument, use the chat's right-click menus, change target and see nameplates. Choose them in Settings > Multibox or with /mop performance on; they apply to this client only and are not saved, so add the command to your login macro to always have them.",
                "Shop Mirror: what you buy at an NPC shop is bought by the other clients too (/mop shopmirror on, on the client that leads).",
                "Fixed Weather: keeps the time and weather you choose on screen (Settings > Optimizations or /mop weather on).",
                "Target overlay: when you target an NPC, buttons to make every client interact with it or move to it (Settings > Overlays).",
                "Server info bar: click the MoP entry for quick on / off buttons (turn it on in Settings > Interface).",
                "Remote Control: public board, a page with the buttons you choose that anyone with the link can press, without the token.",
                "Teleport page: data center travel through Lifestream.",
                "Seasonal animations behind the plugin windows (Settings > Interface).",
                "Peer Monitor: FPS of each client.",
                "Settings > General: button to send your settings to the other local clients right away, even with client sync off.",
            ],
            Changed: [
                "VFX block list: Blocked and Recorder tabs with search. The recorder also shows the effects already in the list, marked as Blocked, and one button adds or removes the performance music notes.",
                "Keyboard broadcast: pick the ignored keys on an on-screen keyboard.",
                "Macros: chat commands are sent one per frame, so the game no longer drops one of two commands in a row.",
                "Auto login: also recovers from more types of disconnect.",
                "Bars: position kept relative to the game window, background and button colors and opacity.",
            ],
            Removed: []),
        new("1.15.0.279", "2026-12-13",
            Added: [
                "Bars: bars of buttons on screen, the same on every client. Each bar has a condition that picks the clients where it shows; buttons can have icons, run commands in cycle, open submenus or be spacers. Open the Bars page with /mop bars; right-click a button on a bar to edit it.",
                "Bars: import your QoL Bar bars (the summary after the import lists what could not be converted).",
                "Auto Formation: shapes generated on the fly around an anchor (you, your target, your focus target, a character or a fixed position), or a saved formation, with a preview and the choice of who goes where (group order or least walking).",
                "Peer Monitor: every client's job, party and zone, with a Refresh button.",
                "Unlocks per client: mounts, minions, emotes... lists show only what every online client has unlocked, the tooltip names the clients missing an item, and Sync reads them again on every client.",
                "Broadcast execution queue: macros sent to every client wait in a queue instead of interrupting each other; the macro queue window shows and controls it.",
                "Auto login: logs in again after a connection error, and retries when the lobby does not start.",
                "XIVLauncher: extra launch arguments per account.",
                "Characters: add the targeted player, and an All row to toggle a whole column.",
                "Plugins page: Open button to open a plugin's main window on this client.",
                "Help is now two pages, Slash Commands and Macro Commands, with a Try it button."
            ],
            Changed: [
                "Game Settings Profiles: edit a profile in the game's own configuration and then save (or cancel to get your settings back), keys grouped by category with a default selection, and apply on this client only or on every client.",
                "Window Layout editor redone: layout generator, monitor-aware preview, identify overlay and undo / redo.",
                "Macro editor: three zones with resizable, collapsible sidebars; assignments and tags picked from multi-select lists.",
                "Macro windows: selection by macro, import preview, backups and batch preview.",
                "Character groups: one table with every character to check members and set their order.",
                "Settings: sidebar grouped in General, Multibox and Automation; searchable theme selector.",
                "Delete buttons and other destructive actions are disabled until you hold CTRL.",
                "Clients share their state only on login, on change and on logout instead of every 5 seconds.",
            ],
            Removed: []),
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
