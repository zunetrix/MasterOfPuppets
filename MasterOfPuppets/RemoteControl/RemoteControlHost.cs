using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

using Dalamud.Interface.ImGuiNotification;

using MasterOfPuppets.Ipc;

namespace MasterOfPuppets.RemoteControl;

/// <summary>
/// Runs the remote control HTTP server, its tunnel and the remote control client. Started with the plugin
/// (<see cref="IHostedService"/>); the settings and <c>/mop remote</c> call the Refresh methods after changing
/// their config.
/// </summary>
[AutoConstruct]
internal sealed partial class RemoteControlHost : IHostedService, IDisposable {
    private readonly Configuration _config;
    private readonly IpcProvider _ipcProvider;
    private readonly MacroHandler _macroHandler;
    private readonly MacroManager _macroManager;
    private readonly RemoteCommandDispatcher _dispatcher;

    public RemoteControlServer? Server { get; private set; }
    public TunnelService? Tunnel { get; private set; }
    public RemoteControlClient? Client { get; private set; }

    public string ServerStatus => Server?.StatusMessage ?? "Stopped";

    public string TunnelStatus => Tunnel == null ? "Stopped"
        : Tunnel.Status switch {
            ZuneCommon.RemoteControl.TunnelStatus.Starting => "Starting...",
            ZuneCommon.RemoteControl.TunnelStatus.Running => $"Running: {Tunnel.PublicUrl}",
            ZuneCommon.RemoteControl.TunnelStatus.Error => $"Error: {Tunnel.LastError}",
            _ => "Stopped",
        };

    public string ClientStatus => Client?.StatusMessage ?? "Stopped";

    public Task StartAsync(CancellationToken cancellationToken) {
        if (_config.RemoteControlEnabled)
            RefreshServer();

        if (_config.RemoteControlClientEnabled)
            RefreshClient();

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) {
        Dispose();
        return Task.CompletedTask;
    }

    /// <summary>Stops the server, then starts it again (and its tunnel) when the config enables remote control.</summary>
    public void RefreshServer() {
        Server?.Dispose();
        Server = null;

        if (!_config.RemoteControlEnabled) {
            if (Tunnel != null) RefreshTunnel();
            return;
        }

        if (string.IsNullOrWhiteSpace(_config.RemoteControlToken))
            RegenerateToken();

        var server = new RemoteControlServer(_config, _ipcProvider, _macroHandler, _macroManager, _dispatcher);
        server.Start(_config.RemoteControlPort, _config.RemoteControlToken);
        Server = server;

        if (!server.IsListening)
            DalamudApi.ShowNotification(server.StatusMessage, NotificationType.Error, 5000);

        RefreshTunnel();
    }

    /// <summary>Restarts the tunnel; it runs only while this client's server is listening.</summary>
    public void RefreshTunnel() {
        Tunnel?.Dispose();
        Tunnel = null;

        if (!_config.TunnelEnabled || !_config.RemoteControlEnabled || string.IsNullOrWhiteSpace(_config.TunnelCommand))
            return;

        // only the client that owns the remote-control port runs the tunnel (the port bind is the single-instance lock)
        if (Server?.IsListening != true) {
            DalamudApi.PluginLog.Information("[Tunnel] Skipped - remote control server is not listening on this client.");
            return;
        }

        try {
            Tunnel = TunnelService.TryStart(_config.TunnelCommand, _config.RemoteControlPort);
        } catch (Exception ex) {
            DalamudApi.PluginLog.Warning(ex, "[Tunnel] Failed to start.");
            DalamudApi.ShowNotification($"Tunnel failed to start: {ex.Message}", NotificationType.Error, 5000);
        }
    }

    /// <summary>Replaces the access token (saved locally). Call <see cref="RefreshServer"/> to apply it.</summary>
    public void RegenerateToken() {
        _config.RemoteControlToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        _config.Save();
    }

    /// <summary>Disconnects the client, then connects again when the config enables it.</summary>
    public void RefreshClient() {
        Client?.Dispose();
        Client = null;

        if (!_config.RemoteControlClientEnabled || string.IsNullOrWhiteSpace(_config.RemoteControlClientUrl))
            return;

        var client = new RemoteControlClient(_dispatcher);
        client.Start(_config.RemoteControlClientUrl, _config.RemoteControlClientToken);
        Client = client;
    }

    public void Dispose() {
        Tunnel?.Dispose();
        Tunnel = null;
        Server?.Dispose();
        Server = null;
        Client?.Dispose();
        Client = null;
    }
}
