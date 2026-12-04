using System;

namespace MasterOfPuppets.Ipc;

/// <summary>
/// Coordinates all IPC handler partials. Transport-agnostic - depends only on
/// <see cref="IpcBus{TMessage, TType}"/> which accepts any <see cref="IIpcTransport"/> implementation.
/// </summary>
internal partial class IpcProvider : IDisposable, IFrameworkTickable {
    private readonly IpcBus<IpcMessage, IpcMessageType> _bus;

    private Plugin Plugin { get; }

    public IpcProvider(Plugin plugin, IIpcTransport transport) {
        Plugin = plugin;
        _bus = new IpcBus<IpcMessage, IpcMessageType>(transport, DalamudApi.PluginLog);
        _bus.RegisterHandlers(this);
    }

    /// <summary>
    /// Enqueues a serialized <see cref="IpcMessage"/> for broadcast.
    /// No-ops when sync is disabled or the transport is unavailable.
    /// </summary>
    public void BroadCast(byte[] serialized, bool includeSelf = false) {
        if (!Plugin.Config.SyncClients) return;
        _bus.Broadcast(serialized, includeSelf);
    }

    private bool _disposed;

    /// <summary>
    /// Tells the peers this client is leaving, then stops the bus. Safe to call more than once:
    /// the plugin stops IPC early on unload, before the service container disposes everything.
    /// </summary>
    public void Dispose() {
        if (_disposed) return;
        _disposed = true;
        BroadcastPeerDisconnected(immediate: true);
        _bus.Dispose();
    }
}
