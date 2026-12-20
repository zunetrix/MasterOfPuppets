using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Tasks;

using MasterOfPuppets.Ipc;
using MasterOfPuppets.Util;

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
    private readonly PublicBoard _board;
    public readonly RemoteControlWebSocketManager WsManager;

    /// <summary>Public board API: no token, only the actions the admin published (by id).</summary>
    public const string PublicApiPrefix = "/api/public/v1/";

    private HttpServer? _server;

    public bool IsListening => _server?.IsListening == true;
    public string StatusMessage { get; private set; } = "Stopped";

    internal static readonly JsonSerializerOptions JsonOptions = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly Func<string?> _publicUrl;

    /// <param name="publicUrl">The tunnel's public address, when a tunnel is up (for links to share).</param>
    public RemoteControlServer(Configuration config, IpcProvider ipcProvider, MacroHandler macroHandler, MacroManager macroManager,
        RemoteCommandDispatcher dispatcher, PublicBoard board, Func<string?> publicUrl) {
        _publicUrl = publicUrl;
        _config = config;
        _ipcProvider = ipcProvider;
        _macroHandler = macroHandler;
        _macroManager = macroManager;
        _dispatcher = dispatcher;
        _board = board;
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
            .MapAssets(RemoteControlWebAssets.TryGet, (request, response) =>
                response.WithHeader("Content-Security-Policy", ContentSecurityPolicy(FrameAncestorsFor(request.Path))))
            .MapWebSocket("/ws", WsManager.Hub.HandleAsync, wsAuth)
            // before /api/: the public board needs no token
            .MapPrefix(PublicApiPrefix, RoutePublicAsync)
            .MapPrefix("/api/", api.HandleAsync, apiAuth);

        var server = new HttpServer(router, new HttpServerOptions {
            Port = port,
            DefaultHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                ["Cache-Control"] = "no-store",
                ["Access-Control-Allow-Origin"] = "*",
                ["X-Content-Type-Options"] = "nosniff",
                ["Referrer-Policy"] = "no-referrer",
                ["Content-Security-Policy"] = ContentSecurityPolicy(FrameAncestorsPolicy.None),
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

    // Public board: GET board, POST actions/{id}. Nothing else is reachable without the token.
    private async Task<HttpResponse> RoutePublicAsync(HttpRequest request) {
        var route = request.Path[PublicApiPrefix.Length..];

        if (request.Method == "GET" && route == "board") {
            PublicBoardResponse? view = null;
            await DalamudApi.Framework.RunOnFrameworkThread(() => {
                if (_board.Board.Enabled) view = _board.PublicView();
            });
            return view == null ? BoardDisabled() : Json(200, view);
        }

        if (request.Method == "POST" && route.StartsWith("actions/", StringComparison.Ordinal)) {
            if (!int.TryParse(route["actions/".Length..], out var id))
                return HttpResponse.Error(400, "invalid_request", "Invalid action id.");

            string? command = null;
            var enabled = false;
            await DalamudApi.Framework.RunOnFrameworkThread(() => {
                enabled = _board.Board.Enabled;
                command = _board.Execute(id);
            });
            if (!enabled) return BoardDisabled();
            if (command == null) return HttpResponse.Error(404, "not_found", "Unknown or disabled action.");

            // remote clients (client mode) run it on their machines too
            WsManager.BroadcastPluginCommand(RemoteCommandDispatcher.BroadcastAll(command));
            return Json(200, CommandResult.Success());
        }

        return HttpResponse.Error(404, "not_found", $"Unknown endpoint: {request.Method} {request.Path}");
    }

    /// <summary>
    /// Only the public /board page may be framed, and only by the sites the admin set. The controller, the docs
    /// and every API stay 'none', so a page holding the token can never sit inside someone else's site.
    /// </summary>
    private string FrameAncestorsFor(string path) =>
        path is "/board" or "/board/"
            ? FrameAncestorsPolicy.Build(_config.PublicBoard.EmbedOrigins)
            : FrameAncestorsPolicy.None;

    // icons come from XIVAPI; the controller may talk to another server given in its link (#server=)
    private static string ContentSecurityPolicy(string frameAncestors) =>
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data: https://v2.xivapi.com; connect-src 'self' http: https: ws: wss:; " +
        "object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors " + frameAncestors;

    private static HttpResponse BoardDisabled() => HttpResponse.Error(404, "board_disabled", "The board is off.");

    private void MapApi(HttpRouter api) {
        // Public board management (token): the whole board, commands included
        api.MapGet("/api/v1/board", async _ => {
            PublicBoardAdminDto view = default!;
            await DalamudApi.Framework.RunOnFrameworkThread(() => { view = _board.AdminView(); });
            return Json(200, view);
        });

        // Replaces what is given: enabled, title, actions (the whole list)
        api.Map("PUT", "/api/v1/board", async request => {
            var body = ReadJson<PublicBoardAdminDto>(request);
            if (body == null) return BodyRequired();
            PublicBoardAdminDto view = default!;
            await DalamudApi.Framework.RunOnFrameworkThread(() => {
                _board.Replace(body);
                _config.Save();
                view = _board.AdminView();
            });
            return Json(200, view);
        });

        api.MapPost("/api/v1/board/import-emotes", async _ => {
            var added = 0;
            PublicBoardAdminDto view = default!;
            await DalamudApi.Framework.RunOnFrameworkThread(() => {
                added = _board.ImportUnlockedEmotes();
                if (added > 0) _config.Save();
                view = _board.AdminView();
            });
            return Json(200, new BoardImportResponse { Added = added, Board = view });
        });

        api.MapGet("/api/v1/status", _ => {
            var current = _macroHandler.MacroCurrentId;
            var status = new StatusResponse {
                CharacterName = DalamudApi.ClientState.IsLoggedIn ? DalamudApi.PlayerState.CharacterName : null,
                IsLoggedIn = DalamudApi.ClientState.IsLoggedIn,
                MacroRunning = current != null,
                CurrentMacro = current,
                ConnectedClients = WsManager.ConnectedClients,
                BoardEnabled = _config.PublicBoard.Enabled,
                PublicUrl = _publicUrl()?.TrimEnd('/'),
            };
            return Task.FromResult(Json(200, status));
        });

        // Stops macros and movement on every client, remote ones included
        api.MapPost("/api/v1/stop", async _ => {
            await DalamudApi.Framework.RunOnFrameworkThread(() => _ipcProvider.StopAllExecution());
            // inline broadcasts run beside the macro queue, so this stops a running macro on every remote client
            WsManager.BroadcastPluginCommand(RemoteCommandDispatcher.BroadcastAll("/mop stop"));
            return Json(200, CommandResult.Success());
        });

        // Slash command reference, for the controller's autocomplete
        api.MapGet("/api/v1/commands", _ => {
            var commands = MopCommandsHelper.SlashCommands
                .Select(a => new CommandEntry {
                    Command = a.TextCommand,
                    Insert = string.IsNullOrWhiteSpace(a.SuggestionCommand) ? a.TextCommand : a.SuggestionCommand,
                    Group = a.SubCategory == MopActionSubCategory.None ? a.Category.DisplayName() : a.SubCategory.DisplayName(),
                    Example = a.Example,
                    Notes = a.Notes,
                })
                .ToArray();
            return Task.FromResult(Json(200, new CommandsResponse { Commands = commands }));
        });

        // Characters and groups, for mopbrc / mopbrg
        api.MapGet("/api/v1/targets", async _ => {
            TargetsResponse targets = default!;
            await DalamudApi.Framework.RunOnFrameworkThread(() => {
                targets = new TargetsResponse {
                    Characters = _config.Characters.Select(c => c.Name).Where(n => !string.IsNullOrWhiteSpace(n)).ToArray(),
                    Groups = _config.CidsGroups.Select(g => g.Name).Where(n => !string.IsNullOrWhiteSpace(n)).ToArray(),
                };
            });
            return Json(200, targets);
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
            WsManager.BroadcastPluginCommand(RemoteCommandDispatcher.BroadcastAll(body.Cmd));
            return Json(200, CommandResult.Success());
        });

        api.MapPost("/api/v1/broadcast/char", async request => {
            var body = ReadJson<BroadcastCharRequest>(request);
            if (body == null) return BodyRequired();
            await DalamudApi.Framework.RunOnFrameworkThread(() => {
                _ipcProvider.EnqueueCharacterMacroActions(body.Cmd, body.Character);
            });
            WsManager.BroadcastPluginCommand(RemoteCommandDispatcher.BroadcastCharacter(body.Character, body.Cmd));
            return Json(200, CommandResult.Success());
        });

        api.MapPost("/api/v1/broadcast/group", async request => {
            var body = ReadJson<BroadcastGroupRequest>(request);
            if (body == null) return BodyRequired();
            await DalamudApi.Framework.RunOnFrameworkThread(() => {
                _ipcProvider.EnqueueGroupMacroActions(body.Cmd, body.Group);
            });
            WsManager.BroadcastPluginCommand(RemoteCommandDispatcher.BroadcastGroup(body.Group, body.Cmd));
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

            if (ex != null) return HttpResponse.Error(400, "invalid_request", ex.Message);

            // remote clients look the macro up by name in their own config
            var forward = "/mop run " + RemoteCommandDispatcher.Quote(body.Macro) +
                (string.IsNullOrWhiteSpace(body.Vars) ? string.Empty : " " + body.Vars.Trim());
            WsManager.BroadcastPluginCommand(forward);
            return Json(200, CommandResult.Success());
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
