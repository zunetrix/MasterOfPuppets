using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;

using MasterOfPuppets.Formations;

namespace MasterOfPuppets;

/// <summary>
/// World preview of the selected formation around an anchor (me, my target or my focus target): arrows, point
/// numbers, who stands where and the path each visible character would walk.
/// </summary>
internal partial class FormationWidget {
    private static readonly string[] OverlayAnchorLabels = ["Me", "My target", "My focus target"];

    private int _overlayAnchor;
    private bool _overlayNames = true;
    private bool _overlayPaths = true;
    private bool _overlayGroundSnap = true;
    private readonly Dictionary<(int, int, int), Vector3> _groundCache = [];

    private void DrawWorldOverlayOptions() {
        ImUi.TextMuted("World preview");
        ImGui.SetNextItemWidth(160 * Scale);
        ImGui.Combo("Anchor##fiwovanchor", ref _overlayAnchor, OverlayAnchorLabels, OverlayAnchorLabels.Length);
        ImGui.Checkbox("Names##fiwovnames", ref _overlayNames);
        ImGui.Checkbox("Paths from current positions##fiwovpaths", ref _overlayPaths);
        ImGui.Checkbox("Snap to the ground##fiwovground", ref _overlayGroundSnap);
        ImGui.SetNextItemWidth(160 * Scale);
        ImGui.SliderFloat("Arrow size##fiwovsize", ref _markerSizeWorld, 0.2f, 5f, "%.1f y");
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) _markerSizeWorld = 1f;
    }

    private IGameObject? OverlayAnchorObject() => _overlayAnchor switch {
        1 => DalamudApi.TargetManager.Target,
        2 => DalamudApi.TargetManager.FocusTarget,
        _ => DalamudApi.ObjectTable.LocalPlayer,
    };

    /// <summary>
    /// World position and facing of every point, around the preview anchor. The anchor stands on its own point when it
    /// is on one (me, or a configured character targeted), else on point 1.
    /// </summary>
    private bool TryGetWorldSlots(Formation formation, out (Vector3 Position, float Rotation)[] slots, out ulong anchorCid, out string error) {
        slots = [];
        anchorCid = 0;
        error = string.Empty;
        if (formation.Points.Count == 0) {
            error = "The formation has no points.";
            return false;
        }

        var anchor = OverlayAnchorObject();
        if (anchor == null) {
            error = _overlayAnchor == 0 ? "Not logged in." : $"No {OverlayAnchorLabels[_overlayAnchor].ToLowerInvariant()}.";
            return false;
        }

        anchorCid = _overlayAnchor == 0
            ? DalamudApi.PlayerState.ContentId
            : _config.Characters.FirstOrDefault(c => c.Name == anchor.Name.TextValue)?.Cid ?? 0;
        var cid = anchorCid;
        var anchorPoint = (cid != 0 ? formation.Points.FirstOrDefault(p => p.GetEffectiveCids(_config.CidsGroups).Contains(cid)) : null)
                          ?? formation.Points[FormationPointMovement.AnchorPointIndex];

        slots = new (Vector3, float)[formation.Points.Count];
        for (var i = 0; i < formation.Points.Count; i++)
            slots[i] = FormationMath.GetMopRelativeWorld(anchorPoint, formation.Points[i], anchor.Position, anchor.Rotation);
        return true;
    }

    private void DrawWorldOverlay(Formation formation) {
        if (!TryGetWorldSlots(formation, out var slots, out _, out _)) return;
        var draw = WorldOverlayDraw.Begin();
        if (!draw.IsValid) return;

        var pointOneUnassigned = FormationAnchorRules.IsPointOneUnassigned(formation);
        var allCids = formation.Points.SelectMany(p => p.GetEffectiveCids(_config.CidsGroups)).Distinct().ToList();
        var visible = _overlayPaths || _overlayNames ? FormationCharacterLocator.FindVisible(_config, allCids) : [];
        var claimed = new HashSet<ulong>();

        for (var i = 0; i < formation.Points.Count; i++) {
            var point = formation.Points[i];
            var position = _overlayGroundSnap ? Ground(slots[i].Position) : slots[i].Position;

            var origin = i == FormationPointMovement.AnchorPointIndex && pointOneUnassigned;
            var color = i == _selPoint ? 0xFFFFAA00u : origin ? 0xFFCC66FFu : 0xFF3388FFu;
            draw.Arrow(position, slots[i].Rotation, _markerSizeWorld, color);
            draw.Text(position, (i + 1).ToString(), 0xFFFFFFFF);

            // the first character of the point that is visible and not on an earlier point
            IGameObject? who = null;
            foreach (var cid in point.GetEffectiveCids(_config.CidsGroups)) {
                if (claimed.Contains(cid) || !visible.TryGetValue(cid, out var obj)) continue;
                claimed.Add(cid);
                who = obj;
                break;
            }

            if (_overlayNames) {
                var name = who?.Name.TextValue ?? (point.Cids.Count > 0 ? CharacterName(point.Cids[0]) : point.GroupIds.FirstOrDefault());
                if (!string.IsNullOrEmpty(name))
                    draw.Text(position, name, who != null ? 0xFFDDDDDDu : 0xFF888888u, new Vector2(0, -ImGui.GetTextLineHeight()));
            }

            if (_overlayPaths && who != null && Vector3.Distance(who.Position, position) > 0.5f)
                draw.DashedLine(who.Position, position, 0xAAFFFFFFu);
        }

        if (_groundCache.Count > 512)
            _groundCache.Clear();
    }

    private Vector3 Ground(Vector3 position) {
        var key = ((int)(position.X * 4), (int)(position.Y * 2), (int)(position.Z * 4));
        if (_groundCache.TryGetValue(key, out var ground))
            return ground;
        if (!WorldPositionPicker.TryGetGround(position, out ground))
            ground = position;
        _groundCache[key] = ground;
        return ground;
    }
}
