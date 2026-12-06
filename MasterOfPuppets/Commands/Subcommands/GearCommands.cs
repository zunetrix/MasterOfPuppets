using System;
using System.Collections.Generic;

namespace MasterOfPuppets;

/// <summary>/mop subcommands: Gear sets, equipment and items.</summary>
internal sealed class GearCommands : ISubcommandGroup {
    private readonly Plugin _plugin;

    public GearCommands(Plugin plugin) {
        _plugin = plugin;
    }

    public void Register(SubcommandRegistry r) => Register(r, _plugin);

    private static void Register(SubcommandRegistry r, Plugin plugin) {
        r.Add("gs", ctx => {
            if (!ctx.TryInt(1, out var gearset) || gearset is <= 0 or > 100) {
                ctx.Fail();
                return;
            }
            GearsetManager.ChangeGearset(plugin.ItemMover, gearset - 1);
        })
            .Requires(1)
            .WithUsage("/mop gs <1-100>")
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                TextCommand = "/mop gs <gearset number>",
                SuggestionCommand = "/mop gs",
                Example = """
                /mop gs 1
                /mop gs 5

                Broadcast:
                /mopbr /mop gs 5
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Equips a gearset using inventory items. It first moves the gearset's items from
                inventory to the armoury, then equips the gearset. It prefers an empty armoury slot;
                if none is free it uses the first slot and swaps that item back into inventory.
                """
            });

        r.Add("movegearsets", ctx => {
            var indices = new List<int>();
            foreach (var part in ctx[1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
                if (int.TryParse(part, out var n) && n is >= 1 and <= 100)
                    indices.Add(n - 1);
            }
            if (indices.Count == 0) {
                ctx.Error("Invalid gearset numbers (1-100)");
                return;
            }
            GearsetManager.MoveGearsetsToArmoury(plugin.ItemMover, indices);
        })
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                TextCommand = "/mop movegearsets <gearset1,gearset2,...>",
                SuggestionCommand = "/mop movegearsets ",
                Example = """
                /mop movegearsets 12,13,14

                Broadcast:
                /mopbr /mop movegearsets 12,13,14
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Moves items from the specified gearsets (comma-separated, 1-based) that are in
                inventory bags up to the armoury chest. It does not equip any gearset.
                """
            });

        r.Add("swapgearsets", ctx => {
            var parts = ctx[1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length != 2) {
                ctx.Fail("expected 2 gearset numbers");
                return;
            }
            if (!int.TryParse(parts[0], out var first) || !int.TryParse(parts[1], out var second)
                || first is < 1 or > 100 || second is < 1 or > 100) {
                ctx.Error("Invalid gearset numbers. Expected values between 1 and 100");
                return;
            }
            GearsetManager.SwapGearsets(plugin.ItemMover, first - 1, second - 1);
        })
            .Requires(1)
            .WithUsage("/mop swapgearsets <gearset1,gearset2>")
            .Doc(MopActionSubCategory.None, "Swaps the positions of two gear sets (1-100).");

        r.Add("equip", ctx => GearsetManager.EquipItem(plugin.ItemMover, ctx.Rest(1)))
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                TextCommand = "/mop equip <itemId|\"Item Name\">",
                SuggestionCommand = "/mop equip ",
                Example = """
                /mop equip 41763
                /mop equip "Weathered Cohort Helm"

                Broadcast:
                /mopbr /mop equip "Weathered Cohort Helm"
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Equips a single item by item id or exact name. The item is searched in the
                armoury chest first, then in the inventory bags. Rings go to the empty ring slot
                if there is one, otherwise replace the right ring.
                """
            });

        r.Add("unequipall", _ => GearsetManager.UnequipAll(plugin.ItemMover))
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                TextCommand = "/mop unequipall",
                SuggestionCommand = "/mop unequipall",
                Example = """
                /mop unequipall

                Broadcast:
                /mopbr /mop unequipall
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Moves every equipped item to the armoury chest one at a time, except
                Main Hand, Off Hand and Soul Crystal.
                """
            });

        r.Add("facewearoff", _ => GameActionManager.UnequipGlasses())
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.None,
                TextCommand = "/mop facewearoff",
                SuggestionCommand = "/mop facewearoff",
                Example = """
                /mop facewearoff

                Broadcast:
                /mopbr /mop facewearoff
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Unequip facewear (glasses)
                """
            });

        r.Add("item", ctx => {
            if (uint.TryParse(ctx[1], out var itemId))
                GameActionManager.UseItem(itemId);
            else
                GameActionManager.UseItem(ctx[1]);
        })
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                TextCommand = "/mop item <item id> | \"Item Name\"",
                SuggestionCommand = "/mop item ",
                Example = """
                /mop item "Heavenscracker"

                /mop item 12042

                /mop item "Realm Reborn Red"

                /mop item 8214
                /mopbr /mop item "Heavenscracker"
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Use items like fireworks, prisms etc
                """
            });

        r.Add("repair", _ => GameRepairManager.RepairAtNearestMender(plugin))
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                TextCommand = "/mop repair",
                SuggestionCommand = "/mop repair",
                Example = """
                /mop repair

                Broadcast:
                /mopbr /mop repair
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Repairs all equipped gear at a mender NPC: uses the current target if it is a mender,
                otherwise the nearest mender within 10 yalms. Dismounts, targets and walks to the NPC,
                picks the repair option, clicks Repair All and confirms.
                Does nothing when no equipped item is damaged.
                """
            });
    }
}
