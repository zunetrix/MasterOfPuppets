using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.RemoteControl;

namespace MasterOfPuppets;

internal class RemoteControlSettingsWidget : Widget {
    // takes Plugin (not RemoteControlServer): the server/tunnel/client instances are recreated at runtime
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly RemoteControlHost _remoteControlHost;

    public RemoteControlSettingsWidget(Configuration config, ConfigSync configSync, RemoteControlHost remoteControlHost) {
        _config = config;
        _configSync = configSync;
        _remoteControlHost = remoteControlHost;
    }

    public override void Draw() {
        var cfg = _config;

        // Server
        if (ImUi.Section("Remote Control Server")) {
            using (ImUi.Card("Server", FontAwesomeIcon.Server)) {
                var enabled = cfg.RemoteControlEnabled;
                if (ImGui.Checkbox("Enable Remote Control##RCEnabled", ref enabled)) {
                    cfg.RemoteControlEnabled = enabled;
                    cfg.Save();
                    _remoteControlHost.RefreshServer();
                }
                ImUi.HelpMarker(
                    "Starts a local HTTP server that exposes a REST API and WebSocket endpoint.\n" +
                    "Allows controlling the plugin from a web browser");

                ImGui.Spacing();

                // Port
                ImGui.Text("Port");
                ImGui.SameLine();
                ImGui.SetNextItemWidth(100);
                var port = cfg.RemoteControlPort;
                if (ImGui.InputInt("##RCPort", ref port))
                    cfg.RemoteControlPort = port; // live clamp on deactivate

                if (ImGui.IsItemDeactivatedAfterEdit()) {
                    cfg.RemoteControlPort = Math.Clamp(cfg.RemoteControlPort, 1024, 65535);
                    cfg.Save();
                    if (cfg.RemoteControlEnabled)
                        _remoteControlHost.RefreshServer();
                }

                ImGui.Spacing();

                // Token
                ImGui.Text("API Token");
                ImUi.HelpMarker(
                    "Clients must include this token as 'Authorization: Bearer <token>' header\n" +
                    "Leave empty to allow unauthenticated access (localhost only)");

                var displayToken = cfg.RemoteControlToken ?? string.Empty;
                ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - 160);
                using (ImRaii.Disabled())
                    ImGui.InputText("##RCToken", ref displayToken, 256,
                        ImGuiInputTextFlags.Password | ImGuiInputTextFlags.ReadOnly);

                ImGui.SameLine();
                using (ImRaii.Disabled(string.IsNullOrWhiteSpace(cfg.RemoteControlToken))) {
                    if (ImGui.Button("Copy##RCTokenCopy"))
                        ImGui.SetClipboardText(cfg.RemoteControlToken);
                }

                ImGui.SameLine();
                if (ImGui.Button("Regenerate##RCTokenRegen")) {
                    _remoteControlHost.RegenerateToken();
                    if (cfg.RemoteControlEnabled)
                        _remoteControlHost.RefreshServer();
                }

                ImGui.Spacing();

                // Services table
                if (cfg.RemoteControlEnabled) {
                    DrawServicesTable(cfg);
                    DrawConnectedClientsTable();
                }
            }

            ImGui.Spacing();

            // Tunnel
            using (ImUi.Card("HTTP Tunnel", FontAwesomeIcon.Globe)) {
                using (ImRaii.Disabled(!cfg.RemoteControlEnabled)) {
                    var tunnelEnabled = cfg.TunnelEnabled;
                    if (ImGui.Checkbox("Enable Tunnel##TunnelEnabled", ref tunnelEnabled)) {
                        cfg.TunnelEnabled = tunnelEnabled;
                        cfg.Save();
                        _remoteControlHost.RefreshTunnel();
                    }
                }
                ImUi.HelpMarker(
                    "Runs an external tunnel process (Cloudflare or NGROK) to expose the\n" +
                    "local server via a public HTTPS URL. Requires the tunnel binary to be installed. (if you install the tunnel while game is open you will need restart the game client)");

                if (!cfg.RemoteControlEnabled) {
                    ImGui.SameLine();
                    ImGui.TextDisabled("(enable Remote Control first)");
                }

                ImGui.Spacing();
                ImGui.Text("Tunnel Command");
                ImUi.HelpMarker("Use {port} as a placeholder for the configured port.");

                var tunnelCmd = cfg.TunnelCommand ?? string.Empty;
                ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                if (ImGui.InputText("##TunnelCmd", ref tunnelCmd, 512))
                    cfg.TunnelCommand = tunnelCmd;

                if (ImGui.IsItemDeactivatedAfterEdit()) {
                    cfg.Save();
                    if (cfg.TunnelEnabled && cfg.RemoteControlEnabled)
                        _remoteControlHost.RefreshTunnel();
                }

                ImGui.Spacing();

                // Preset buttons
                if (ImGui.Button("Cloudflare##PresetCF")) {
                    cfg.TunnelCommand = "cloudflared tunnel --url http://localhost:{port}";
                    cfg.Save();
                    if (cfg.TunnelEnabled && cfg.RemoteControlEnabled)
                        _remoteControlHost.RefreshTunnel();
                }
                ImGui.SameLine();
                if (ImGui.Button("ngrok##PresetNgrok")) {
                    cfg.TunnelCommand = "ngrok http {port}";
                    cfg.Save();
                    if (cfg.TunnelEnabled && cfg.RemoteControlEnabled)
                        _remoteControlHost.RefreshTunnel();
                }
            }
        }

        ImGui.Spacing();
        ImGui.Spacing();

        // Client
        if (ImUi.Section("Client", defaultOpen: false)) {
            using (ImUi.Card("Client Mode", FontAwesomeIcon.Laptop)) {
                ImGui.TextWrapped(
                    "Connect this plugin instance to a remote server" +
                    "Received pluginCommand messages will be dispatched locally");

                ImGui.Spacing();

                var clientEnabled = cfg.RemoteControlClientEnabled;
                if (ImGui.Checkbox("Connect to server##ClientEnabled", ref clientEnabled)) {
                    cfg.RemoteControlClientEnabled = clientEnabled;
                    cfg.Save();
                    _remoteControlHost.RefreshClient();
                }
                ImUi.HelpMarker(
                    "When enabled, this instance acts as a client:\n" +
                    "it connects via WebSocket to the server and executes\n" +
                    "any 'pluginCommand' messages received from it.");

                ImGui.Spacing();

                ImGui.Text("Remote Server URL");
                ImUi.HelpMarker(
                    "The HTTP or HTTPS URL of the master's Remote Control Server.\n" +
                    "e.g. http://192.168.1.10:4782 or https://xxxx.trycloudflare.com");

                var clientUrl = cfg.RemoteControlClientUrl ?? string.Empty;
                ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                if (ImGui.InputText("##ClientUrl", ref clientUrl, 512))
                    cfg.RemoteControlClientUrl = clientUrl;
                if (ImGui.IsItemDeactivatedAfterEdit()) {
                    _configSync.Save();
                    if (cfg.RemoteControlClientEnabled)
                        _remoteControlHost.RefreshClient();
                }

                ImGui.Spacing();
                ImGui.Text("Remote Server Token");
                var clientToken = cfg.RemoteControlClientToken ?? string.Empty;
                ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - 100);
                bool tokenChanged = ImGui.InputText("##ClientToken", ref clientToken, 256,
                    ImGuiInputTextFlags.Password);
                if (tokenChanged) cfg.RemoteControlClientToken = clientToken;
                if (ImGui.IsItemDeactivatedAfterEdit()) {
                    _configSync.Save();

                    if (cfg.RemoteControlClientEnabled)
                        _remoteControlHost.RefreshClient();
                }

                ImGui.Spacing();

                // Status
                var clientStatus = _remoteControlHost.ClientStatus;
                var isConnected = _remoteControlHost.Client?.IsConnected == true;
                var statusColor = isConnected
                    ? new Vector4(.2f, .8f, .4f, 1f)
                    : new Vector4(.8f, .4f, .2f, 1f);
                ImGui.Text("Status:");
                ImGui.SameLine();
                using (ImRaii.PushColor(ImGuiCol.Text, statusColor))
                    ImGui.TextUnformatted(clientStatus);

                ImGui.SameLine();
                if (ImGui.Button("Reconnect##ClientReconnect"))
                    _remoteControlHost.RefreshClient();
            }
        }
    }

    // Services status table
    private void DrawServicesTable(Configuration cfg) {
        var serverUrl = $"http://localhost:{cfg.RemoteControlPort}/";
        var serverWsUrl = $"ws://localhost:{cfg.RemoteControlPort}/ws";
        var accessUrl = string.IsNullOrWhiteSpace(cfg.RemoteControlToken)
            ? serverUrl
            : serverUrl + "#token=" + Uri.EscapeDataString(cfg.RemoteControlToken);

        var tunnelUrl = _remoteControlHost.Tunnel?.PublicUrl;
        var tunnelWsUrl = tunnelUrl != null
            ? tunnelUrl.Replace("https://", "wss://").Replace("http://", "ws://") + "/ws"
            : null;
        var tunnelAccessUrl = string.IsNullOrWhiteSpace(cfg.RemoteControlToken) || tunnelUrl == null
            ? tunnelUrl
            : tunnelUrl + "/#server=" + Uri.EscapeDataString(tunnelUrl) +
              "&token=" + Uri.EscapeDataString(cfg.RemoteControlToken);

        var serverOk = _remoteControlHost.Server?.IsListening == true;
        var tunnelRunning = _remoteControlHost.Tunnel?.Status == TunnelStatus.Running;
        var tunnelStarting = _remoteControlHost.Tunnel?.Status == TunnelStatus.Starting;

        using var table = ImRaii.Table("##RCServicesTable", 5,
            ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit);
        if (!table) return;

        ImGui.TableSetupColumn("", ImGuiTableColumnFlags.WidthFixed, 28);
        ImGui.TableSetupColumn("Service", ImGuiTableColumnFlags.WidthFixed, 62);
        ImGui.TableSetupColumn("HTTP URL", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("WebSocket URL", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Actions", ImGuiTableColumnFlags.WidthFixed, 110);
        ImGui.TableHeadersRow();

        // Server row
        ImGui.TableNextRow();
        ImGui.TableNextColumn(); DrawStatusIcon(serverOk, false);
        ImGui.TableNextColumn(); ImGui.TextUnformatted("Local");
        ImGui.TableNextColumn(); ImGui.TextUnformatted(serverUrl);
        ImGui.TableNextColumn();
        ImGui.TextDisabled(serverWsUrl);
        if (!string.IsNullOrWhiteSpace(cfg.RemoteControlToken)) {
            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Copy, "##SrvWsCopy", "Copy WS URL"))
                ImGui.SetClipboardText(serverWsUrl + "?token=" + cfg.RemoteControlToken);
        }
        ImGui.TableNextColumn();
        DrawUrlActions("Srv", serverUrl, accessUrl, cfg.RemoteControlToken);

        // Docs row
        var docsUrl = serverUrl + "api/docs";
        ImGui.TableNextRow();
        ImGui.TableNextColumn(); DrawStatusIcon(serverOk, false);
        ImGui.TableNextColumn(); ImGui.TextUnformatted("API Docs");
        ImGui.TableNextColumn(); ImGui.TextUnformatted(docsUrl);
        ImGui.TableNextColumn(); ImGui.TextDisabled("-");
        ImGui.TableNextColumn();
        DrawUrlActions("Docs", docsUrl, docsUrl, string.Empty);

        // Tunnel row
        if (cfg.TunnelEnabled) {
            ImGui.TableNextRow();
            ImGui.TableNextColumn(); DrawStatusIcon(tunnelRunning, tunnelStarting);
            ImGui.TableNextColumn(); ImGui.TextUnformatted("Tunnel");
            ImGui.TableNextColumn();
            if (tunnelUrl != null) ImGui.TextUnformatted(tunnelUrl);
            else ImGui.TextDisabled("-");
            ImGui.TableNextColumn();
            if (tunnelWsUrl != null) {
                ImGui.TextDisabled(tunnelWsUrl);
                if (!string.IsNullOrWhiteSpace(cfg.RemoteControlToken)) {
                    ImGui.SameLine();
                    if (ImUi.IconButton(FontAwesomeIcon.Copy, "##TunWsCopy", "Copy WS URL"))
                        ImGui.SetClipboardText(tunnelWsUrl + "?token=" + cfg.RemoteControlToken);
                }
            } else {
                ImGui.TextDisabled("-");
            }
            ImGui.TableNextColumn();
            using (ImRaii.Disabled(tunnelUrl == null))
                DrawUrlActions("Tun", tunnelUrl ?? string.Empty, tunnelAccessUrl ?? string.Empty, cfg.RemoteControlToken);
        }
    }

    private void DrawConnectedClientsTable() {
        var clients = _remoteControlHost.Server?.WsManager.ActiveClients;
        if (clients == null) return;

        ImGui.Spacing();
        ImGui.TextUnformatted("Connected Clients");

        using var table = ImRaii.Table("##RCSClientsTable", 3,
            ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY,
            new Vector2(0, 150));
        if (!table) return;

        ImGui.TableSetupColumn("ID", ImGuiTableColumnFlags.WidthFixed, 30);
        // ImGui.TableSetupColumn("IP Address", ImGuiTableColumnFlags.WidthFixed, 100);
        ImGui.TableSetupColumn("Connected At", ImGuiTableColumnFlags.WidthFixed, 100);
        ImGui.TableSetupColumn("Client Name", ImGuiTableColumnFlags.WidthStretch);
        // ImGui.TableSetupColumn("UA", ImGuiTableColumnFlags.WidthFixed, 28);
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableHeadersRow();

        var any = false;
        foreach (var client in clients) {
            any = true;
            ImGui.TableNextRow();

            // ID
            ImGui.TableNextColumn();
            ImUi.IconButton(FontAwesomeIcon.IdBadge, $"##ID_{client.Id}");
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(client.Id.ToString());

            // IP
            // ImGui.TableNextColumn();
            // ImGui.TextUnformatted(client.IpAddress);

            // Connected At
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(client.ConnectedAt.ToString("HH:mm:ss"));

            // Name
            ImGui.TableNextColumn();
            string ua = client.UserAgent ?? "Unknown";
            string name = ua;
            if (ua.StartsWith("MasterOfPuppets / ")) {
                name = ua.Substring("MasterOfPuppets / ".Length);
            }
            ImGui.TextWrapped(name);

            // UA
            // ImGui.TableNextColumn();
            // ImUi.IconButton(FontAwesomeIcon.InfoCircle, $"##UA_{client.Id}");
            // if (ImGui.IsItemHovered()) ImGui.SetTooltip(ua);
        }

        if (!any) {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TableNextColumn();
            ImGui.TableNextColumn();
            ImGui.TextDisabled("No clients connected");
        }
    }

    private static void DrawUrlActions(string id, string url, string accessUrl, string token) {
        if (ImUi.IconButton(FontAwesomeIcon.Copy, $"##{id}Copy", "Copy URL")) ImGui.SetClipboardText(url);

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.ExternalLinkAlt, $"##{id}Open", "Open in browser")) WindowsApi.OpenUrl(accessUrl);

        if (!string.IsNullOrWhiteSpace(token)) {
            ImGui.SameLine();
            if (ImUi.IconButton(FontAwesomeIcon.Link, $"##{id}Token", "Copy Access URL")) ImGui.SetClipboardText(accessUrl);
        }
    }

    private static void DrawStatusIcon(bool green, bool yellow) {
        var col = green ? new Vector4(.2f, .8f, .4f, 1f)
                : yellow ? new Vector4(.9f, .7f, .2f, 1f)
                : new Vector4(.8f, .2f, .2f, 1f);
        using (ImRaii.PushColor(ImGuiCol.Text, col))
        using (ImRaii.PushFont(UiBuilder.IconFont))
            ImGui.Text(green ? FontAwesomeIcon.Check.ToIconString()
                     : yellow ? FontAwesomeIcon.Sync.ToIconString()
                     : FontAwesomeIcon.Times.ToIconString());
    }
}
