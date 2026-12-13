using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Interface;

using MasterOfPuppets.Actions;

using Microsoft.Extensions.DependencyInjection;

namespace MasterOfPuppets;

/// <summary>Page ids of the main window, for <see cref="WindowManager.OpenPage"/> / <see cref="WindowManager.TogglePage"/>.</summary>
public static class Pages {
    public const string Macros = "Macros";
    public const string Bars = "Bars";
    public const string Commands = "Commands";
    public const string Teleport = "Teleport";
    public const string Emotes = "Emotes";
    public const string Mounts = "Mounts";
    public const string Minions = "Minions";
    public const string Facewear = "Facewear";
    public const string FashionAccessories = "FashionAccessories";
    public const string Items = "Items";
    public const string GearSets = "GearSets";
    public const string Characters = "Characters";
    public const string Formation = "Formation";
    public const string WindowLayout = "WindowLayout";
    public const string GameSettings = "GameSettings";
    public const string PeerMonitor = "PeerMonitor";
    public const string XivLauncher = "XivLauncher";
    public const string Plugins = "Plugins";
    public const string Settings = "Settings";
    public const string SlashCommands = "SlashCommands";
    /// <summary>Macro Commands page (id kept from the former Help page so saved menu order and detach state carry over).</summary>
    public const string Help = "Help";
}

/// <summary>A main window page: menu entry plus how to create it.</summary>
/// <param name="WindowSize">Initial size (unscaled) of its own window when detached.</param>
internal record MainMenuItemDef(
    string Id,
    string Label,
    FontAwesomeIcon Icon,
    Func<IServiceProvider, Widget> Create,
    Vector2? WindowSize = null
);

internal static class MainMenuRegistry {
    /// <summary>The page is created on first show, with its services from the container.</summary>
    private static Func<IServiceProvider, Widget> Page<T>() where T : Widget =>
        services => ActivatorUtilities.CreateInstance<T>(services);

    public static readonly IReadOnlyList<MainMenuItemDef> AllItems = [
        new(Pages.Macros, "Macros", FontAwesomeIcon.Scroll, Page<MacrosWidget>(), new(600, 400)),
        new(Pages.Bars, "Bars", FontAwesomeIcon.GripLines, Page<BarsWidget>(), new(700, 400)),
        new(Pages.Commands, "Commands", FontAwesomeIcon.GripHorizontal, Page<CommandsWidget>()),
        new(Pages.Teleport, "Teleport", FontAwesomeIcon.MapMarkerAlt, Page<TeleportWidget>()),
        new(Pages.Emotes, "Emotes", FontAwesomeIcon.SmileWink, Page<EmotesWidget>()),
        new(Pages.Mounts, "Mounts", FontAwesomeIcon.Horse, Page<MountsWidget>()),
        new(Pages.Minions, "Minions", FontAwesomeIcon.Cat, Page<MinionsWidget>()),
        new(Pages.Facewear, "Facewear", FontAwesomeIcon.Glasses, Page<FacewearWidget>()),
        new(Pages.FashionAccessories, "Fashion Accessories", FontAwesomeIcon.Umbrella, Page<FashionAccessoriesWidget>()),
        new(Pages.Items, "Items", FontAwesomeIcon.ShoppingBag, Page<ItemsWidget>()),
        new(Pages.GearSets, "Gear Sets", FontAwesomeIcon.Tshirt, Page<GearSetWidget>()),
        new(Pages.Characters, "Characters", FontAwesomeIcon.Users, Page<CharactersWidget>(), new(450, 400)),
        new(Pages.Formation, "Formation", FontAwesomeIcon.ArrowsDownToPeople, Page<FormationWidget>(), new(960, 620)),
        new(Pages.WindowLayout, "Windows Layout", FontAwesomeIcon.Display, Page<WindowLayoutWidget>(), new(960, 620)),
        new(Pages.GameSettings, "Game Settings Profile", FontAwesomeIcon.SlidersH, Page<GameSettingsWidget>(), new(820, 580)),
        new(Pages.PeerMonitor, "Peer Monitor", FontAwesomeIcon.UsersViewfinder, Page<PeerMonitorWidget>(), new(620, 300)),
        new(Pages.XivLauncher, "XIV Launcher", FontAwesomeIcon.Rocket, Page<XivLauncherWidget>(), new(780, 560)),
        new(Pages.Plugins, "Plugins", FontAwesomeIcon.PuzzlePiece, Page<DalamudPluginsWidget>()),
        new(Pages.Settings, "Settings", FontAwesomeIcon.Cog, Page<SettingsWidget>(), new(650, 500)),
        new(Pages.SlashCommands, "Slash Commands", FontAwesomeIcon.Terminal, Page<SlashCommandsWidget>(), new(750, 500)),
        new(Pages.Help, "Macro Commands", FontAwesomeIcon.BookOpen, Page<MacroCommandsWidget>(), new(750, 500)),
    ];

    private static readonly Dictionary<string, MainMenuItemDef> _itemsById =
        AllItems.ToDictionary(i => i.Id, StringComparer.OrdinalIgnoreCase);

    public static bool TryGetDef(string id, out MainMenuItemDef def) =>
        _itemsById.TryGetValue(id, out def!);

    public static List<MainMenuItemConfig> CreateDefaultConfigList() =>
        AllItems.Select(item => new MainMenuItemConfig { Id = item.Id, Enabled = true }).ToList();
}
