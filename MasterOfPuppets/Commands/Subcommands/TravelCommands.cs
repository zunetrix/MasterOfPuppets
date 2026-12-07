using MasterOfPuppets.Ipc;

namespace MasterOfPuppets;

/// <summary>/mop subcommands: Housing, estates, wards, worlds and aethernet.</summary>
[AutoConstruct]
internal sealed partial class TravelCommands : ISubcommandGroup {
    private readonly IpcProvider _ipcProvider;
    private readonly GameDoorManager _doors;
    private readonly ResidentialTeleportManager _residential;
    private readonly WorldTravelManager _worldTravel;
    private readonly AethernetTeleportManager _aethernet;

    public void Register(SubcommandRegistry r) {
        r.Add("enterhouse", _ => _doors.InteractWithNearestHouseEntrance())
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.HousingAndTravel,
                TextCommand = "/mop enterhouse",
                SuggestionCommand = "/mop enterhouse",
                Example = """
                /mop enterhouse

                Broadcast:
                /mopbr /mop enterhouse
                """,
                Notes = """
                Walks to the nearest house entrance (dismounting if needed), interacts and confirms entry.
                """
            });

        r.Add("exithouse", _ => _doors.InteractWithNearestHouseExit())
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.HousingAndTravel,
                TextCommand = "/mop exithouse",
                SuggestionCommand = "/mop exithouse",
                Example = """
                /mop exithouse

                Broadcast:
                /mopbr /mop exithouse
                """,
                Notes = """
                Interacts with the nearest house exit and confirms.
                If the exit is not in range, moves to the front door first.
                """
            });

        r.Add("exitinn", _ => _doors.InteractWithNearestInnExit())
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.HousingAndTravel,
                TextCommand = "/mop exitinn",
                SuggestionCommand = "/mop exitinn",
                Example = """
                /mop exitinn

                Broadcast:
                /mopbr /mop exitinn
                """,
                Notes = """
                Walks to the Inn Room exit door (Limsa, Gridania, Ul'dah), interacts and confirms.
                """
            });

        r.Add("movefrontdoor", _ => GameDoorManager.MoveToFrontDoor())
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.HousingAndTravel,
                TextCommand = "/mop movefrontdoor",
                SuggestionCommand = "/mop movefrontdoor",
                Example = """
                /mop movefrontdoor

                Broadcast:
                /mopbr /mop movefrontdoor
                """,
                Notes = """
                Teleports to the estate front door via the housing menu (/housing).
                Must be inside a house.
                """
            });

        r.Add("estate", ctx => EstateTeleportManager.TeleportToEstate(ctx[1], ctx[2]))
            .Requires(2)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.HousingAndTravel,
                TextCommand = "/mop estate \"<Friend Name>\" <fc|pe|ap>",
                SuggestionCommand = "/mop estate ",
                Example = """
                Teleport to Apartments:
                /mop estate "Character Name" ap

                Teleport to Free Company:
                /mop estate "Character Name" fc

                Teleport to Private Estate:
                /mop estate "Character Name" pe

                Broadcast:
                /mopbr /mop estate "Character Name" ap
                """,
                Notes = """
                Teleports to a friend's estate.
                Friend name supports partial match (case-insensitive).
                Options:
                    fc - Free Company Estate
                    pe - Private Estate
                    ap - Apartments
                """
            });

        r.Add("ward", ctx => {
            if (!ctx.TryInt(1, out var ward) || ward is < 1 or > 30) {
                ctx.Fail();
                return;
            }
            _residential.TeleportToWard(ward);
        })
            .Alias("residentialtravel", "rt")
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.HousingAndTravel,
                TextCommand = "/mop ward <1-30>",
                SuggestionCommand = "/mop ward ",
                Example = """
                /mop ward 1
                /mop ward 15

                Broadcast:
                /mopbr /mop ward 5
                """,
                Notes = """
                Teleports this client to the residential ward (1-30) of the current city via the aetheryte menu.
                Requires the character to be near a main-city aetheryte.
                Use /mopbr to send every local client.
                """
            });

        r.Add("world", ctx => _worldTravel.TravelToWorld(ctx[1]))
            .Alias("worldtravel", "wt")
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.HousingAndTravel,
                TextCommand = "/mop world <WorldName>",
                SuggestionCommand = "/mop world ",
                Example = """
                /mop world Excalibur
                /mop world Goblin

                Broadcast:
                /mopbr /mop world Excalibur
                """,
                Notes = """
                Travels this client to the world via the aetheryte "Visit Another World Server" menu.
                Leaves the party first. Requires the character to be near a main-city aetheryte.
                The world must be in the same data center; partial names work ("tonb" -> Tonberry).
                Use /mopbr to send every local client.
                """
            });

        r.Add("aethernet", ctx => _aethernet.TeleportToAethernet(ctx[1]))
            .Alias("aethernettravel", "at")
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.HousingAndTravel,
                TextCommand = "/mop aethernet \"Destination\"",
                SuggestionCommand = "/mop aethernet ",
                Example = """
                /mop aethernet "The Aftcastle"
                /mop aethernet "Arcanists' Guild"

                Broadcast:
                /mopbr /mop aethernet "The Aftcastle"
                """,
                Notes = """
                Teleports to the specified aethernet destination of the current city via the aetheryte menu.
                Destination name uses the client language and supports partial match (case-insensitive).
                Requires the player to be near an aetheryte or aethernet shard of the same city.
                """
            });

        r.Add("mapflag", _ => _ipcProvider.BroadcastMyFlagMapMarker())
            .WithUsage("/mop mapflag")
            .Doc(MopActionSubCategory.HousingAndTravel, "Sends your current map flag to all local clients.");
    }
}
