using System;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using Lumina.Excel.Sheets;

using MasterOfPuppets.Ipc;

namespace MasterOfPuppets;

/// <summary>
/// The other clients, as <see cref="PeerNetwork"/> knows them. Presence is event driven (login, zone/job/party changes,
/// logout); the heartbeat and the auto ping are optional and the auto ping only runs while this page is shown.
/// </summary>
internal class PeerMonitorWidget : Widget {
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly PeerNetwork _peers;
    private readonly IpcProvider _ipcProvider;
    private DateTime _nextAutoPing;

    public PeerMonitorWidget(Configuration config, ConfigSync configSync, PeerNetwork peers, IpcProvider ipcProvider) {
        _config = config;
        _ipcProvider = ipcProvider;
        _configSync = configSync;
        _peers = peers;
    }

    public override void OnShow() {
        // fresh data on open; the auto ping counts from here
        _peers.Ping();
        _nextAutoPing = DateTime.UtcNow + TimeSpan.FromSeconds(Math.Max(1, _config.PeerMonitorAutoPingSeconds));
        base.OnShow();
    }

    public override void Draw() {
        var now = DateTime.UtcNow;
        if (_config.PeerMonitorAutoPingSeconds > 0 && now >= _nextAutoPing) {
            _nextAutoPing = now + TimeSpan.FromSeconds(_config.PeerMonitorAutoPingSeconds);
            _peers.Ping();
        }

        DrawToolbar();
        ImGui.Separator();
        DrawTable();
    }

    private void DrawToolbar() {
        var peers = _peers.Peers;
        var onlineCount = peers.Count(p => p.IsOnline);

        using (ImRaii.Disabled(!_peers.IsActive)) {
            if (ImGui.Button("Ping"))
                _peers.Ping();
        }
        ImUi.ToolTip("Asks every client to answer now: refreshes the list and measures the round trip");

        ImGui.SameLine();
        using (ImRaii.PushColor(ImGuiCol.Button, Style.Components.ButtonDangerNormal)
                     .Push(ImGuiCol.ButtonHovered, Style.Components.ButtonDangerHovered)
                     .Push(ImGuiCol.ButtonActive, Style.Components.ButtonDangerActive)) {
            if (ImGui.Button("Clear"))
                _peers.ClearRemote();
        }
        ImUi.ToolTip("Forgets the other clients; they come back on their next update or ping answer");

        ImGui.SameLine();
        ImGui.Text($"{onlineCount}/{peers.Count} online");
        if (!_peers.IsActive) {
            ImGui.SameLine();
            ImGui.TextColored(Style.Colors.Red, _config.SyncClients ? "(not logged in)" : "(Sync Clients is off)");
        }

        ImGui.SameLine();
        ImUi.HelpMarker($"""
        Clients announce themselves on login and say goodbye on logout. After that they only send an update when
        their zone, job, level or party changes, so nothing is exchanged while nothing changes.
        Stale: did not answer a ping within {PeerTable.PingTimeout.TotalSeconds:0}s, or the heartbeat stopped.
        Stale clients are not used by broadcasts and are removed after {PeerTable.StaleRemoveAfter.TotalSeconds:0}s.
        """);

        var width = 100 * ImGuiHelpers.GlobalScale;

        ImGui.SetNextItemWidth(width);
        var heartbeat = _config.PeerHeartbeatSeconds;
        if (ImGui.InputInt("Heartbeat (s)##peerHeartbeat", ref heartbeat, 5)) {
            _config.PeerHeartbeatSeconds = Math.Clamp(heartbeat, 0, 600);
            _configSync.Save();
        }
        ImUi.ToolTip("0 = off (recommended). On: every client also sends its state every N seconds,\nso a client that crashed shows as stale without a ping");

        ImGui.SameLine();
        ImGui.SetNextItemWidth(width);
        var autoPing = _config.PeerMonitorAutoPingSeconds;
        if (ImGui.InputInt("Auto ping while open (s)##peerAutoPing", ref autoPing, 5)) {
            _config.PeerMonitorAutoPingSeconds = Math.Clamp(autoPing, 0, 600);
            _nextAutoPing = DateTime.UtcNow + TimeSpan.FromSeconds(Math.Max(1, _config.PeerMonitorAutoPingSeconds));
            _configSync.Save();
        }
        ImUi.ToolTip("0 = off. Pings every N seconds, only while this page is shown");
    }

    private void DrawTable() {
        var local = _peers.Local;
        var characterOrder = _config.Characters.Select(c => c.Cid).ToList();
        var peers = _peers.Peers
            .OrderBy(p => characterOrder.IndexOf(p.ContentId) is var idx && idx >= 0 ? idx : int.MaxValue)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        using var table = ImRaii.Table(
            "##peers", 9,
            ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingFixedFit,
            new Vector2(0, 0));
        if (!table) return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 20);
        ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("Status").X);
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("World", ImGuiTableColumnFlags.WidthFixed, 150);
        ImGui.TableSetupColumn("Job", ImGuiTableColumnFlags.WidthFixed, 60);
        ImGui.TableSetupColumn("Party", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("Party").X);
        ImGui.TableSetupColumn("Zone", ImGuiTableColumnFlags.WidthFixed, 140);
        ImGui.TableSetupColumn("Unlocks", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("Unlocks").X);
        ImGui.TableSetupColumn("Ping", ImGuiTableColumnFlags.WidthFixed, 55);
        ImGui.TableHeadersRow();

        for (var i = 0; i < peers.Count; i++) {
            var peer = peers[i];
            var presence = peer.Presence;
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            ImGui.Text($"{i + 1:00}");

            ImGui.TableNextColumn();
            var waiting = peer.PingPending && peer.IsOnline;
            ImUi.TextIcon(FontAwesomeIcon.Circle, waiting ? Style.Colors.Yellow : peer.IsOnline ? Style.Colors.Green : Style.Colors.Red);
            ImUi.ToolTip(peer.IsLocal
                ? "This client"
                : $"{(waiting ? "Waiting for the ping answer" : peer.Status.ToString())}\nLast heard {FormatElapsed(DateTime.UtcNow - peer.LastSeen)} ago");

            ImGui.TableNextColumn();
            ImGui.Text(peer.IsLocal ? $"{peer.Name} (you)" : peer.Name);

            ImGui.TableNextColumn();
            var home = WorldName(presence.HomeWorldId);
            ImGui.Text(presence.CurrentWorldId == presence.HomeWorldId ? home : $"{home} → {WorldName(presence.CurrentWorldId)}");

            ImGui.TableNextColumn();
            ImGui.Text($"{JobAbbreviation(presence.ClassJobId)} {presence.Level}");

            ImGui.TableNextColumn();
            DrawPartyCell(peer, local);

            ImGui.TableNextColumn();
            ImGui.Text(ZoneName(presence.TerritoryId));

            ImGui.TableNextColumn();
            DrawUnlocksCell(peer);

            ImGui.TableNextColumn();
            ImGui.Text(peer.IsLocal || peer.RoundTrip is not { } rtt ? "" : $"{rtt.TotalMilliseconds:0} ms");
        }
    }

    private void DrawUnlocksCell(Peer peer) {
        if (peer.IsLocal) {
            ImGui.TextDisabled(peer.Presence.DataStamp == 0 ? "-" : "ok");
            return;
        }

        var sync = _ipcProvider.GetUnlockSync(peer);
        var (color, text) = sync switch {
            IpcProvider.PeerUnlockSync.Synced => (Style.Colors.Green, "Synced: the common emotes/mounts/... filters use its current data"),
            IpcProvider.PeerUnlockSync.Outdated => (Style.Colors.Yellow, "Changed since the last copy: fetching the new data"),
            IpcProvider.PeerUnlockSync.NotReceived => (Style.Colors.Red, "Not received yet"),
            _ => (Style.Colors.Gray, "The client has not read its unlocks yet"),
        };
        ImUi.TextIcon(FontAwesomeIcon.Unlock, color);
        ImUi.ToolTip(text);
    }

    private static void DrawPartyCell(Peer peer, Peer? local) {
        var presence = peer.Presence;
        if ((presence.PartyMemberIds?.Length ?? 0) < 2) {
            ImGui.TextDisabled("-");
            ImUi.ToolTip("Not in a party");
            return;
        }

        var withMe = peer.IsLocal || (local != null && local.Presence.IsInPartyWith(presence.ContentId));
        ImUi.TextIcon(presence.IsPartyLeader ? FontAwesomeIcon.Crown : FontAwesomeIcon.Users, withMe ? Style.Colors.Green : Style.Colors.Gray);
        ImUi.ToolTip($"{(presence.IsPartyLeader ? "Party leader" : "Party member")}, {presence.PartyMemberIds!.Length} members" +
                     (peer.IsLocal ? "" : withMe ? "\nIn your party" : "\nAnother party"));
    }

    private static string WorldName(uint worldId) =>
        worldId == 0 ? "" : WorldHelper.GetWorld(worldId)?.Name.ToString() ?? worldId.ToString();

    private static string JobAbbreviation(uint classJobId) =>
        DalamudApi.DataManager.GetExcelSheet<ClassJob>().GetRowOrDefault(classJobId)?.Abbreviation.ToString() ?? "";

    private static string ZoneName(uint territoryId) =>
        DalamudApi.DataManager.GetExcelSheet<TerritoryType>().GetRowOrDefault(territoryId)?.PlaceName.ValueNullable?.Name.ToString() ?? "";

    private static string FormatElapsed(TimeSpan elapsed) =>
        elapsed.TotalSeconds < 60 ? $"{(int)elapsed.TotalSeconds}s" : $"{(int)elapsed.TotalMinutes}m";
}
