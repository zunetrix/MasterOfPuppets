using System.Linq;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Ipc;
using MasterOfPuppets.Movement;
using MasterOfPuppets.Util;

namespace MasterOfPuppets;

/// <summary>/mop subcommands: Movement, facing, follow and formations.</summary>
[AutoConstruct]
internal sealed partial class MovementCommands : ISubcommandGroup {
    private readonly IpcProvider _ipcProvider;
    private readonly MovementManager _movementManager;
    private readonly FormationMovement _formationMovement;
    private readonly MovementControl _movementControl;
    private readonly IUiNavigator _ui;

    public void Register(SubcommandRegistry r) {
        r.Add("follow", _ => _ipcProvider.Follow(DalamudApi.PlayerState.EntityId))
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Party,
                TextCommand = "/mop follow",
                SuggestionCommand = "/mop follow",
                Example = """
                /mop follow
                """,
                Notes = """
                The other local clients start following this character.
                """
            });

        r.Add("stopfollow", _ => _ipcProvider.StopFollow())
            .Alias("unfollow")
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Party,
                TextCommand = "/mop stopfollow",
                SuggestionCommand = "/mop stopfollow",
                Example = """
                /mop stopfollow
                """,
                Notes = """
                The other local clients stop following.
                """
            });

        r.Add("move", ctx => {
            if (!ArgumentParser.TryParseOffset(ctx.Args, out var position, out var degrees)) {
                ctx.Fail(ctx.Rest(1));
                return;
            }
            var player = DalamudApi.ObjectTable.LocalPlayer;
            if (player == null) return;
            _movementManager.MoveTo(position, player.Position, degrees?.Degrees());
        })
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Movement,
                TextCommand = "/mop move X Y Z [angle]",
                SuggestionCommand = "/mop move 0 0 0",
                Example = """
                /mop move 0 0 4
                /mop move 4 0 0 90
                """,
                Notes = """
                Moves to a position offset from yours. The offset follows the map axes, not where you are facing.
                X: +east / -west
                Y: +up / -down (not currently active)
                Z: +south / -north
                Angle: optional, the direction to face on arrival (0 = south, 90 = east, 180 = north, -90 = west)
                Quotes around X Y Z are optional.
                """
            });

        r.Add("moveinput", ctx => {
            if (!ArgumentParser.TryParseOffset(ctx.Args, out var offset, out _)) {
                ctx.Fail(ctx.Rest(1));
                return;
            }
            var player = DalamudApi.ObjectTable.LocalPlayer;
            if (player == null) return;
            _formationMovement.MoveTo(player.Position + offset);
        })
            .Requires(1)
            .WithUsage("/mop moveinput X Y Z")
            .Doc(MopActionSubCategory.Movement, "Walks with simulated input to a position offset from yours.");

        r.Add("stopmove", _ => _movementControl.StopAllLocal())
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Movement,
                TextCommand = "/mop stopmove",
                SuggestionCommand = "/mop stopmove",
                Example = """
                /mop stopmove
                """,
                Notes = """
                Stops every movement in progress on this client (move, follow, formation).
                """
            });

        r.Add("movetotarget", ctx => { if (TryRangeOption(ctx, out var inRange)) _movementManager.MoveToTarget(inRange); })
            .Alias("mtt")
            .WithUsage("/mop movetotarget [range]")
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Movement,
                TextCommand = "/mop movetotarget",
                SuggestionCommand = "/mop movetotarget",
                Example = """
                /mop movetotarget
                /mop movetotarget range

                Alias:
                /mop mtt
                """,
                Notes = """
                Moves this client to its current target's position.
                range: stops as soon as the target is in interaction range. An aetheryte is always approached this way.
                """
            });

        r.Add("stackonme", _ => _ipcProvider.ExecuteStackOnMe())
            .Alias("som")
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Movement,
                TextCommand = "/mop stackonme",
                SuggestionCommand = "/mop stackonme",
                Example = """
                /mop stackonme

                Alias:
                /mop som
                """,
                Notes = """
                All local clients move to your current position
                """
            });

        r.Add("movetocharacter", ctx => _movementManager.MoveTo(ctx[1]))
            .Alias("mtc")
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Movement,
                TextCommand = "/mop movetocharacter \"Character Name\"",
                SuggestionCommand = "/mop movetocharacter \"\"",
                Example = """
                /mop movetocharacter "Character Name"

                Alias:
                /mop mtc "Character Name"
                """,
                Notes = """
                Moves to the position of the given character.
                Also works with NPCs, minions, etc.
                """
            });

        r.Add("movetomytarget", ctx => { if (TryRangeOption(ctx, out var inRange)) _ipcProvider.ExecuteMoveToMyTarget(inRange); })
            .Alias("mtmt")
            .WithUsage("/mop movetomytarget [range]")
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Movement,
                TextCommand = "/mop movetomytarget",
                SuggestionCommand = "/mop movetomytarget",
                Example = """
                /mop movetomytarget
                /mop movetomytarget range

                Alias:
                /mop mtmt
                """,
                Notes = """
                Broadcasts to all local clients (except yourself) to move to your current target's position
                range: they stop as soon as the target is in interaction range. An aetheryte is always approached this way.
                """
            });

        r.Add("face", ctx => {
            if (!ctx.TryFloat(1, out var degrees)) {
                ctx.Fail();
                return;
            }
            var player = DalamudApi.ObjectTable.LocalPlayer;
            if (player == null) return;
            // subtract: Angle increases counter-clockwise while user-facing degrees are clockwise
            GameFunctions.FaceDirectionDeferred((player.Rotation.Radians() - degrees.Degrees()).Normalized());
        })
            .Requires(1)
            .WithUsage("/mop face <degrees>")
            .Doc(MopActionSubCategory.Movement, "Turns relative to the current facing (degrees, clockwise).");

        r.Add("faceabs", ctx => {
            if (!ctx.TryFloat(1, out var degrees)) {
                ctx.Fail();
                return;
            }
            // user: north = 0, clockwise; game: north = 0, counter-clockwise
            GameFunctions.FaceDirectionDeferred((180f - degrees).Degrees().Normalized());
        })
            .Requires(1)
            .WithUsage("/mop faceabs <degrees>")
            .Doc(MopActionSubCategory.Movement, "Faces an absolute direction (degrees, north = 0, clockwise).");

        r.Add("walk", ctx => ctx.Switch(1, () => MovementManager.SetWalking(true), () => MovementManager.SetWalking(false), () => MovementManager.ToggleWalking()))
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Movement,
                TextCommand = "/mop walk <on|off|toggle>",
                SuggestionCommand = "/mop walk",
                Example = """
                /mop walk on
                /mop walk off
                /mop walk toggle

                Broadcast:
                /mopbr /mop walk on
                """,
                Notes = """
                Turns walk mode on or off on this client (same as the game's walk toggle).
                """
            });

        r.Add("formation", ctx => {
            if (!DalamudApi.ClientState.IsLoggedIn) return;
            if (!ctx.Has(1)) {
                _ui.TogglePage(Pages.Formation);
                return;
            }
            var anchor = FormationAnchorArgumentParser.ParseAnchorAndArrival(ctx.Args.Skip(2), FormationAnchorReference.Self);
            if (anchor.InvalidArgument != null) {
                ctx.Error($"Invalid formation argument: {anchor.InvalidArgument}");
                return;
            }
            FormationMovement.WarnIfObsolete("mop formation", anchor.MovementMode);
            _ipcProvider.ExecuteFormation(ctx[1], anchor.Anchor, anchor.MovementMode);
        })
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Movement,
                TextCommand = "/mop formation \"Formation Name\" [self|target|ftarget] [precise|natural]",
                SuggestionCommand = "/mop formation ",
                Example = """
                /mop formation "My Formation"
                /mop formation "My Formation" target
                /mop formation "My Formation" ftarget
                /mop formation "My Formation" precise
                /mop formation "My Formation" target precise
                """,
                Notes = """
                Broadcasts formation execution to all local clients.
                Each client moves to the formation point assigned to it (by its cids or group).
                Add target to place your assigned formation point at your current target.
                Point 1 is the anchor/origin: assign it to pin the anchor to that character, or
                leave it unassigned to anchor on self/target/focus target.
                Default: precise. natural keeps the walk/run
                toggle as it is while the character tracks the formation live.
                """
            })
            .Doc(new MopAction {
                Category = MopActionCategory.Interface,
                TextCommand = "/mop formation",
                SuggestionCommand = "/mop formation",
                Example = """
                /mop formation
                """,
                Notes = """
                Toggle formation window
                """
            });
    }

    /// <summary>Reads the optional "range" argument; false, with the usage printed, when it is something else.</summary>
    private static bool TryRangeOption(CommandContext ctx, out bool stopInRange) {
        stopInRange = InteractionRange.IsRangeOption(ctx.Get(1));
        if (stopInRange || !ctx.Has(1))
            return true;
        ctx.Fail(ctx[1]);
        return false;
    }
}
