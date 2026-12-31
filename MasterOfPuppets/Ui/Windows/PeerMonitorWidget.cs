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
/// logout); the heartbeat and the auto refresh are optional and the auto refresh only runs while this page is shown.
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
        // fresh data on open; the auto refresh counts from here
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
            if (ImGui.Button("Refresh"))
                _peers.Ping();
        }
        ImUi.ToolTip("Asks every client to answer now: refreshes the list; a client that does not answer turns stale");

        ImGui.SameLine();
        using (ImRaii.PushColor(ImGuiCol.Button, Style.Components.ButtonDangerNormal)
                     .Push(ImGuiCol.ButtonHovered, Style.Components.ButtonDangerHovered)
                     .Push(ImGuiCol.ButtonActive, Style.Components.ButtonDangerActive)) {
            if (ImGui.Button("Clear"))
                _peers.ClearRemote();
        }
        ImUi.ToolTip("Forgets the other clients; they come back on their next update or refresh answer");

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
        Stale: did not answer a refresh within {PeerTable.PingTimeout.TotalSeconds:0}s, or the heartbeat stopped.
        Stale clients are not used by broadcasts and are removed after {PeerTable.StaleRemoveAfter.TotalSeconds:0}s.
        """);

        var width = 100 * ImGuiHelpers.GlobalScale;

        ImGui.SetNextItemWidth(width);
        var heartbeat = _config.PeerHeartbeatSeconds;
        if (ImGui.InputInt("Heartbeat (s)##peerHeartbeat", ref heartbeat, 5)) {
            _config.PeerHeartbeatSeconds = Math.Clamp(heartbeat, 0, 600);
            _configSync.Save();
        }
        ImUi.ToolTip("0 = off (recommended). On: every client also sends its state every N seconds,\nso a client that crashed shows as stale without a refresh");

        ImGui.SameLine();
        ImGui.SetNextItemWidth(width);
        var autoPing = _config.PeerMonitorAutoPingSeconds;
        if (ImGui.InputInt("Auto refresh while open (s)##peerAutoPing", ref autoPing, 5)) {
            _config.PeerMonitorAutoPingSeconds = Math.Clamp(autoPing, 0, 600);
            _nextAutoPing = DateTime.UtcNow + TimeSpan.FromSeconds(Math.Max(1, _config.PeerMonitorAutoPingSeconds));
            _configSync.Save();
        }
        ImUi.ToolTip("0 = off. Refreshes every N seconds, only while this page is shown");
    }

    private void DrawTable() {
        var local = _peers.Local;
        var characterOrder = _config.Characters.Select(c => c.Cid).ToList();
        var peers = _peers.Peers
            .OrderBy(p => characterOrder.IndexOf(p.ContentId) is var idx && idx >= 0 ? idx : int.MaxValue)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var scale = ImGuiHelpers.GlobalScale;
        var iconSize = ImGui.GetTextLineHeight();
        // fixed columns sized to their content; the zone takes the rest
        float Widest(string header, Func<Peer, string> text) =>
            peers.Select(p => ImGui.CalcTextSize(text(p)).X).Append(ImGui.CalcTextSize(header).X).Max() + 4 * scale;

        using var table = ImRaii.Table(
            "##peers", 12,
            ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingFixedFit,
            new Vector2(0, 0));
        if (!table) return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("00").X);
        ImGui.TableSetupColumn("##status", ImGuiTableColumnFlags.WidthFixed, iconSize);
        ImGui.TableSetupColumn("##job", ImGuiTableColumnFlags.WidthFixed, iconSize);
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthFixed, Widest("Name", NameText));
        ImGui.TableSetupColumn("Lv", ImGuiTableColumnFlags.WidthFixed, Widest("Lv", p => p.Presence.Level.ToString()));
        ImGui.TableSetupColumn("Home world", ImGuiTableColumnFlags.WidthFixed, Widest("Home world", p => WorldName(p.Presence.HomeWorldId)));
        ImGui.TableSetupColumn("Current world", ImGuiTableColumnFlags.WidthFixed, Widest("Current world", p => WorldName(p.Presence.CurrentWorldId)));
        ImGui.TableSetupColumn("Zone", ImGuiTableColumnFlags.WidthStretch, 220 * scale);
        ImGui.TableSetupColumn("FPS", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("000 ").X + iconSize);
        ImGui.TableSetupColumn("Unlocks", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("Unlocks").X);
        ImGui.TableSetupColumn("Party", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("Party").X);
        var actionWidth = ImGui.GetFrameHeight();
        ImGui.TableSetupColumn("Actions", ImGuiTableColumnFlags.WidthFixed, actionWidth * 3 + ImGui.GetStyle().ItemSpacing.X * 2);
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
                : $"{(waiting ? "Waiting for the answer" : peer.Status.ToString())}\nLast heard {FormatElapsed(DateTime.UtcNow - peer.LastSeen)} ago");

            ImGui.TableNextColumn();
            DrawJobCell(presence.ClassJobId, presence.Level, iconSize);

            ImGui.TableNextColumn();
            ImGui.Text(NameText(peer));

            ImGui.TableNextColumn();
            ImGui.Text(presence.Level > 0 ? presence.Level.ToString() : string.Empty);

            ImGui.TableNextColumn();
            ImGui.Text(WorldName(presence.HomeWorldId));

            // dimmed at home, normal while visiting another world
            ImGui.TableNextColumn();
            var current = WorldName(presence.CurrentWorldId);
            if (presence.CurrentWorldId == presence.HomeWorldId) ImGui.TextDisabled(current);
            else ImGui.Text(current);

            ImGui.TableNextColumn();
            var zone = ZoneName(presence.TerritoryId);
            ImGui.Text(zone);
            if (zone.Length > 0) ImUi.ToolTip(zone);

            ImGui.TableNextColumn();
            DrawFpsCell(peer);

            ImGui.TableNextColumn();
            DrawUnlocksCell(peer);

            ImGui.TableNextColumn();
            DrawPartyCell(peer, local);

            ImGui.TableNextColumn();
            DrawActionsCell(peer, local, new Vector2(actionWidth));
        }
    }

    /// <summary>Invite (from this client), leave (runs on that client) and, for a party leader, disband (every client in that party leaves).</summary>
    private void DrawActionsCell(Peer peer, Peer? local, Vector2 size) {
        using var id = ImRaii.PushId(peer.InstanceId);
        var presence = peer.Presence;
        var inParty = (presence.PartyMemberIds?.Length ?? 0) > 1;

        var blocked =
            peer.IsLocal ? "This client"
            : !peer.IsOnline ? "The client is not answering"
            : local == null ? "Not logged in"
            : local.Presence.IsInPartyWith(presence.ContentId) ? "Already in your party"
            : inParty ? "In another party: it has to leave first"
            : null;
        using (ImRaii.Disabled(blocked != null)) {
            if (ImUi.IconButton(FontAwesomeIcon.UserPlus, "##peerInvite", size: size))
                Invite(presence);
        }
        ImUi.ToolTip(blocked ?? $"Invite {peer.Name} to your party");

        ImGui.SameLine();
        using (ImRaii.Disabled(!inParty || !peer.IsOnline)) {
            if (ImUi.IconButton(FontAwesomeIcon.SignOutAlt, "##peerLeave", size: size))
                _ipcProvider.RequestLeaveParty(presence.ContentId);
        }
        ImUi.ToolTip(!inParty ? "Not in a party" : $"{peer.Name} leaves the party");

        if (!inParty || !presence.IsPartyLeader) return;
        ImGui.SameLine();
        using (ImRaii.Disabled(!peer.IsOnline)) {
            if (ImUi.GuardIconButton(FontAwesomeIcon.UsersSlash, "##peerDisband", $"Disband the party {peer.Name} leads: every client in it leaves (/mop disband, only for this party)", ImUiTone.Danger, size))
                _ipcProvider.RequestDisbandParty(presence.PartyMemberIds!);
        }
    }

    private static void Invite(PeerPresence target) =>
        DalamudApi.Framework.RunOnTick(() => PartyActions.Invite(
            target.Name, target.HomeWorldId, target.CurrentWorldId, target.ContentId, DalamudApi.PlayerState.CurrentWorld.RowId));

    private static string NameText(Peer peer) => peer.IsLocal ? $"{peer.Name} (you)" : peer.Name;

    private static void DrawJobCell(uint classJobId, int level, float size) {
        if (classJobId == 0) return;
        DalamudApi.TextureProvider.DrawIcon(62100 + classJobId, new Vector2(size));
        var job = DalamudApi.DataManager.GetExcelSheet<ClassJob>().GetRowOrDefault(classJobId);
        if (job != null)
            ImUi.ToolTip($"{job.Value.Abbreviation} level {level}");
    }

    /// <summary>
    /// The local client reads its own frame rate live; the others' is as fresh as their last message
    /// (a refresh, the heartbeat or a presence change).
    /// </summary>
    private static void DrawFpsCell(Peer peer) {
        var (fps, inactive) = peer.IsLocal
            ? PeerNetwork.ReadFrameRate()
            : (peer.Presence.FrameRate, peer.Presence.WindowInactive);
        if (fps <= 0) {
            ImGui.TextDisabled("-");
            ImUi.ToolTip(peer.IsLocal ? "Not measured yet" : "Unknown: the client runs an older version");
            return;
        }

        var color = fps < 20 ? Style.Colors.Red : fps < 40 ? Style.Colors.Yellow : Style.Colors.Green;
        ImGui.TextColored(color, $"{fps:0}");
        if (inactive) {
            ImGui.SameLine(0, 2 * ImGuiHelpers.GlobalScale);
            ImUi.TextIcon(FontAwesomeIcon.Moon, Style.Colors.Gray);
        }

        var age = peer.IsLocal ? "now" : $"{FormatElapsed(DateTime.UtcNow - peer.LastSeen)} ago";
        ImUi.ToolTip($"{fps:0.0} fps, measured {age}" +
                     (inactive ? "\nGame window in the background (the game may limit the frame rate)" : ""));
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

    private static string ZoneName(uint territoryId) =>
        DalamudApi.DataManager.GetExcelSheet<TerritoryType>().GetRowOrDefault(territoryId)?.PlaceName.ValueNullable?.Name.ToString() ?? "";

    private static string FormatElapsed(TimeSpan elapsed) =>
        elapsed.TotalSeconds < 60 ? $"{(int)elapsed.TotalSeconds}s" : $"{(int)elapsed.TotalMinutes}m";
}
