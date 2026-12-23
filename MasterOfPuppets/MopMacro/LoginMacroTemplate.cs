using System.Collections.Generic;
using System.Linq;

namespace MasterOfPuppets;

/// <summary>
/// Starting point for the login macro: the main client keeps its normal settings, the other clients switch to
/// the lowest settings to save resources. Lines that need something the user creates first (settings profiles,
/// window layout) and optional ones are commented out with what to do.
/// </summary>
internal static class LoginMacroTemplate {
    public const string OtherClientsGroupName = "Alts";

    private const string MainClientActions = """
        # Main client: normal settings
        # 1. Create a Game Settings Profile named "normal-graphics" (Game Settings Profile page), then remove the # below
        # /mop settingsprofile "normal-graphics"
        /mop sound on
        /mop vfxlist on
        # Chat menus, target and nameplates while playing an instrument: remove the # below to turn them on
        # /mop performance on
        # 2. Create a window layout (Windows Layout page), put its name below and remove the #
        # /mop layout "bard-window-layout"
        /mop getleader
        /pvis HidePlayer off
        """;

    private const string OtherClientsActions = """
        # Other clients: lowest settings to save resources
        # 1. Create a Game Settings Profile named "low-graphics" with the lowest settings, then remove the # below
        # /mop settingsprofile "low-graphics"
        /mop sound off
        # 2. Same window layout as the main client: put its name below and remove the #
        # /mop layout "bard-window-layout"
        /mop renderhack on
        /mop vfxhack on
        /pvis HidePlayer on
        """;

    /// <summary>
    /// Builds the template: command 1 for <paramref name="mainCid"/>, command 2 for the <see cref="OtherClientsGroupName"/> group.
    /// The group is created with every other character when it does not exist; an existing group is left as it is.
    /// </summary>
    public static Macro Create(Configuration config, ulong mainCid) {
        if (!config.CidsGroups.Any(g => g.Name == OtherClientsGroupName)) {
            config.CidsGroups.Add(new CidGroup {
                Name = OtherClientsGroupName,
                Cids = config.Characters.Select(c => c.Cid).Where(cid => cid != mainCid).ToList(),
            });
        }

        return new Macro {
            Name = Configuration.OnLoginMacroName,
            Commands = new List<Command> {
                new() { Cids = [mainCid], Actions = MainClientActions },
                new() { GroupIds = [OtherClientsGroupName], Actions = OtherClientsActions },
            },
        };
    }
}
