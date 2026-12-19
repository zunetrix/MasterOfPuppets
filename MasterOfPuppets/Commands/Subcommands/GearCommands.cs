using System;
using System.Collections.Generic;

namespace MasterOfPuppets;

/// <summary>/mop subcommands: Gear sets, equipment and items.</summary>
[AutoConstruct]
internal sealed partial class GearCommands : ISubcommandGroup {
    private readonly ItemMover _itemMover;
    private readonly GameRepairManager _repair;
    private readonly NpcPurchaseMirror _shopMirror;

    public void Register(SubcommandRegistry r) {
        r.Add("gs", ctx => {
            if (!ctx.TryInt(1, out var gearset) || gearset is <= 0 or > 100) {
                ctx.Fail();
                return;
            }
            GearsetManager.ChangeGearset(_itemMover, gearset - 1);
        })
            .Requires(1)
            .WithUsage("/mop gs <1-100>")
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.GearAndItems,
                TextCommand = "/mop gs <1-100>",
                SuggestionCommand = "/mop gs",
                Example = """
                /mop gs 1
                /mop gs 5

                Broadcast:
                /mopbr /mop gs 5
                """,
                Notes = """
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
            GearsetManager.MoveGearsetsToArmoury(_itemMover, indices);
        })
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.GearAndItems,
                TextCommand = "/mop movegearsets <gearset1,gearset2,...>",
                SuggestionCommand = "/mop movegearsets ",
                Example = """
                /mop movegearsets 12,13,14

                Broadcast:
                /mopbr /mop movegearsets 12,13,14
                """,
                Notes = """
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
            GearsetManager.SwapGearsets(_itemMover, first - 1, second - 1);
        })
            .Requires(1)
            .WithUsage("/mop swapgearsets <gearset1,gearset2>")
            .Doc(MopActionSubCategory.GearAndItems, "Swaps the positions of two gear sets (1-100) in the gear set list.");

        r.Add("equip", ctx => GearsetManager.EquipItem(_itemMover, ctx.Rest(1)))
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.GearAndItems,
                TextCommand = "/mop equip <itemId|\"Item Name\">",
                SuggestionCommand = "/mop equip ",
                Example = """
                /mop equip 41763
                /mop equip "Weathered Cohort Helm"

                Broadcast:
                /mopbr /mop equip "Weathered Cohort Helm"
                """,
                Notes = """
                Equips a single item by item id or exact name. The item is searched in the
                armoury chest first, then in the inventory bags. Rings go to the empty ring slot
                if there is one, otherwise replace the right ring.
                """
            });

        r.Add("unequipall", _ => GearsetManager.UnequipAll(_itemMover))
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.GearAndItems,
                TextCommand = "/mop unequipall",
                SuggestionCommand = "/mop unequipall",
                Example = """
                /mop unequipall

                Broadcast:
                /mopbr /mop unequipall
                """,
                Notes = """
                Moves every equipped item to the armoury chest one at a time, except
                Main Hand, Off Hand and Soul Crystal.
                """
            });

        r.Add("facewearoff", _ => GameActionManager.UnequipGlasses())
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.GearAndItems,
                TextCommand = "/mop facewearoff",
                SuggestionCommand = "/mop facewearoff",
                Example = """
                /mop facewearoff

                Broadcast:
                /mopbr /mop facewearoff
                """,
                Notes = """
                Removes the equipped facewear (glasses).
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
                SubCategory = MopActionSubCategory.GearAndItems,
                TextCommand = "/mop item <itemId|\"Item Name\">",
                SuggestionCommand = "/mop item ",
                Example = """
                /mop item "Heavenscracker"

                /mop item 12042

                /mop item "Realm Reborn Red"

                /mop item 8214
                /mopbr /mop item "Heavenscracker"
                """,
                Notes = """
                Uses an item by item id or name: fireworks, prisms, potions, etc.
                """
            });

        r.Add("repair", _ => _repair.RepairAtNearestMender())
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.GearAndItems,
                TextCommand = "/mop repair",
                SuggestionCommand = "/mop repair",
                Example = """
                /mop repair

                Broadcast:
                /mopbr /mop repair
                """,
                Notes = """
                Repairs all equipped gear at a mender NPC: uses the current target if it is a mender,
                otherwise the nearest mender within 10 yalms. Dismounts, targets and walks to the NPC,
                picks the repair option, clicks Repair All and confirms.
                Does nothing when no equipped item is damaged.
                """
            });

        r.Add("shopmirror", ctx => ctx.Switch(1, () => _shopMirror.SetEnabled(true), () => _shopMirror.SetEnabled(false), _shopMirror.Toggle))
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.GearAndItems,
                TextCommand = "/mop shopmirror on|off|toggle",
                SuggestionCommand = "/mop shopmirror ",
                Example = """
                /mop shopmirror on
                /mop shopmirror off
                /mop shopmirror toggle
                """,
                Notes = """
                Run it on the client that leads (not broadcast). While on, every item bought at an NPC shop
                is bought by the other clients too. Closing the shop closes it on the other clients.
                """
            });
    }
}
