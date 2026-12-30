using System;
using System.Collections.Generic;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.RemoteControl;

namespace MasterOfPuppets;

/// <summary>
/// Remote control settings, laid out like MidiBard's: server card (toggles, port, token, one table with every page
/// and socket the server exposes), tunnel command, client mode and connected clients.
/// </summary>
internal partial class RemoteControlSettingsWidget : Widget {
    private const string EnableServerFirstHint = "(enable Remote Control first)";

    // takes the host (not RemoteControlServer): the server/tunnel/client instances are recreated at runtime
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly RemoteControlHost _remoteControlHost;
    private readonly FileDialogService _fileDialogs;
    private readonly PublicBoard _board;

    // the port while it is being edited: the server restarts once, when the edit ends
    private int? _editedPort;

    public RemoteControlSettingsWidget(Configuration config, ConfigSync configSync, RemoteControlHost remoteControlHost, FileDialogService fileDialogs, PublicBoard board) {
        _config = config;
        _configSync = configSync;
        _remoteControlHost = remoteControlHost;
        _fileDialogs = fileDialogs;
        _board = board;
    }

    public override void Draw() {
        var cfg = _config;

        DrawServerSection(cfg);
        ImGui.Spacing();
        DrawBoardSection(cfg);
        ImGui.Spacing();
        DrawTunnelSection(cfg);
        ImGui.Spacing();
        DrawClientSection(cfg);
        ImGui.Spacing();
        DrawConnectedClientsSection(cfg);
    }

    // Server: toggles, port, token and every URL the server exposes
    private void DrawServerSection(Configuration cfg) {
        using var card = ImUi.CollapsibleCard("Server##RCServerHeader", FontAwesomeIcon.Server, defaultOpen: true);
        if (!card.Open) return;

        var enabled = cfg.RemoteControlEnabled;
        if (ImUi.SettingToggle("Enable Remote Control##RCEnabled", ref enabled,
                "Starts a local HTTP server that exposes a REST API and WebSocket endpoint.\n" +
                "Allows controlling the plugin from a web browser")) {
            cfg.RemoteControlEnabled = enabled;
            cfg.Save();
            _remoteControlHost.RefreshServer();
        }
        if (cfg.RemoteControlEnabled)
            DrawStatusLine(ServerState, _remoteControlHost.ServerStatus);

        var port = _editedPort ?? cfg.RemoteControlPort;
        if (ImUi.SettingInt("Port##RCPort", ref port, 1024, 65535, 4782))
            _editedPort = port;
        if (_editedPort is { } editedPort && !ImUi.SettingFieldActive) {
            _editedPort = null;
            if (editedPort != cfg.RemoteControlPort) {
                cfg.RemoteControlPort = editedPort;
                cfg.Save();
                if (cfg.RemoteControlEnabled)
                    _remoteControlHost.RefreshServer();
            }
        }

        var tokenHelp =
            "Clients must include this token as 'Authorization: Bearer <token>' header\n" +
            "Regenerate it to revoke every link already shared (the public board needs no token)";
        if (RemoteControlUi.TokenField("API Token", cfg.RemoteControlToken, tokenHelp)) {
            _remoteControlHost.RegenerateToken();
            if (cfg.RemoteControlEnabled)
                _remoteControlHost.RefreshServer();
        }

        DrawTunnelToggle(cfg);

        if (!cfg.RemoteControlEnabled)
            return;

        ImGui.Spacing();
        RemoteControlUi.EndpointsTable("##RCEndpointsTable", BuildEndpoints(cfg));
        ImGui.Spacing();
    }

    // Tunnel on/off lives in the Server section, next to the server toggle it depends on.
    private void DrawTunnelToggle(Configuration cfg) {
        using (ImRaii.Disabled(!cfg.RemoteControlEnabled)) {
            var tunnelEnabled = cfg.TunnelEnabled;
            if (ImUi.SettingToggle("Enable Tunnel##TunnelEnabled", ref tunnelEnabled,
                    "Runs an external tunnel process (Cloudflare or NGROK) to expose the\n" +
                    "local server via a public HTTPS URL. Requires the tunnel binary to be installed.\n" +
                    "If you install the tunnel while the game is open, restart the game client.")) {
                cfg.TunnelEnabled = tunnelEnabled;
                cfg.Save();
                _remoteControlHost.RefreshTunnel();
            }
        }

        if (!cfg.RemoteControlEnabled)
            ImGui.TextDisabled(EnableServerFirstHint);
        else if (cfg.TunnelEnabled)
            DrawStatusLine(TunnelState, _remoteControlHost.TunnelStatus);
    }

    // below the toggle it belongs to
    private static void DrawStatusLine(ServiceState state, string status) {
        RemoteControlUi.StatusIcon(state, status);
        ImGui.SameLine();
        ImGui.TextDisabled(status);
    }

    // Tunnel command: set once, so it sits in its own collapsed section.
    private void DrawTunnelSection(Configuration cfg) {
        using var card = ImUi.CollapsibleCard("Tunnel settings##RCTunnelHeader", FontAwesomeIcon.NetworkWired, defaultOpen: false);
        if (!card.Open) return;

        var tunnelCmd = cfg.TunnelCommand ?? string.Empty;
        var committed = RemoteControlUi.TunnelCommandEditor(ref tunnelCmd, fileDialog: _fileDialogs.FileDialogManager);
        cfg.TunnelCommand = tunnelCmd;
        if (committed) {
            cfg.Save();
            if (cfg.TunnelEnabled && cfg.RemoteControlEnabled)
                _remoteControlHost.RefreshTunnel();
        }

        ImGui.Spacing();
    }

    private void DrawClientSection(Configuration cfg) {
        using var card = ImUi.CollapsibleCard("Client Mode##RCClientHeader", FontAwesomeIcon.Laptop, defaultOpen: false);
        if (!card.Open) return;

        ImGui.TextWrapped(
            "Connect this plugin instance to a remote server. " +
            "Received pluginCommand messages will be dispatched locally.");

        ImGui.Spacing();

        var clientEnabled = cfg.RemoteControlClientEnabled;
        if (ImUi.SettingToggle("Connect to server##ClientEnabled", ref clientEnabled,
                "When enabled, this instance acts as a client:\n" +
                "it connects via WebSocket to the server and executes\n" +
                "any 'pluginCommand' messages received from it.")) {
            cfg.RemoteControlClientEnabled = clientEnabled;
            cfg.Save();
            _remoteControlHost.RefreshClient();
        }

        if (cfg.RemoteControlClientEnabled) {
            var clientState = _remoteControlHost.Client?.IsConnected == true ? ServiceState.Ok
                : _remoteControlHost.Client != null ? ServiceState.Busy
                : ServiceState.Off;
            DrawStatusLine(clientState, _remoteControlHost.ClientStatus);
        }

        using (ImUi.SettingBlock("Remote Server URL",
                   "The HTTP or HTTPS URL of the master's Remote Control Server.\n" +
                   "e.g. http://192.168.1.10:4782 or https://xxxx.trycloudflare.com")) {
            var clientUrl = cfg.RemoteControlClientUrl ?? string.Empty;
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
            if (ImGui.InputText("##ClientUrl", ref clientUrl, 512))
                cfg.RemoteControlClientUrl = clientUrl;
            if (ImGui.IsItemDeactivatedAfterEdit())
                SaveClientServer(cfg);
        }

        using (ImUi.SettingBlock("Remote Server Token")) {
            var clientToken = cfg.RemoteControlClientToken ?? string.Empty;
            var style = ImGui.GetStyle();
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize("Reconnect").X - style.FramePadding.X * 2 - style.ItemSpacing.X);
            if (ImGui.InputText("##ClientToken", ref clientToken, 256, ImGuiInputTextFlags.Password))
                cfg.RemoteControlClientToken = clientToken;
            if (ImGui.IsItemDeactivatedAfterEdit())
                SaveClientServer(cfg);

            ImGui.SameLine();
            if (ImGui.Button("Reconnect##ClientReconnect"))
                _remoteControlHost.RefreshClient();
        }

        ImGui.Spacing();
    }

    private void SaveClientServer(Configuration cfg) {
        _configSync.Save();
        if (cfg.RemoteControlClientEnabled)
            _remoteControlHost.RefreshClient();
    }

    private void DrawConnectedClientsSection(Configuration cfg) {
        var clients = _remoteControlHost.Server?.WsManager.ActiveClients;
        var count = _remoteControlHost.Server?.WsManager.ConnectedClients ?? 0;
        using var card = ImUi.CollapsibleCard($"Connected Clients ({count})###RCClientsHeader", FontAwesomeIcon.Users, defaultOpen: false);
        if (!card.Open) return;

        if (!cfg.RemoteControlEnabled || clients == null) {
            ImGui.TextDisabled(EnableServerFirstHint);
            return;
        }

        using var table = ImRaii.Table("##RCClientsTable", 3,
            ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp);
        if (!table) return;

        ImGui.TableSetupColumn("ID", ImGuiTableColumnFlags.WidthFixed, 30);
        ImGui.TableSetupColumn("Client Name");
        ImGui.TableSetupColumn("Connected At", ImGuiTableColumnFlags.WidthFixed, 90);
        ImGui.TableHeadersRow();

        var any = false;
        foreach (var client in clients) {
            any = true;
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            ImUi.IconButton(FontAwesomeIcon.IdBadge, $"##ID_{client.Id}");
            if (ImGui.IsItemHovered()) ImUi.ToolTip($"{client.Id}\n{client.RemoteAddress}\n{client.UserAgent}");

            ImGui.TableNextColumn();
            const string pluginPrefix = "MasterOfPuppets / ";
            var name = client.UserAgent.StartsWith(pluginPrefix, StringComparison.Ordinal)
                ? client.UserAgent[pluginPrefix.Length..]
                : client.UserAgent;
            ImGui.TextWrapped(name);

            ImGui.TableNextColumn();
            ImGui.Text(client.ConnectedAt.ToString("HH:mm:ss"));
        }

        if (!any) {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextDisabled("-");
            ImGui.TableNextColumn();
            ImGui.TextDisabled("No clients connected");
            ImGui.TableNextColumn();
            ImGui.TextDisabled("-");
        }
    }

    // Every page and socket of the server: controller, API docs and WebSocket, locally and through the tunnel.
    private List<WebEndpoint> BuildEndpoints(Configuration cfg) {
        var token = cfg.RemoteControlToken;
        var hasToken = !string.IsNullOrWhiteSpace(token);
        var encodedToken = hasToken ? Uri.EscapeDataString(token!) : string.Empty;

        var serverStatus = _remoteControlHost.ServerStatus;
        var serverState = ServerState;
        var localBase = $"http://localhost:{cfg.RemoteControlPort}";
        var controllerUrl = localBase + "/";
        var controllerAccessUrl = hasToken ? controllerUrl + "#token=" + encodedToken : null;
        var wsUrl = RemoteControlUi.WebSocketUrl(localBase, "/ws");

        var endpoints = new List<WebEndpoint> {
            new("Controller", false, controllerUrl, controllerAccessUrl, controllerAccessUrl, serverStatus, serverState),
        };

        var tunnelUrl = _remoteControlHost.Tunnel?.PublicUrl?.TrimEnd('/');
        var tunnelStatus = _remoteControlHost.TunnelStatus;
        var tunnelState = TunnelState;
        if (cfg.TunnelEnabled) {
            // the web UI reads the server and token from the hash, so a link through the tunnel works as is
            var tunnelAccessUrl = hasToken && tunnelUrl != null
                ? tunnelUrl + "/#server=" + Uri.EscapeDataString(tunnelUrl) + "&token=" + encodedToken
                : null;
            endpoints.Add(new("Controller", true, tunnelUrl, tunnelAccessUrl, tunnelAccessUrl, tunnelStatus, tunnelState));
        }

        // public board: no token, so the plain URL is the link to share
        var boardOff = !cfg.PublicBoard.Enabled;
        endpoints.Add(new("Board", false, localBase + "/board", localBase + "/board", null, serverStatus, serverState, Dimmed: boardOff));
        if (cfg.TunnelEnabled) {
            var tunnelBoardUrl = tunnelUrl == null ? null : tunnelUrl + "/board";
            endpoints.Add(new("Board", true, tunnelBoardUrl, tunnelBoardUrl, null, tunnelStatus, tunnelState, Dimmed: boardOff));
        }

        endpoints.Add(new("API Docs", false, localBase + "/api/docs", null, null, serverStatus, serverState));

        endpoints.Add(new("WebSocket", false, wsUrl, null, hasToken ? wsUrl + "?token=" + encodedToken : null,
            serverStatus, serverState, CanOpen: false));

        if (cfg.TunnelEnabled) {
            var tunnelWsUrl = tunnelUrl == null ? null : RemoteControlUi.WebSocketUrl(tunnelUrl, "/ws");
            endpoints.Add(new("WebSocket", true, tunnelWsUrl, null,
                hasToken && tunnelWsUrl != null ? tunnelWsUrl + "?token=" + encodedToken : null,
                tunnelStatus, tunnelState, CanOpen: false));
        }

        return endpoints;
    }

    private ServiceState ServerState =>
        _remoteControlHost.Server?.IsListening == true ? ServiceState.Ok : ServiceState.Off;

    private ServiceState TunnelState => RemoteControlUi.StateOf(_remoteControlHost.Tunnel);
}
