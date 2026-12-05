using System;
using System.Globalization;
using System.Security.Cryptography;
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
    internal MultiboxManager MultiboxManager { get; private set; }
    internal GameRenderManager GameRenderManager { get; private set; }
    internal GameVfxManager GameVfxManager { get; private set; }
    internal GameWindowManager GameWindowManager { get; private set; }
    internal KeyboardBroadcastManager KeyboardBroadcastManager { get; private set; }
    internal AutoLoginManager AutoLoginManager { get; private set; }
    internal DisconnectRecoveryManager DisconnectRecoveryManager { get; private set; }
    internal ServerBarProvider ServerBarProvider { get; private set; }

    // Remote Control
    internal RemoteControlServer? RemoteControlServer { get; private set; }
    internal TunnelService? TunnelService { get; private set; }
    internal RemoteControlClient? RemoteControlClient { get; private set; }
    public string RemoteControlStatus => RemoteControlServer?.StatusMessage ?? "Stopped";
    public string TunnelStatus => TunnelService == null ? "Stopped"
        : TunnelService.Status switch {
            ZuneCommon.RemoteControl.TunnelStatus.Starting => "Starting...",
            ZuneCommon.RemoteControl.TunnelStatus.Running => $"Running: {TunnelService.PublicUrl}",
            ZuneCommon.RemoteControl.TunnelStatus.Error => $"Error: {TunnelService.LastError}",
            _ => "Stopped",
        };
    public string RemoteControlClientStatus => RemoteControlClient?.StatusMessage ?? "Stopped";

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
            .AddMasterOfPuppets(this)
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
        GameCameraManager.Initialize();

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

        if (Config.RemoteControlEnabled) {
            RefreshRemoteControlServer();
        }

        if (Config.RemoteControlClientEnabled) {
            RefreshRemoteControlClient();
        }
    }

    /// <summary>
    /// Creates the services in the order their constructors expect: during the transition most of them
    /// still read other services from this class (see <see cref="MopServiceCollectionExtensions.AddMasterOfPuppets"/>).
    /// </summary>
    private void CreateServices() {
        FileDialogService = Resolve<FileDialogService>();
        Windows = Resolve<WindowManager>();
        RegisterWindows();

        IpcProvider = Resolve<IpcProvider>();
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
        MultiboxManager = Resolve<MultiboxManager>();
        GameRenderManager = Resolve<GameRenderManager>();
        GameVfxManager = Resolve<GameVfxManager>();
        GameWindowManager = Resolve<GameWindowManager>();
        KeyboardBroadcastManager = Resolve<KeyboardBroadcastManager>();
        AutoLoginManager = Resolve<AutoLoginManager>();
        DisconnectRecoveryManager = Resolve<DisconnectRecoveryManager>();
        // load last
        ServerBarProvider = Resolve<ServerBarProvider>();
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

    internal void StopAllMovementLocal() {
        FormationTrackingSession.Stop();
        SimpleInputMovement.StopMove();
        MovementManager.StopMove();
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

    internal void ReloadConfigFromDisk() {
        try {
            var configFile = DalamudApi.PluginInterface.ConfigFile;
            if (configFile.Exists) {
                var json = JsonFile.ReadAllTextShared(configFile.FullName);
                Config.UpdateFromJson(json);
                IpcProvider.SyncConfiguration();
                DalamudApi.ShowNotification("Configuration reloaded from disk and synced", Dalamud.Interface.ImGuiNotification.NotificationType.Success, 5000);
            }
        } catch (Exception ex) {
            DalamudApi.PluginLog.Error(ex, "Failed to reload configuration from disk");
            DalamudApi.ShowNotification($"Failed to reload configuration: {ex.Message}", Dalamud.Interface.ImGuiNotification.NotificationType.Error, 5000);
        }
    }

    public void RefreshRemoteControlServer() {
        RemoteControlServer?.Dispose();
        RemoteControlServer = null;

        if (!Config.RemoteControlEnabled) {
            if (TunnelService != null) RefreshTunnelService();
            return;
        }

        if (string.IsNullOrWhiteSpace(Config.RemoteControlToken))
            RegenerateRemoteControlToken();

        var server = new RemoteControlServer(this);
        server.Start(Config.RemoteControlPort, Config.RemoteControlToken);
        RemoteControlServer = server;

        if (!server.IsListening)
            DalamudApi.ShowNotification(server.StatusMessage, Dalamud.Interface.ImGuiNotification.NotificationType.Error, 5000);

        RefreshTunnelService();
    }

    public void RefreshTunnelService() {
        TunnelService?.Dispose();
        TunnelService = null;

        if (!Config.TunnelEnabled || !Config.RemoteControlEnabled || string.IsNullOrWhiteSpace(Config.TunnelCommand))
            return;

        // only the client that owns the remote-control port runs the tunnel (the port bind is the single-instance lock)
        if (RemoteControlServer?.IsListening != true) {
            DalamudApi.PluginLog.Information("[Tunnel] Skipped - remote control server is not listening on this client.");
            return;
        }

        try {
            TunnelService = ZuneCommon.RemoteControl.TunnelService.TryStart(Config.TunnelCommand, Config.RemoteControlPort);
        } catch (Exception ex) {
            DalamudApi.PluginLog.Warning(ex, "[Tunnel] Failed to start.");
            DalamudApi.ShowNotification($"Tunnel failed to start: {ex.Message}", Dalamud.Interface.ImGuiNotification.NotificationType.Error, 5000);
        }
    }

    public void RegenerateRemoteControlToken() {
        Config.RemoteControlToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        Config.Save();
    }

    public void RefreshRemoteControlClient() {
        RemoteControlClient?.Dispose();
        RemoteControlClient = null;

        if (!Config.RemoteControlClientEnabled
            || string.IsNullOrWhiteSpace(Config.RemoteControlClientUrl))
            return;

        var client = new RemoteControlClient(this);
        client.Start(Config.RemoteControlClientUrl, Config.RemoteControlClientToken);
        RemoteControlClient = client;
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

        TunnelService?.Dispose();
        RemoteControlServer?.Dispose();
        RemoteControlClient?.Dispose();
        IpcProvider?.Dispose();
        MacroHandler?.Dispose();
        FormationTrackingSession?.Stop();
        GameCameraManager.Dispose();
        XivLauncherManager.Cancel();

        // Disposes every service it created, in reverse order of creation
        try {
            await _services.DisposeAsync();
        } catch (Exception ex) {
            DalamudApi.PluginLog.Error(ex, "Error when disposing services");
        }

        GameSettingsManager.Dispose();
    }
}
