using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

using Dalamud.Plugin;

using MasterOfPuppets.Camera;
using MasterOfPuppets.Debug;
using MasterOfPuppets.Formations;
using MasterOfPuppets.Hosting;
using MasterOfPuppets.Ipc;
using MasterOfPuppets.Movement;
using MasterOfPuppets.RemoteControl;
using MasterOfPuppets.Resources;
using MasterOfPuppets.Util.ImGuiExt.AutoComplete;

using Microsoft.Extensions.DependencyInjection;

namespace MasterOfPuppets;

public sealed class Plugin : IAsyncDalamudPlugin {
    internal static string Name => "Master Of Puppets";

    internal Configuration Config { get; }
    internal WindowManager Windows { get; private set; }
    internal FileDialogService FileDialogService { get; private set; }
    internal PluginCommandManager PluginCommandManager { get; private set; }
    internal IpcProvider IpcProvider { get; private set; }
    internal ConfigSync ConfigSync { get; private set; }
    internal ChatWatcher ChatWatcher { get; private set; }
    // internal ChatLogMessageWatcher ChatLogMessageWatcher { get; }
    internal ItemMover ItemMover { get; private set; }
    internal MacroHandler MacroHandler { get; private set; }
    internal MacroManager MacroManager { get; private set; }
    internal FormationManager FormationManager { get; private set; }
    internal CompletionIndex CompletionIndex { get; private set; }
    internal MovementManager MovementManager { get; private set; }
    internal FollowPath FollowPath { get; private set; }
    internal SimpleInputMovement SimpleInputMovement { get; private set; }
    internal FormationTrackingSession FormationTrackingSession { get; private set; }
    internal MovementControl MovementControl { get; private set; }
    internal MultiboxManager MultiboxManager { get; private set; }
    internal GameRenderManager GameRenderManager { get; private set; }
    internal GameVfxManager GameVfxManager { get; private set; }
    internal GameWindowManager GameWindowManager { get; private set; }
    internal KeyboardBroadcastManager KeyboardBroadcastManager { get; private set; }
    internal AutoLoginManager AutoLoginManager { get; private set; }
    internal DisconnectRecoveryManager DisconnectRecoveryManager { get; private set; }
    internal ServerBarProvider ServerBarProvider { get; private set; }
    internal GameCameraManager GameCameraManager { get; private set; }
    internal GameSettingsDebugLog GameSettingsDebugLog { get; private set; }
    internal XivLauncherManager XivLauncherManager { get; private set; }
    internal AethernetMapPreview AethernetMapPreview { get; private set; }

    internal RemoteControlHost RemoteControlHost { get; private set; }

    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly ServiceProvider _services;
    private readonly PluginHost _host;

    /// <summary>
    /// Light setup only: loads the config and builds the service container without creating any service.
    /// The services are created in <see cref="LoadAsync"/>.
    /// </summary>
    public Plugin(IDalamudPluginInterface pluginInterface) {
        _pluginInterface = pluginInterface;
        pluginInterface.Create<DalamudApi>();
        ZuneCommonServices.Initialize(pluginInterface);
        Chat.PrintPrefix = "[MoP]";
        Config = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Config.Initialize(pluginInterface);
        ThemeManager.Initialize(Config);
        Config.Migrate();

        _services = new ServiceCollection()
            .AddDalamudServices(pluginInterface)
            .AddMasterOfPuppets(Config)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
        _host = new PluginHost(_services);
    }

    public async Task LoadAsync(CancellationToken cancellationToken) {
        try {
            await LoadCoreAsync(cancellationToken);
        } catch {
            // Dalamud does not dispose a plugin whose load failed: release what was already created
            // (hooks, the IPC transport), or it keeps running in the unloaded assembly context.
            try {
                await DisposeAsync();
            } catch (Exception ex) {
                DalamudApi.PluginLog.Error(ex, "Error when cleaning up after a failed load");
            }

            throw;
        }
    }

    private async Task LoadCoreAsync(CancellationToken cancellationToken) {
        cancellationToken.ThrowIfCancellationRequested();
        CreateServices();

        await _host.StartAsync(cancellationToken);

        OnLanguageChange(_pluginInterface.UiLanguage);
        _pluginInterface.LanguageChanged += OnLanguageChange;

        DalamudApi.ClientState.Login += OnLogin;
        DalamudApi.ClientState.Logout += OnLogout;
        _pluginInterface.UiBuilder.Draw += DrawUi;
        _pluginInterface.UiBuilder.OpenConfigUi += ToggleSettingsUi;
        _pluginInterface.UiBuilder.OpenMainUi += ToggleMainUi;

        if (Config.OpenOnStartup) {
            Windows.Open<MainWindow>(focus: false);
        }

        // plugin updated while logged in: OnLogin will not run before the next login
        if (DalamudApi.ClientState.IsLoggedIn && Changelog.HasUnseen(Config)) {
            Windows.Open<ChangelogWindow>(focus: false);
        }

        if (AutoLoginPlanner.HasEnabledCandidates(Config.Characters) && !DalamudApi.ClientState.IsLoggedIn) {
            AutoLoginManager.Start();
        }
    }

    /// <summary>
    /// Creates the services in the order their constructors expect: during the transition most of them
    /// still read other services from this class (see <see cref="MopServiceCollectionExtensions.AddMasterOfPuppets"/>).
    /// </summary>
    private void CreateServices() {
        // hooks the world camera first, as the old static setup did
        GameCameraManager = Resolve<GameCameraManager>();
        GameSettingsDebugLog = Resolve<GameSettingsDebugLog>();
        XivLauncherManager = Resolve<XivLauncherManager>();
        AethernetMapPreview = Resolve<AethernetMapPreview>();
        FileDialogService = Resolve<FileDialogService>();
        Windows = Resolve<WindowManager>();
        RegisterWindows();

        IpcProvider = Resolve<IpcProvider>();
        ConfigSync = Resolve<ConfigSync>();
        ChatWatcher = Resolve<ChatWatcher>();
        ItemMover = Resolve<ItemMover>();
        MacroManager = Resolve<MacroManager>();
        FormationManager = Resolve<FormationManager>();
        MacroHandler = Resolve<MacroHandler>();
        PluginCommandManager = Resolve<PluginCommandManager>();
        CompletionIndex = Resolve<CompletionIndex>();

        FollowPath = Resolve<FollowPath>();
        MovementManager = Resolve<MovementManager>();
        SimpleInputMovement = Resolve<SimpleInputMovement>();
        FormationTrackingSession = Resolve<FormationTrackingSession>();
        MovementControl = Resolve<MovementControl>();
        MultiboxManager = Resolve<MultiboxManager>();
        GameRenderManager = Resolve<GameRenderManager>();
        GameVfxManager = Resolve<GameVfxManager>();
        GameWindowManager = Resolve<GameWindowManager>();
        KeyboardBroadcastManager = Resolve<KeyboardBroadcastManager>();
        AutoLoginManager = Resolve<AutoLoginManager>();
        DisconnectRecoveryManager = Resolve<DisconnectRecoveryManager>();
        // load last
        ServerBarProvider = Resolve<ServerBarProvider>();
        RemoteControlHost = Resolve<RemoteControlHost>();
        Resolve<GameDialogAutoAcceptTicker>();
        // After every service: the handlers apply messages to them
        IpcProvider.RegisterHandlers(_services.GetServices<IIpcHandler>());
    }

    private T Resolve<T>() where T : notnull => _services.GetRequiredService<T>();

    private void RegisterWindows() {
        Windows.Register(() => new MacroEditorWindow(this, Windows));
        Windows.Register(() => new MacroBatchEditorWindow(this));
        Windows.Register(() => new MacroQueueWindow(this));
        Windows.Register(() => new ChangelogWindow(this));
        Windows.Register(() => new MacroImportExportWindow(this));
        Windows.Register(() => new IconPickerDialogWindow());
        Windows.Register(() => new DebugWindow(this, Windows));

        // eager windows are created on registration, so they come after the windows they may open
        // hub: always created, it hosts the pages
        Windows.Register(() => new MainWindow(this, Windows), eager: true);
        // overlays decide visibility in DrawConditions, so they must exist from the start
        Windows.Register(() => new AetheryteOverlayWindow(this), eager: true);
        Windows.Register(() => new HousingOverlayWindow(this), eager: true);
    }

    private static void OnLanguageChange(string langCode) {
        Language.Culture = new CultureInfo(langCode);
    }

    private void DrawUi() {
        // drawn outside the windows so a dialog survives its window or page being closed
        FileDialogService.Draw();
        Windows.Draw();
    }

    private void ToggleMainUi() => Windows.Toggle<MainWindow>();
    private void ToggleSettingsUi() => Windows.TogglePage(Pages.Settings);

    private void OnLogin() {
        AutoLoginManager.Stop();
        IpcProvider.SendCharacterDataNow();

        if (Config.OpenOnLogin) {
            Windows.Open<MainWindow>(focus: false);
        }

        // if (Config.ApplyGameSettingsProfileOnLogin && !string.IsNullOrWhiteSpace(Config.LoginGameSettingsProfile)) {
        //     var profile = Config.GameSettingsProfiles.FirstOrDefault(p =>
        //         p.Name.Equals(Config.LoginGameSettingsProfile, StringComparison.OrdinalIgnoreCase));
        //     if (profile != null) {
        //         GameSettingsManager.ApplyProfile(profile, Config.GameSettingsProfileKeys);
        //     } else {
        //         DalamudApi.PluginLog.Warning($"Could not find Game Settings Profile to apply on login: {Config.LoginGameSettingsProfile}");
        //     }
        // }

        if (Config.RunLoginMacro)
            MacroHandler.ExecuteMacro(Config.OnLoginMacro);
    }


    private void OnLogout(int type, int code) {
        IpcProvider.BroadcastPeerDisconnected();
        Windows.Close<MainWindow>();

        // block-all also redirects the title/lobby VFX and slows down the next login; the login macro can turn it back on
        if (GameVfxManager.Enabled) {
            GameVfxManager.SetBlocking(false);
        }

        if (GameRenderManager.Enabled) {
            GameRenderManager.SetDisableRendering(false);
        }
    }

    private int _disposed;

    public async ValueTask DisposeAsync() {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        // Stop drawing, game events and ticking first, then the inbound sources (remote control, IPC)
        // and running macros, so nothing calls into a service while the container disposes it.
        _pluginInterface.UiBuilder.OpenConfigUi -= ToggleSettingsUi;
        _pluginInterface.UiBuilder.OpenMainUi -= ToggleMainUi;
        _pluginInterface.UiBuilder.Draw -= DrawUi;
        DalamudApi.ClientState.Logout -= OnLogout;
        DalamudApi.ClientState.Login -= OnLogin;
        _pluginInterface.LanguageChanged -= OnLanguageChange;
        await _host.StopAsync();
        ChatLinks.RemoveAll();

        // the remote control host stopped with the other hosted services
        IpcProvider?.Dispose();
        MacroHandler?.Dispose();
        FormationTrackingSession?.Stop();

        // Disposes every service it created, in reverse order of creation
        try {
            await _services.DisposeAsync();
        } catch (Exception ex) {
            DalamudApi.PluginLog.Error(ex, "Error when disposing services");
        }

        // a save still running after the unload would write through a disposed plugin interface
        Config.FlushSave();
    }
}
