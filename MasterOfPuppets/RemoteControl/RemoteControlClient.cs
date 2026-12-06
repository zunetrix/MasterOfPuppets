using System;
using System.Text.Json;
using System.Threading.Tasks;

using ZuneCommon.Web.WebSockets;

namespace MasterOfPuppets.RemoteControl;

/// <summary>
/// Runs on "slave" plugin instances. Connects as a WebSocket client to the
/// master's RemoteControlServer and executes any <c>pluginCommand</c> messages
/// received via the local <see cref="RemoteCommandDispatcher"/>.
///
/// This allows commands issued via the master's web UI or REST API to be
/// forwarded to all connected plugin instances over the network, independently
/// of the local IPC transport (TinyIpc/XivIpc).
/// </summary>
internal sealed class RemoteControlClient : IDisposable {
    private readonly RemoteCommandDispatcher _dispatcher;
    private ReconnectingWebSocketClient? _client;

    private static readonly JsonSerializerOptions JsonOptions = new() {
        PropertyNameCaseInsensitive = true,
    };

    public bool IsConnected => _client?.IsConnected == true;
    public string StatusMessage => _client?.StatusMessage ?? "Stopped";

    public RemoteControlClient(RemoteCommandDispatcher dispatcher) {
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// Start connecting to <paramref name="serverUrl"/> (http/https accepted;
    /// converted internally to ws/wss). Reconnects automatically on disconnect.
    /// </summary>
    public void Start(string serverUrl, string token) {
        if (_client != null) return;

        _client = new ReconnectingWebSocketClient(
            ReconnectingWebSocketClient.BuildUrl(serverUrl, "/ws", token),
            (_, message) => ProcessMessageAsync(message),
            new ReconnectingWebSocketClientOptions {
                Configure = ConfigureAsync,
                Log = DalamudApi.PluginLog,
                LogName = "RemoteClient",
            });
        _client.Start();
    }

    private static async Task ConfigureAsync(System.Net.WebSockets.ClientWebSocket socket) {
        string charName = "Unknown Character";
        await DalamudApi.Framework.Run(() => {
            charName = DalamudApi.ObjectTable.LocalPlayer?.Name.ToString() ?? "Unknown Character";
        });
        socket.Options.SetRequestHeader("User-Agent", $"MasterOfPuppets / {charName}");
    }

    private async Task ProcessMessageAsync(WebSocketMessage message) {
        if (!message.IsText) return;

        WsServerMessage? msg;
        try {
            msg = JsonSerializer.Deserialize<WsServerMessage>(message.Data, JsonOptions);
        } catch (JsonException) {
            var json = message.Text;
            DalamudApi.PluginLog.Warning($"[RemoteClient] Malformed message: {json[..Math.Min(100, json.Length)]}");
            return;
        }

        if (msg == null) return;

        switch (msg.Type.ToLowerInvariant()) {
            // Command broadcast: master wants all plugin clients to execute this
            case "plugincommand":
                if (string.IsNullOrWhiteSpace(msg.Payload)) return;
                DalamudApi.PluginLog.Debug($"[RemoteClient] Received pluginCommand: {msg.Payload}");
                await DalamudApi.Framework.RunOnFrameworkThread(() => {
                    _dispatcher.Dispatch(msg.Payload!);
                });
                break;

            // Server heartbeat / ack - nothing to do
            case "pong":
            case "commandresult":
            case "macroresult":
            case "event":
                break;

            default:
                DalamudApi.PluginLog.Debug($"[RemoteClient] Unknown message type: {msg.Type}");
                break;
        }
    }

    public void Dispose() {
        _client?.Dispose();
        _client = null;
    }
}

/// <summary>Message received from the RemoteControlServer on the client side.</summary>
internal sealed class WsServerMessage {
    [System.Text.Json.Serialization.JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    /// <summary>Command string for <c>pluginCommand</c> messages.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("payload")]
    public string? Payload { get; init; }

    [System.Text.Json.Serialization.JsonPropertyName("name")]
    public string? Name { get; init; }
}
