using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

using Dalamud.Interface.Windowing;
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

    private readonly Configuration _config;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly ServiceProvider _services;
    private readonly PluginHost _host;
    private WindowManager? _windows;
    private FileDialogService? _fileDialogService;
    private IpcProvider? _ipcProvider;
    private MacroHandler? _macroHandler;
    private FormationTrackingSession? _formationTrackingSession;

    /// <summary>
    /// Light setup only: loads the config and builds the service container without creating any service.
    /// The services are created in <see cref="LoadAsync"/>.
    /// </summary>
    public Plugin(IDalamudPluginInterface pluginInterface) {
        _pluginInterface = pluginInterface;
        pluginInterface.Create<DalamudApi>();
        ZuneCommonServices.Initialize(pluginInterface);
        Chat.PrintPrefix = "[MoP]";
        ImUi.GuardHint = key => key == ImUiGuardKey.Ctrl ? Language.CtrlGuardProceedInstructionTooltip : ImUi.DefaultGuardHint(key);
        _config = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        _config.Initialize(pluginInterface);
        ThemeManager.Initialize(_config);
        _config.Migrate();

        _services = new ServiceCollection()
            .AddDalamudServices(pluginInterface)
            .AddMasterOfPuppets(_config)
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

        _pluginInterface.UiBuilder.Draw += DrawUi;
        _pluginInterface.UiBuilder.OpenConfigUi += ToggleSettingsUi;
        _pluginInterface.UiBuilder.OpenMainUi += ToggleMainUi;
    }

    /// <summary>
    /// Creates the services in a fixed order: some install hooks or subscribe to game events in their constructors.
    /// </summary>
    private void CreateServices() {
        // hooks the world camera first, as the old static setup did
        Resolve<GameCameraManager>();
        Resolve<GameSettingsDebugLog>();
        Resolve<XivLauncherManager>();
        Resolve<AethernetMapPreview>();
        _fileDialogService = Resolve<FileDialogService>();
        _windows = Resolve<WindowManager>();

        _ipcProvider = Resolve<IpcProvider>();
        Resolve<ConfigSync>();
        Resolve<ChatWatcher>();
        Resolve<ItemMover>();
        Resolve<MacroManager>();
        Resolve<FormationManager>();
        _macroHandler = Resolve<MacroHandler>();
        Resolve<PluginCommandManager>();
        Resolve<CompletionIndex>();

        Resolve<MovementEngine>();
        _formationTrackingSession = Resolve<FormationTrackingSession>();
        // draws the Auto Formation preview and runs its world pick (subscribes to UiBuilder.Draw)
        Resolve<AutoFormationPreviewRenderer>();
        // the same for executing a saved formation at a picked point
        Resolve<FormationWorldPick>();
        Resolve<MovementControl>();
        Resolve<MultiboxManager>();
        Resolve<GameRenderManager>();
        Resolve<GameVfxManager>();
        Resolve<GameWeatherManager>();
        Resolve<GameWindowManager>();
        Resolve<WindowLayouts.WindowIdentifyOverlay>();
        Resolve<KeyboardBroadcastManager>();
        Resolve<AutoLoginManager>();
        Resolve<DisconnectRecoveryManager>();
        // load last
        Resolve<ServerBarProvider>();
        Resolve<RemoteControlHost>();
        Resolve<GameDialogAutoAcceptTicker>();
        Resolve<PerformanceUiManager>();
        // hooks FireCallback (enabled only while the shop mirror is on) and watches the inventory
        Resolve<NpcPurchaseMirror>();
        // After every service: the handlers apply messages to them
        _ipcProvider.RegisterHandlers(_services.GetServices<IIpcHandler>());

        // Last: windows take services by constructor, and the eager ones are created here
        RegisterWindows();
        // draws the bars from the start; its editor opens the icon picker registered above
        Resolve<Bars.MopBars>();
    }

    private T Resolve<T>() where T : notnull => _services.GetRequiredService<T>();

    /// <summary>
    /// Windows are created on first use, with their services from the container; the window manager owns them.
    /// MopServiceCollectionTests checks that every constructor parameter is a registered service.
    /// </summary>
    private void RegisterWindows() {
        RegisterWindow<MacroEditorWindow>();
        RegisterWindow<MacroBatchEditorWindow>();
        RegisterWindow<MacroQueueWindow>();
        RegisterWindow<ChangelogWindow>();
        RegisterWindow<MacroImportExportWindow>();
        RegisterWindow<IconPickerDialogWindow>();
        RegisterWindow<AutoFormationWindow>();
        RegisterWindow<DebugWindow>();

        // eager windows are created on registration, so they come after the windows they may open
        // hub: always created, it hosts the pages
        RegisterWindow<MainWindow>(eager: true);
        // overlays decide visibility in DrawConditions, so they must exist from the start
        RegisterWindow<AetheryteOverlayWindow>(eager: true);
        RegisterWindow<HousingOverlayWindow>(eager: true);
        RegisterWindow<TargetOverlayWindow>(eager: true);
    }

    private void RegisterWindow<T>(bool eager = false) where T : Window =>
        _windows!.Register(() => ActivatorUtilities.CreateInstance<T>(_services), eager);

    private static void OnLanguageChange(string langCode) {
        Language.Culture = new CultureInfo(langCode);
    }

    private void DrawUi() {
        // drawn outside the windows so a dialog survives its window or page being closed
        _fileDialogService?.Draw();
        _windows?.Draw();
    }

    private void ToggleMainUi() => _windows?.Toggle<MainWindow>();
    private void ToggleSettingsUi() => _windows?.TogglePage(Pages.Settings);

    private int _disposed;

    public async ValueTask DisposeAsync() {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        // Stop drawing, game events and ticking first, then the inbound sources (remote control, IPC)
        // and running macros, so nothing calls into a service while the container disposes it.
        _pluginInterface.UiBuilder.OpenConfigUi -= ToggleSettingsUi;
        _pluginInterface.UiBuilder.OpenMainUi -= ToggleMainUi;
        _pluginInterface.UiBuilder.Draw -= DrawUi;
        _pluginInterface.LanguageChanged -= OnLanguageChange;
        await _host.StopAsync();
        ChatLinks.RemoveAll();

        // the remote control host stopped with the other hosted services
        _ipcProvider?.Dispose();
        _macroHandler?.Dispose();
        _formationTrackingSession?.Stop();

        // Disposes every service it created, in reverse order of creation
        try {
            await _services.DisposeAsync();
        } catch (Exception ex) {
            DalamudApi.PluginLog.Error(ex, "Error when disposing services");
        }

        // a save still running after the unload would write through a disposed plugin interface
        _config.FlushSave();
    }
}
