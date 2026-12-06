using Dalamud.Plugin.Services;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Ipc;
using MasterOfPuppets.Movement;
using MasterOfPuppets.Util.ImGuiExt.AutoComplete;

using Microsoft.Extensions.DependencyInjection;

namespace MasterOfPuppets.Hosting;

internal static class MopServiceCollectionExtensions {
    /// <summary>
    /// Registers the plugin's services.
    /// <para>
    /// Transition: most services still take <see cref="Plugin"/> and read their dependencies from it,
    /// so they are registered through factories and <see cref="Plugin.LoadAsync"/> resolves them in a fixed order.
    /// A service must not resolve another one from its factory unless that one was created earlier in that order.
    /// Later steps replace these factories with real constructor injection.
    /// </para>
    /// <para>The container disposes the services in reverse order of creation.</para>
    /// </summary>
    public static IServiceCollection AddMasterOfPuppets(this IServiceCollection services, Plugin plugin) {
        services.AddSingleton(plugin.Config);

        // UI infrastructure
        services.AddSingleton(_ => new FileDialogService());
        services.AddSingleton(_ => new WindowManager(Plugin.Name, plugin.Config) {
            DrawCondition = () => DalamudApi.PlayerState.IsLoaded,
        });

        // IPC, chat and macros
        services.AddSingleton(sp => new IpcProvider(
            plugin,
            IpcTransportFactory.CreateForHost("MasterOfPuppets.IPC", sp.GetRequiredService<IPluginLog>())));
        services.AddSingleton<ConfigSync>();
        services.AddIpcHandler(_ => new ActionIpcHandler());
        services.AddIpcHandler(sp => new CharacterDataIpcHandler(sp.GetRequiredService<IpcProvider>()));
        services.AddIpcHandler(_ => new ConfigIpcHandler(plugin));
        services.AddIpcHandler(_ => new FollowIpcHandler());
        services.AddIpcHandler(_ => new FormationIpcHandler(plugin));
        services.AddIpcHandler(_ => new GameExitIpcHandler());
        services.AddIpcHandler(_ => new GameIpcHandler(plugin));
        services.AddIpcHandler(_ => new GameSettingsIpcHandler(plugin));
        services.AddIpcHandler(_ => new GearsetIpcHandler(plugin));
        services.AddIpcHandler(sp => new InstancesIpcHandler(sp.GetRequiredService<IpcProvider>()));
        services.AddIpcHandler(_ => new KeyboardIpcHandler(plugin));
        services.AddIpcHandler(_ => new MacroIpcHandler(plugin));
        services.AddIpcHandler(_ => new MovementIpcHandler(plugin));
        services.AddIpcHandler(sp => new PartyIpcHandler(sp.GetRequiredService<IpcProvider>()));
        services.AddIpcHandler(_ => new PluginsIpcHandler());
        services.AddIpcHandler(_ => new RidePillionIpcHandler(plugin));
        services.AddIpcHandler(_ => new TargetIpcHandler());
        services.AddIpcHandler(_ => new TeleportIpcHandler(plugin));
        services.AddIpcHandler(_ => new TextCommandIpcHandler());
        services.AddIpcHandler(sp => new UnlockedStateIpcHandler(sp.GetRequiredService<IpcProvider>()));
        services.AddIpcHandler(_ => new WindowIpcHandler(plugin));
        services.AddIpcHandler(sp => new WindowLayoutIpcHandler(plugin, sp.GetRequiredService<IpcProvider>()));
        services.AddSingleton(_ => new ChatWatcher(plugin));
        services.AddSingleton(_ => new ItemMover(plugin));
        services.AddSingleton(_ => new MacroManager(plugin));
        services.AddSingleton(_ => new FormationManager(plugin));
        services.AddSingleton(_ => new MacroHandler(plugin));
        services.AddSingleton(sp => new PluginCommandManager(plugin, sp.GetServices<ISubcommandGroup>()));
        // "/mop help" lists the groups in this order
        services.AddSubcommandGroup(_ => new UiCommands(plugin));
        services.AddSubcommandGroup(_ => new MacroCommands(plugin));
        services.AddSubcommandGroup(_ => new TargetCommands(plugin));
        services.AddSubcommandGroup(_ => new PartyCommands(plugin));
        services.AddSubcommandGroup(_ => new MovementCommands(plugin));
        services.AddSubcommandGroup(_ => new GearCommands(plugin));
        services.AddSubcommandGroup(_ => new TravelCommands(plugin));
        services.AddSubcommandGroup(_ => new SystemCommands(plugin));
        services.AddSingleton(_ => new CompletionIndex());

        // Movement and game
        services.AddSingleton(_ => new FollowPath(plugin));
        services.AddSingleton(sp => new MovementManager(sp.GetRequiredService<FollowPath>()));
        services.AddSingleton(_ => new SimpleInputMovement());
        services.AddSingleton(_ => new FormationTrackingSession(plugin));
        services.AddSingleton(_ => new MultiboxManager(plugin));
        services.AddSingleton(_ => new GameRenderManager(plugin));
        services.AddSingleton(_ => new GameVfxManager(plugin));
        services.AddSingleton(_ => new GameWindowManager(plugin));
        services.AddSingleton(_ => new KeyboardBroadcastManager(plugin));
        services.AddSingleton(_ => new AutoLoginManager(plugin));
        services.AddSingleton(_ => new DisconnectRecoveryManager(plugin));
        services.AddSingleton(_ => new ServerBarProvider(plugin));
        services.AddSingleton(sp => new GameDialogAutoAcceptTicker(sp.GetRequiredService<Configuration>()));

        // Framework tick, in the order the old Plugin.OnFrameworkUpdate ran them (each skips while logged out)
        services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<FollowPath>());
        services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<MovementManager>());
        services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<FormationTrackingSession>());
        services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<KeyboardBroadcastManager>());
        services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<IpcProvider>());
        services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<GameDialogAutoAcceptTicker>());

        return services;
    }
}
