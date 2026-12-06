using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;

using ZuneCommon.Web.WebSockets;

namespace MasterOfPuppets.RemoteControl;

/// <summary>
/// The <c>/ws</c> route: keeps the WebSocket connections (<see cref="Hub"/>), dispatches inbound messages via
/// <see cref="RemoteCommandDispatcher"/> and fans <c>pluginCommand</c> messages out to every client.
/// </summary>
internal sealed class RemoteControlWebSocketManager : IDisposable {
    private readonly RemoteCommandDispatcher _dispatcher;

    public RemoteControlWebSocketManager(RemoteCommandDispatcher dispatcher) {
        _dispatcher = dispatcher;
        Hub = new WebSocketHub(ProcessIncomingAsync);
        Hub.Connected += session =>
            DalamudApi.PluginLog.Debug($"[WS] Client connected: {session.Id} from {session.RemoteAddress} (total: {Hub.Count})");
        Hub.Disconnected += session =>
            DalamudApi.PluginLog.Debug($"[WS] Client disconnected: {session.Id}  (total: {Hub.Count})");
    }

    /// <summary>Mounted by <see cref="RemoteControlServer"/> on <c>/ws</c>.</summary>
    public WebSocketHub Hub { get; }

    public int ConnectedClients => Hub.Count;

    public IEnumerable<WebSocketSession> ActiveClients => Hub.Sessions;

    private async Task ProcessIncomingAsync(WebSocketSession client, WebSocketMessage message) {
        if (!message.IsText)
            return;

        WsIncoming? msg;
        try {
            msg = JsonSerializer.Deserialize<WsIncoming>(message.Data, RemoteControlServer.JsonOptions);
        } catch (JsonException) {
            SendTo(client, new WsEvent { Name = "error", Data = new { error = "Invalid JSON." } });
            return;
        }

        if (msg == null) return;

        if (msg.Type.Equals("ping", StringComparison.OrdinalIgnoreCase)) {
            SendTo(client, new WsEvent { Name = "pong" });
            return;
        }

        if (msg.Type.Equals("command", StringComparison.OrdinalIgnoreCase)) {
            if (string.IsNullOrWhiteSpace(msg.Payload)) {
                SendTo(client, new WsEvent { Name = "commandResult", Data = CommandResult.Fail("Empty payload.") });
                return;
            }

            // Dispatch on the game framework thread to ensure safety
            CommandResult? cmdResult = null;
            await DalamudApi.Framework.RunOnFrameworkThread(() => {
                cmdResult = _dispatcher.Dispatch(msg.Payload!);
            });

            if (cmdResult != null && cmdResult.Ok) {
                BroadcastPluginCommand(msg.Payload!);
            }

            SendTo(client, new WsEvent { Name = "commandResult", Data = cmdResult });
            return;
        }

        // type:"chat" - sends text directly to the game chat box (like typing it in-game).
        // "/clap" → emote, "/p hello" → party, plain text → say, etc.
        if (msg.Type.Equals("chat", StringComparison.OrdinalIgnoreCase)) {
            if (string.IsNullOrWhiteSpace(msg.Payload)) {
                SendTo(client, new WsEvent { Name = "chatResult", Data = CommandResult.Fail("Empty payload.") });
                return;
            }

            Exception? chatEx = null;
            await DalamudApi.Framework.RunOnFrameworkThread(() => {
                try { Chat.SendMessageNow(msg.Payload!); } catch (Exception e) { chatEx = e; }
            });
            var chatResult = chatEx == null ? CommandResult.Success() : CommandResult.Fail(chatEx.Message);
            SendTo(client, new WsEvent { Name = "chatResult", Data = chatResult });
        }
    }

    /// <summary>
    /// Sends a <c>pluginCommand</c> message to all connected WebSocket clients
    /// (both browser UI clients and plugin-client instances).
    /// Browser clients display it in the event log; plugin clients execute it.
    /// </summary>
    public void BroadcastPluginCommand(string command) =>
        Hub.BroadcastJson(new WsPluginCommand { Payload = command }, RemoteControlServer.JsonOptions);

    private static void SendTo(WebSocketSession client, WsEvent ev) =>
        client.TrySendJson(ev, RemoteControlServer.JsonOptions);

    public void Dispose() => Hub.Dispose();
}
