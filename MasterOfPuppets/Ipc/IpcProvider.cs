using System;
using System.Collections.Generic;

namespace MasterOfPuppets.Ipc;

/// <summary>
/// Sends the IPC messages to the other clients (the partials, one per domain) and keeps what the requests
/// collect from the peers (characters, instances, unlocked state, window captures). Transport-agnostic -
/// depends only on <see cref="IpcBus{TMessage, TType}"/> which accepts any <see cref="IIpcTransport"/> implementation.
/// Receiving is the <see cref="IIpcHandler"/>s' (<c>Ipc/Handlers</c>); they hand what they collect back to the
/// partials' <c>internal</c> Record/Merge methods.
/// </summary>
internal partial class IpcProvider : IDisposable, IFrameworkTickable {
    private readonly IpcBus<IpcMessage, IpcMessageType> _bus;

    private readonly Configuration _config;
    private readonly PeerNetwork _peers;

    public IpcProvider(Configuration config, IIpcTransport transport, PeerNetwork peers) {
        _config = config;
        _peers = peers;
        _peers.Changed += OnPeersChanged;
        _bus = new IpcBus<IpcMessage, IpcMessageType>(transport, DalamudApi.PluginLog);
    }

    /// <summary>
    /// Registers the handlers' <see cref="IpcHandleAttribute"/> methods. Called once, after the services are built:
    /// a message received before then finds no handler and is dropped (logged).
    /// </summary>
    public void RegisterHandlers(IEnumerable<IIpcHandler> handlers) => _bus.RegisterHandlers(handlers);

    /// <summary>
    /// Enqueues a serialized <see cref="IpcMessage"/> for broadcast, after a pending configuration (see
    /// <see cref="BroadcastConfiguration"/>) so the peers apply it first.
    /// No-ops when sync is disabled or the transport is unavailable.
    /// </summary>
    public void BroadCast(byte[] serialized, bool includeSelf = false) {
        FlushConfigurationBroadcast();
        if (!_config.SyncClients) return;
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
        // the last change, e.g. a slider released just before the unload
        FlushConfigurationBroadcast(immediate: true);
        _peers.Changed -= OnPeersChanged;
        _bus.Dispose();
    }
}
