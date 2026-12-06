using System.Linq;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Ipc;
using MasterOfPuppets.Movement;

namespace MasterOfPuppets;

/// <summary>/mop subcommands: Movement, facing, follow and formations.</summary>
[AutoConstruct]
internal sealed partial class MovementCommands : ISubcommandGroup {
    private readonly IpcProvider _ipcProvider;
    private readonly MovementManager _movementManager;
    private readonly SimpleInputMovement _simpleInputMovement;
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
                * This is a plugin command (works only on local clients)
                Enables follow mode.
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
                * This is a plugin command (works only on local clients)
                Disables follow mode.
                """
            });

        r.Add("move", ctx => {
            if (!ctx.TryVector3(1, out var position)) {
                ctx.Fail(ctx[1]);
                return;
            }
            var player = DalamudApi.ObjectTable.LocalPlayer;
            if (player == null) return;
            Angle? facing = ctx.TryFloat(2, out var degrees) ? degrees.Degrees() : null;
            _movementManager.MoveTo(position, player.Position, facing);
        })
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Movement,
                TextCommand = "/mop move \"X Y Z\"",
                SuggestionCommand = "/mop move \"0 0 0\"",
                Example = """
                /mop move "0 0 4"
                /mop move "4 0 0"
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Moves to a position relative to your current position (the origin).
                X: +left / -right
                Y: +fly up / -fly down (not currently active)
                Z: +forward / -back
                """
            });

        r.Add("moveinput", ctx => {
            if (!ctx.TryVector3(1, out var offset)) {
                ctx.Fail(ctx[1]);
                return;
            }
            var player = DalamudApi.ObjectTable.LocalPlayer;
            if (player == null) return;
            _simpleInputMovement.MoveTo(player.Position + offset);
        })
            .Requires(1)
            .WithUsage("/mop moveinput \"X Y Z\"")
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
                * This is a plugin command (works only on local clients)
                Stops all movements
                """
            });

        r.Add("movetotarget", _ => _movementManager.MoveToTarget())
            .Alias("mtt")
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Movement,
                TextCommand = "/mop movetotarget",
                SuggestionCommand = "/mop movetotarget",
                Example = """
                /mop movetotarget

                Alias:
                /mop mtt
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Moves to target position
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
                * This is a plugin command (works only on local clients)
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
                * This is a plugin command (works only on local clients)
                Moves to the position of the given character.
                Also works with NPCs, minions, etc.
                """
            });

        r.Add("movetomytarget", _ => _ipcProvider.ExecuteMoveToMyTarget())
            .Alias("mtmt")
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Movement,
                TextCommand = "/mop movetomytarget",
                SuggestionCommand = "/mop movetomytarget",
                Example = """
                /mop movetomytarget

                Alias:
                /mop mtmt
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Broadcasts to all local clients (except yourself) to move to your current target's position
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
                * This is a plugin command (works only on local clients)
                Switch walking mode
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
            _ipcProvider.ExecuteFormation(ctx[1], anchor.Anchor, anchor.MovementMode);
        })
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                TextCommand = "/mop formation \"Formation Name\" [self|target|ftarget] [continuous|precise|natural]",
                SuggestionCommand = "/mop formation ",
                Example = """
                /mop formation "My Formation"
                /mop formation "My Formation" target
                /mop formation "My Formation" ftarget
                /mop formation "My Formation" precise
                /mop formation "My Formation" target precise
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Broadcasts formation execution to all local clients.
                Each client moves to the formation point assigned to it (by its cids or group).
                Add target to place your assigned formation point at your current target.
                Point 1 is the anchor/origin: assign it to pin the anchor to that character, or
                leave it unassigned to anchor on self/target/focus target.
                Default: precise. continuous gives smoother loops. natural keeps the walk/run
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
                * This is a plugin command (works only on local clients)
                Toggle formation window
                """
            });
    }
}
