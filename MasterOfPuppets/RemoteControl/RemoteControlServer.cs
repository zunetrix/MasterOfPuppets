using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Tasks;

using MasterOfPuppets.Ipc;
using MasterOfPuppets.Util;

using ZuneCommon.Web;

namespace MasterOfPuppets.RemoteControl;

/// <summary>
/// Remote control routes on the shared <see cref="HttpServer"/>:
///  - Serves static web UI assets (GET /, /app.js, /styles.css, /api/docs).
///  - Exposes a REST API under /api/v1/ (commands, broadcast, status, macros).
///  - Upgrades GET /ws to a WebSocket connection managed by <see cref="RemoteControlWebSocketManager"/>.
///
/// Only one instance can bind to a given port at a time; a failed bind (port in use)
/// is caught and surfaced via <see cref="StatusMessage"/>.
/// </summary>
internal sealed class RemoteControlServer : IDisposable {
    private readonly Configuration _config;
    private readonly IpcProvider _ipcProvider;
    private readonly MacroHandler _macroHandler;
    private readonly MacroManager _macroManager;
    private readonly RemoteCommandDispatcher _dispatcher;
    public readonly RemoteControlWebSocketManager WsManager;

    private HttpServer? _server;

    public bool IsListening => _server?.IsListening == true;
    public string StatusMessage { get; private set; } = "Stopped";

    internal static readonly JsonSerializerOptions JsonOptions = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public RemoteControlServer(Configuration config, IpcProvider ipcProvider, MacroHandler macroHandler, MacroManager macroManager, RemoteCommandDispatcher dispatcher) {
        _config = config;
        _ipcProvider = ipcProvider;
        _macroHandler = macroHandler;
        _macroManager = macroManager;
        _dispatcher = dispatcher;
        WsManager = new RemoteControlWebSocketManager(_dispatcher);
    }

    public void Start(int port, string token) {
        // no token configured → open
        var apiAuth = new BearerTokenAuthorizer(() => token) { AllowWhenTokenEmpty = true };
        // browsers cannot set custom headers on a WebSocket: accept the token via query param too
        var wsAuth = new BearerTokenAuthorizer(() => token) { AllowWhenTokenEmpty = true, AllowQueryToken = true };

        var api = new HttpRouter {
            NotFound = request => Task.FromResult(
                HttpResponse.Error(404, "not_found", $"Unknown endpoint: {request.Method} {request.Path}")),
        };
        MapApi(api);

        var router = new HttpRouter {
            NotFound = _ => Task.FromResult(HttpResponse.Error(404, "not_found", "Unknown path.")),
        }
            .MapAssets(RemoteControlWebAssets.TryGet)
            .MapWebSocket("/ws", WsManager.Hub.HandleAsync, wsAuth)
            .MapPrefix("/api/", api.HandleAsync, apiAuth);

        var server = new HttpServer(router, new HttpServerOptions {
            Port = port,
            DefaultHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                ["Cache-Control"] = "no-store",
                ["Access-Control-Allow-Origin"] = "*",
            },
            Log = DalamudApi.PluginLog,
            LogName = "RemoteControl",
        });

        try {
            server.Start();
            _server = server;
            StatusMessage = $"Listening on http://127.0.0.1:{port}/";
            DalamudApi.PluginLog.Information($"[RemoteControl] {StatusMessage}");
        } catch (SocketException ex) {
            server.Dispose();
            StatusMessage = $"Failed to start: {ex.Message}";
            DalamudApi.PluginLog.Warning($"[RemoteControl] {StatusMessage}");
        }
    }

    private void MapApi(HttpRouter api) {
        api.MapGet("/api/v1/status", _ => {
            var status = new StatusResponse {
                CharacterName = DalamudApi.ClientState.IsLoggedIn ? DalamudApi.PlayerState.CharacterName : null,
                IsLoggedIn = DalamudApi.ClientState.IsLoggedIn,
                MacroRunning = _macroHandler.MacroCurrentId != null,
                ConnectedClients = WsManager.ConnectedClients,
            };
            return Task.FromResult(Json(200, status));
        });

        api.MapGet("/api/v1/macros", _ => {
            var macros = _config.Macros
                .Select((m, i) => new MacroEntry {
                    Index = i,
                    Name = m.Name ?? string.Empty,
                    Tags = m.Tags?.ToArray() ?? [],
                })
                .ToArray();
            return Task.FromResult(Json(200, new MacrosResponse { Macros = macros }));
        });

        // Executes locally on master AND broadcasts to all connected plugin-WS-clients.
        api.MapPost("/api/v1/command", async request => {
            var body = ReadJson<CommandRequest>(request);
            if (body == null) return BodyRequired();
            CommandResult result = default!;
            await DalamudApi.Framework.RunOnFrameworkThread(() => { result = _dispatcher.Dispatch(body.Cmd); });
            if (result.Ok) WsManager.BroadcastPluginCommand(body.Cmd);
            return Json(result.Ok ? 200 : 400, result);
        });

        api.MapPost("/api/v1/broadcast", async request => {
            var body = ReadJson<BroadcastRequest>(request);
            if (body == null) return BodyRequired();
            await DalamudApi.Framework.RunOnFrameworkThread(() => {
                _ipcProvider.EnqueueMacroActions(body.Cmd, includeSelf: true);
            });
            return Json(200, CommandResult.Success());
        });

        api.MapPost("/api/v1/broadcast/char", async request => {
            var body = ReadJson<BroadcastCharRequest>(request);
            if (body == null) return BodyRequired();
            await DalamudApi.Framework.RunOnFrameworkThread(() => {
                _ipcProvider.EnqueueCharacterMacroActions(body.Cmd, body.Character);
            });
            return Json(200, CommandResult.Success());
        });

        api.MapPost("/api/v1/broadcast/group", async request => {
            var body = ReadJson<BroadcastGroupRequest>(request);
            if (body == null) return BodyRequired();
            await DalamudApi.Framework.RunOnFrameworkThread(() => {
                _ipcProvider.EnqueueGroupMacroActions(body.Cmd, body.Group);
            });
            return Json(200, CommandResult.Success());
        });

        api.MapPost("/api/v1/macro/run", async request => {
            var body = ReadJson<RunMacroRequest>(request);
            if (body == null || string.IsNullOrWhiteSpace(body.Macro))
                return HttpResponse.Error(400, "invalid_request", "Field 'macro' (name or index) is required.");

            Exception? ex = null;
            await DalamudApi.Framework.RunOnFrameworkThread(() => {
                try {
                    int idx = _macroManager.FindMacroIndex(body.Macro);
                    var inlineVars = string.IsNullOrWhiteSpace(body.Vars)
                        ? null
                        : ArgumentParser.ParseInlineVars(body.Vars);
                    _ipcProvider.RunMacro(idx, inlineVars, includeSelf: true);
                } catch (Exception e) { ex = e; }
            });

            return ex != null
                ? HttpResponse.Error(400, "invalid_request", ex.Message)
                : Json(200, CommandResult.Success());
        });

        // Sends any text directly to the game chat box - identical to typing it in-game.
        // "/clap"  → emote, "/p hello" → party, plain text → say, etc.
        api.MapPost("/api/v1/chat", async request => {
            var body = ReadJson<ChatRequest>(request);
            if (body == null || string.IsNullOrWhiteSpace(body.Message))
                return HttpResponse.Error(400, "invalid_request", "Field 'message' is required.");

            Exception? chatEx = null;
            await DalamudApi.Framework.RunOnFrameworkThread(() => {
                try {
                    Chat.SendMessageNow(body.Message);
                } catch (Exception e) { chatEx = e; }
            });

            return chatEx != null
                ? HttpResponse.Error(400, "invalid_request", chatEx.Message)
                : Json(200, CommandResult.Success());
        });
    }

    // HTTP helpers

    /// <summary>The body as <typeparamref name="T"/>, or null when it is empty or not valid JSON.</summary>
    private static T? ReadJson<T>(HttpRequest request) where T : class {
        if (request.Body.Length == 0) return null;
        try {
            return JsonSerializer.Deserialize<T>(request.Body, JsonOptions);
        } catch (JsonException) {
            return null;
        }
    }

    private static HttpResponse Json<T>(int status, T value) => HttpResponse.Json(status, value, JsonOptions);

    private static HttpResponse BodyRequired() => HttpResponse.Error(400, "invalid_request", "Body required.");

    // Lifecycle
    public void Dispose() {
        StatusMessage = "Stopped";
        WsManager.Dispose();
        _server?.Dispose();
        _server = null;
    }
}
