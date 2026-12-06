using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Interface;

using MasterOfPuppets.Actions;

namespace MasterOfPuppets;

/// <summary>Page ids of the main window, for <see cref="WindowManager.OpenPage"/> / <see cref="WindowManager.TogglePage"/>.</summary>
public static class Pages {
    public const string Macros = "Macros";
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
    public const string Help = "Help";
}

/// <summary>A main window page: menu entry plus how to create it.</summary>
/// <param name="WindowSize">Initial size (unscaled) of its own window when detached.</param>
internal record MainMenuItemDef(
    string Id,
    string Label,
    FontAwesomeIcon Icon,
    Func<Plugin, WindowManager, Widget> Create,
    Vector2? WindowSize = null
);

internal static class MainMenuRegistry {
    public static readonly IReadOnlyList<MainMenuItemDef> AllItems = [
        new(Pages.Macros, "Macros", FontAwesomeIcon.Scroll, (p, w) => new MacrosWidget(p, w), new(600, 400)),
        new(Pages.Commands, "Commands", FontAwesomeIcon.Terminal, (p, _) => new CommandsWidget(p)),
        new(Pages.Teleport, "Teleport", FontAwesomeIcon.MapMarkerAlt, (p, _) => new TeleportWidget(p)),
        new(Pages.Emotes, "Emotes", FontAwesomeIcon.SmileWink, (p, _) => new EmotesWidget(p.IpcProvider, p.Config, p.ConfigSync)),
        new(Pages.Mounts, "Mounts", FontAwesomeIcon.Horse, (p, _) => new MountsWidget(p.IpcProvider, p.Config, p.ConfigSync)),
        new(Pages.Minions, "Minions", FontAwesomeIcon.Cat, (p, _) => new MinionsWidget(p.IpcProvider, p.Config, p.ConfigSync)),
        new(Pages.Facewear, "Facewear", FontAwesomeIcon.Glasses, (p, _) => new FacewearWidget(p.IpcProvider, p.Config, p.ConfigSync)),
        new(Pages.FashionAccessories, "Fashion Accessories", FontAwesomeIcon.Umbrella, (p, _) => new FashionAccessoriesWidget(p.IpcProvider, p.Config, p.ConfigSync)),
        new(Pages.Items, "Items", FontAwesomeIcon.ShoppingBag, (p, _) => new ItemsWidget(p.IpcProvider, p.Config, p.ConfigSync)),
        new(Pages.GearSets, "Gear Sets", FontAwesomeIcon.Tshirt, (p, _) => new GearSetWidget(p)),
        new(Pages.Characters, "Characters", FontAwesomeIcon.Users, (p, _) => new CharactersWidget(p), new(450, 400)),
        new(Pages.Formation, "Formation", FontAwesomeIcon.ArrowsDownToPeople, (p, _) => new FormationWidget(p), new(960, 620)),
        new(Pages.WindowLayout, "Windows Layout", FontAwesomeIcon.Display, (p, _) => new WindowLayoutWidget(p), new(960, 620)),
        new(Pages.GameSettings, "Game Settings Profile", FontAwesomeIcon.SlidersH, (p, _) => new GameSettingsWidget(p), new(820, 580)),
        new(Pages.PeerMonitor, "Peer Monitor", FontAwesomeIcon.UsersViewfinder, (p, _) => new PeerMonitorWidget(p), new(620, 300)),
        new(Pages.XivLauncher, "XIV Launcher", FontAwesomeIcon.Rocket, (p, _) => new XivLauncherWidget(p), new(780, 560)),
        new(Pages.Plugins, "Plugins", FontAwesomeIcon.PuzzlePiece, (p, _) => new DalamudPluginsWidget(p.IpcProvider)),
        new(Pages.Settings, "Settings", FontAwesomeIcon.Cog, (p, _) => new SettingsWidget(p), new(650, 500)),
        new(Pages.Help, "Help", FontAwesomeIcon.QuestionCircle, (p, _) => new HelpWidget(p), new(550, 450)),
    ];

    private static readonly Dictionary<string, MainMenuItemDef> _itemsById =
        AllItems.ToDictionary(i => i.Id, StringComparer.OrdinalIgnoreCase);

    public static bool TryGetDef(string id, out MainMenuItemDef def) =>
        _itemsById.TryGetValue(id, out def!);

    public static List<MainMenuItemConfig> CreateDefaultConfigList() =>
        AllItems.Select(item => new MainMenuItemConfig { Id = item.Id, Enabled = true }).ToList();
}
