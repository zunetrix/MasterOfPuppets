using Dalamud.Plugin.Services;

using MasterOfPuppets.Camera;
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
    public static IServiceCollection AddMasterOfPuppets(this IServiceCollection services, Configuration config, Plugin plugin) {
        services.AddSingleton(config);

        // UI infrastructure
        services.AddSingleton(_ => new FileDialogService());
        services.AddSingleton(_ => new WindowManager(Plugin.Name, plugin.Config) {
            DrawCondition = () => DalamudApi.PlayerState.IsLoaded,
        });
        services.AddSingleton<IUiNavigator, UiNavigator>();

        // IPC, chat and macros
        services.AddSingleton(sp => new IpcProvider(
            sp.GetRequiredService<Configuration>(),
            IpcTransportFactory.CreateForHost("MasterOfPuppets.IPC", sp.GetRequiredService<IPluginLog>())));
        services.AddSingleton<ConfigSync>();
        services.AddIpcHandler<ActionIpcHandler>();
        services.AddIpcHandler<CharacterDataIpcHandler>();
        services.AddIpcHandler<ConfigIpcHandler>();
        services.AddIpcHandler<FollowIpcHandler>();
        services.AddIpcHandler<FormationIpcHandler>();
        services.AddIpcHandler<GameExitIpcHandler>();
        services.AddIpcHandler<GameIpcHandler>();
        services.AddIpcHandler<GameSettingsIpcHandler>();
        services.AddIpcHandler<GearsetIpcHandler>();
        services.AddIpcHandler<InstancesIpcHandler>();
        services.AddIpcHandler<KeyboardIpcHandler>();
        services.AddIpcHandler<MacroIpcHandler>();
        services.AddIpcHandler<MovementIpcHandler>();
        services.AddIpcHandler<PartyIpcHandler>();
        services.AddIpcHandler<PluginsIpcHandler>();
        services.AddIpcHandler<RidePillionIpcHandler>();
        services.AddIpcHandler<TargetIpcHandler>();
        services.AddIpcHandler<TeleportIpcHandler>();
        services.AddIpcHandler<TextCommandIpcHandler>();
        services.AddIpcHandler<UnlockedStateIpcHandler>();
        services.AddIpcHandler<WindowIpcHandler>();
        services.AddIpcHandler<WindowLayoutIpcHandler>();
        services.AddSingleton<ChatWatcher>();
        services.AddSingleton<ItemMover>();
        services.AddSingleton<MacroManager>();
        services.AddSingleton<FormationManager>();
        services.AddSingleton<MacroHandler>();
        services.AddSingleton(sp => new PluginCommandManager(plugin, sp.GetServices<ISubcommandGroup>()));
        // "/mop help" lists the groups in this order
        services.AddSubcommandGroup(_ => new UiCommands(plugin));
        services.AddSubcommandGroup(_ => new MacroCommands(plugin));
        services.AddSubcommandGroup(_ => new TargetCommands(plugin));
        services.AddSubcommandGroup(_ => new PartyCommands(plugin));
        services.AddSubcommandGroup(_ => new MovementCommands(plugin));
        services.AddSubcommandGroup<GearCommands>();
        services.AddSubcommandGroup<TravelCommands>();
        services.AddSubcommandGroup(_ => new SystemCommands(plugin));
        services.AddSingleton<CompletionIndex>();

        // Movement and game
        services.AddSingleton<FollowPath>();
        services.AddSingleton<MovementManager>();
        services.AddSingleton<SimpleInputMovement>();
        services.AddSingleton<FormationTrackingSession>();
        services.AddSingleton<FormationLocalMovementExecutor>();
        services.AddSingleton<MovementControl>();
        services.AddSingleton<GameDoorManager>();
        services.AddSingleton<ResidentialTeleportManager>();
        services.AddSingleton<WorldTravelManager>();
        services.AddSingleton<AethernetMapPreview>();
        services.AddSingleton<AethernetTeleportManager>();
        services.AddSingleton<GameRepairManager>();
        services.AddSingleton<GameCameraManager>();
        services.AddSingleton<GameSettingsDebugLog>();
        services.AddSingleton<XivLauncherManager>();
        services.AddSingleton<MultiboxManager>();
        services.AddSingleton<GameRenderManager>();
        services.AddSingleton<GameVfxManager>();
        services.AddSingleton<GameWindowManager>();
        services.AddSingleton<KeyboardBroadcastManager>();
        services.AddSingleton<AutoLoginManager>();
        services.AddSingleton<DisconnectRecoveryManager>();
        services.AddSingleton<ServerBarProvider>();
        services.AddSingleton<GameDialogAutoAcceptTicker>();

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
