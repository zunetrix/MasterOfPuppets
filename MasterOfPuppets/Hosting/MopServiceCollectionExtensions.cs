using System;

using Dalamud.Plugin.Services;

using MasterOfPuppets.Camera;
using MasterOfPuppets.Formations;
using MasterOfPuppets.Ipc;
using MasterOfPuppets.Movement;
using MasterOfPuppets.RemoteControl;
using MasterOfPuppets.Util.ImGuiExt.AutoComplete;

using Microsoft.Extensions.DependencyInjection;

using ZuneCommon.Ui.Anim;

namespace MasterOfPuppets.Hosting;

internal static class MopServiceCollectionExtensions {
    /// <summary>
    /// Registers the plugin's services.
    /// <para>
    /// Two services that call each other take one side as <see cref="System.Lazy{T}"/>
    /// (see <see cref="ZuneCommon.Hosting.ServiceCollectionExtensions.AddLazyResolution"/>); neither may use it
    /// from its constructor.
    /// </para>
    /// <para>
    /// <see cref="Plugin.LoadAsync"/> still resolves the services in a fixed order: some start hooks or
    /// subscribe to game events in their constructors. Windows and pages are not registered here: they are
    /// created with <see cref="ActivatorUtilities"/> from these services (see the window manager registration in
    /// <see cref="Plugin"/> and <see cref="MainMenuRegistry"/>).
    /// </para>
    /// <para>The container disposes the services in reverse order of creation.</para>
    /// </summary>
    public static IServiceCollection AddMasterOfPuppets(this IServiceCollection services, Configuration config) {
        services.AddLazyResolution();
        services.AddSingleton(config);

        // UI infrastructure
        services.AddSingleton(_ => new FileDialogService());
        services.AddSingleton(_ => new WindowManager(Plugin.Name, config) {
            DrawCondition = () => DalamudApi.PlayerState.IsLoaded,
        });
        services.AddSingleton<IUiNavigator, UiNavigator>();

        // Party and peer presence (ZuneCommon): event driven, nothing sent while nothing changes
        services.AddPartyService();
        services.AddPeerNetwork(sp => new PeerNetworkOptions {
            Channel = "MasterOfPuppets.Peers",
            LocalInstanceId = IpcMessage.LocalInstanceId,
            IsEnabled = () => config.SyncClients,
            HeartbeatInterval = () => TimeSpan.FromSeconds(Math.Max(0, config.PeerHeartbeatSeconds)),
            // resolved on use: IpcProvider depends on the network
            DataStamp = () => sp.GetRequiredService<IpcProvider>().LocalUnlockStamp,
        });

        // IPC, chat and macros
        services.AddSingleton(sp => new IpcProvider(
            sp.GetRequiredService<Configuration>(),
            IpcTransportFactory.CreateForHost("MasterOfPuppets.IPC", sp.GetRequiredService<IPluginLog>()),
            sp.GetRequiredService<PeerNetwork>()));
        services.AddSingleton<ConfigSync>();
        // Also the backdrop ZuneCommon's sidebars and detached page windows draw.
        services.AddSingleton(_ => {
            var seasonal = new SeasonalAnimator(() => config.SeasonalAnimations);
            WindowBackdrop.Current = seasonal;
            return seasonal;
        });
        services.AddIpcHandler<ActionIpcHandler>();
        services.AddIpcHandler<ConfigIpcHandler>();
        services.AddIpcHandler<FollowIpcHandler>();
        services.AddIpcHandler<FormationIpcHandler>();
        services.AddIpcHandler<AutoFormationIpcHandler>();
        services.AddIpcHandler<GameExitIpcHandler>();
        services.AddIpcHandler<GameIpcHandler>();
        services.AddIpcHandler<GameSettingsIpcHandler>();
        services.AddIpcHandler<GearsetIpcHandler>();
        services.AddIpcHandler<InstancesIpcHandler>();
        services.AddIpcHandler<KeyboardIpcHandler>();
        services.AddIpcHandler<MacroIpcHandler>();
        services.AddIpcHandler<MovementIpcHandler>();
        services.AddIpcHandler<NpcPurchaseIpcHandler>();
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
        // debug only: created when the Debug window opens its tab, subscribed only while enabled there
        services.AddSingleton<ChatLogMessageWatcher>();
        services.AddSingleton<ItemMover>();
        services.AddSingleton<MacroManager>();
        services.AddSingleton<FormationManager>();
        services.AddSingleton<MacroHandler>();
        services.AddSingleton<PluginCommandManager>();
        // "/mop help" lists the groups in this order
        services.AddSubcommandGroup<UiCommands>();
        services.AddSubcommandGroup<MacroCommands>();
        services.AddSubcommandGroup<TargetCommands>();
        services.AddSubcommandGroup<PartyCommands>();
        services.AddSubcommandGroup<MovementCommands>();
        services.AddSubcommandGroup<GearCommands>();
        services.AddSubcommandGroup<TravelCommands>();
        services.AddSubcommandGroup<SystemCommands>();
        services.AddSingleton<CompletionIndex>();

        // Movement and game
        services.AddSingleton<MovementEngine>();
        services.AddSingleton<FollowPath>();
        services.AddSingleton<MovementManager>();
        services.AddSingleton<SimpleInputMovement>();
        services.AddSingleton<FormationTrackingSession>();
        services.AddSingleton<FormationLocalMovementExecutor>();
        services.AddSingleton<AutoFormationController>();
        services.AddSingleton<AutoFormationPreviewRenderer>();
        // one instance shared by the Formation page's tab and its own window
        services.AddSingleton<AutoFormationWidget>();
        services.AddSingleton<MovementControl>();
        services.AddSingleton<GameDoorManager>();
        services.AddSingleton<ResidentialTeleportManager>();
        services.AddSingleton<WorldTravelManager>();
        services.AddSingleton<AethernetMapPreview>();
        services.AddSingleton<AethernetTeleportManager>();
        services.AddSingleton<GameRepairManager>();
        services.AddSingleton<NpcPurchaseMirror>();
        services.AddSingleton<GameCameraManager>();
        services.AddSingleton<GameSettingsDebugLog>();
        services.AddSingleton<XivLauncherManager>();
        services.AddSingleton<RemoteCommandDispatcher>();
        services.AddSingleton<PublicBoard>();
        services.AddHostedSingleton<RemoteControlHost>();
        services.AddHostedSingleton<SessionLifecycle>();
        services.AddSingleton<MultiboxManager>();
        services.AddSingleton<GameRenderManager>();
        services.AddSingleton<GameVfxManager>();
        services.AddSingleton<GameWeatherManager>();
        services.AddSingleton<GameWindowManager>();
        services.AddSingleton<WindowLayouts.WindowIdentifyOverlay>();
        services.AddSingleton<KeyboardBroadcastManager>();
        services.AddSingleton<AutoLoginManager>();
        services.AddSingleton<DisconnectRecoveryManager>();
        services.AddSingleton<ServerBarProvider>();
        services.AddSingleton<GameDialogAutoAcceptTicker>();
        services.AddSingleton<PerformanceUiManager>();
        services.AddSingleton<PerformanceUiMonitor>();
        // images used as icons on the bars: <plugin config folder>/icons
        services.AddSingleton(_ => new CustomIconFolder(
            System.IO.Path.Combine(DalamudApi.PluginInterface.ConfigDirectory.FullName, "icons")));
        services.AddSingleton<Bars.MopBars>();

        // Framework tick, in the order the old Plugin.OnFrameworkUpdate ran them (each skips while logged out)
        services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<FollowPath>());
        services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<MovementManager>());
        services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<FormationTrackingSession>());
        // after the session, which updates the formation slot it moves to
        services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<MovementEngine>());
        services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<KeyboardBroadcastManager>());
        services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<IpcProvider>());
        services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<GameDialogAutoAcceptTicker>());
        // before the manager, so its log shows what the game wrote
        services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<PerformanceUiMonitor>());
        services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<PerformanceUiManager>());
        services.AddSingleton<IFrameworkTickable>(sp => sp.GetRequiredService<NpcPurchaseMirror>());

        return services;
    }
}
