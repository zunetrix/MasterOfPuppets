using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace MasterOfPuppets.Ipc;

/// <summary>A running game client, identified by process (works before login, when ContentId is 0).</summary>
public record ClientInstanceInfo(string InstanceId, ulong ContentId, long ProcessStartTicks);

internal partial class IpcProvider {
    /// <summary>How long to wait for instances to answer a discovery request.</summary>
    public static readonly TimeSpan InstanceDiscoveryWait = TimeSpan.FromMilliseconds(750);

    private static readonly long LocalProcessStartTicks = GetLocalProcessStartTicks();

    private readonly Dictionary<string, ClientInstanceInfo> _discoveredInstances = new();
    private bool _discoveringInstances;

    public bool IsDiscoveringInstances {
        get { lock (_discoveredInstances) return _discoveringInstances; }
    }

    /// <summary>
    /// Asks every running client (logged in or not, including self) to identify itself, waits
    /// <see cref="InstanceDiscoveryWait"/>, then invokes <paramref name="onComplete"/> on the framework thread
    /// with the instances ordered by process start time (launch order), so the order doesn't change on login.
    /// Sends nothing periodically: one request plus one reply per client.
    /// </summary>
    public void DiscoverInstances(Action<IReadOnlyList<ClientInstanceInfo>> onComplete) {
        lock (_discoveredInstances) {
            if (_discoveringInstances) return;
            _discoveredInstances.Clear();
            _discoveringInstances = true;
        }

        BroadCast(IpcMessage.Create(IpcMessageType.RequestInstanceInfo).Serialize(), includeSelf: true);

        DalamudApi.Framework.RunOnTick(() => {
            List<ClientInstanceInfo> result;
            lock (_discoveredInstances) {
                _discoveringInstances = false;
                result = [.. _discoveredInstances.Values
                    .OrderBy(i => i.ProcessStartTicks)
                    .ThenBy(i => i.InstanceId, StringComparer.Ordinal)];
            }
            DalamudApi.PluginLog.Debug($"[Instances] Discovered {result.Count} client instance(s).");
            onComplete(result);
        }, delay: InstanceDiscoveryWait);
    }

    /// <summary>Answers a discovery request: tells every client who this one is.</summary>
    internal void SendInstanceInfo() {
        var payload = new InstanceInfoPayload {
            ContentId = DalamudApi.PlayerState.IsLoaded ? DalamudApi.PlayerState.ContentId : 0,
            ProcessStartTicks = LocalProcessStartTicks,
        };
        BroadCast(IpcMessage.Create(IpcMessageType.InstanceInfo, payload).Serialize(), includeSelf: true);
    }

    /// <summary>Records an answer to the running discovery; ignored when none is running.</summary>
    internal void RecordInstanceInfo(ClientInstanceInfo instance) {
        lock (_discoveredInstances) {
            if (!_discoveringInstances) return;
            _discoveredInstances[instance.InstanceId] = instance;
        }
    }

    private static long GetLocalProcessStartTicks() {
        try {
            return Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks;
        } catch {
            return DateTime.UtcNow.Ticks;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct InstanceInfoPayload {
        public ulong ContentId;
        public long ProcessStartTicks;
    }
}
