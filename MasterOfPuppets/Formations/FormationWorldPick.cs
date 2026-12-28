using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ImGuiNotification;

using MasterOfPuppets.Ipc;
using MasterOfPuppets.Movement;

namespace MasterOfPuppets.Formations;

/// <summary>
/// Executes a saved formation at a point picked in the world: point 1 goes to the click, and the mouse wheel rotates
/// the preview before it. The saved formation is not changed.
/// </summary>
internal sealed class FormationWorldPick : IDisposable {
    private const string PickWindowName = "##MopFormationPick";
    private const uint ColorAssigned = 0xFFFF9933; // ABGR: light blue
    private const uint ColorEmpty = 0xFF909090;
    private const uint ColorOrigin = 0xFF33DDFF;   // yellow
    private const uint ColorPath = 0xB0FFFFFF;

    private readonly Configuration _config;
    private readonly IpcProvider _ipcProvider;
    private readonly AutoFormationController _autoFormation;
    private readonly WorldClickPicker _picker;
    private readonly GroundHeightCache _groundHeights = new();

    private string? _formationName;
    private SimpleMovementMode _mode;
    private float _facing;

    public FormationWorldPick(Configuration config, IpcProvider ipcProvider, AutoFormationController autoFormation, WorldClickPicker picker) {
        _config = config;
        _ipcProvider = ipcProvider;
        _autoFormation = autoFormation;
        _picker = picker;
        DalamudApi.PluginInterface.UiBuilder.Draw += Draw;
    }

    public void Dispose() => DalamudApi.PluginInterface.UiBuilder.Draw -= Draw;

    /// <summary>Starts picking. The character on point 1 will face where this one faces now, until the wheel turns it.</summary>
    public void Begin(string formationName, SimpleMovementMode mode) {
        if (DalamudApi.ObjectTable.LocalPlayer is not { } player)
            return;
        _autoFormation.PickingPosition = false;
        _formationName = formationName;
        // nobody to follow at a fixed point
        _mode = mode == SimpleMovementMode.Natural ? SimpleMovementMode.Precise : mode;
        _facing = player.Rotation;
    }

    private void Draw() {
        if (_formationName == null)
            return;

        var formation = _config.Formations.FirstOrDefault(f => f.Name.Equals(_formationName, StringComparison.OrdinalIgnoreCase));
        if (formation == null || formation.Points.Count == 0
            || !DalamudApi.ClientState.IsLoggedIn || DalamudApi.ObjectTable.LocalPlayer == null) {
            _formationName = null;
            return;
        }

        var result = _picker.Draw(
            PickWindowName,
            $"Click the ground to execute \"{formation.Name}\" there  (wheel: rotate, Shift + wheel: finer, Shift + click: keep picking, right click / Esc: cancel)",
            out var position);
        _facing += _picker.RotationStep * Angle.DegToRad;

        if (result == WorldClickResult.Cancelled) {
            _formationName = null;
            return;
        }
        if (position is not { } origin)
            return;

        var assignments = GetAssignments(formation, _config.CidsGroups, DalamudApi.PlayerState.ContentId);
        var frame = FormationMath.GetFormationFrameRotation(formation.Points[FormationPointMovement.AnchorPointIndex], _facing);
        DrawPreview(formation, assignments, origin, frame);

        if (result == WorldClickResult.Picked) {
            Execute(formation, assignments, origin, frame);
            if (!ImGui.GetIO().KeyShift)
                _formationName = null;
        }
    }

    /// <summary>
    /// Which point each character goes to. As when it is executed on the caller, a free point 1 is for them, unless
    /// they have a point of their own.
    /// </summary>
    internal static Dictionary<ulong, int> GetAssignments(Formation formation, IReadOnlyList<CidGroup>? groups, ulong callerCid) {
        var assignments = new Dictionary<ulong, int>();
        for (var i = 0; i < formation.Points.Count; i++) {
            foreach (var cid in formation.Points[i].GetEffectiveCids(groups))
                assignments.TryAdd(cid, i);
        }
        if (callerCid != 0 && FormationAnchorRules.IsPointOneUnassigned(formation))
            assignments.TryAdd(callerCid, FormationPointMovement.AnchorPointIndex);
        return assignments;
    }

    private void DrawPreview(Formation formation, Dictionary<ulong, int> assignments, Vector3 origin, float frame) {
        var draw = WorldOverlayDraw.Begin();
        if (!draw.IsValid)
            return;

        var visible = FormationCharacterLocator.FindVisible(_config, assignments.Keys.ToList());
        for (var i = 0; i < formation.Points.Count; i++) {
            if (FormationPointMovement.BuildAnchoredWorldMove(formation, i, FormationPointMovement.AnchorPointIndex, origin, frame) is not { } slot)
                continue;

            var position = _groundHeights.Snap(slot.Position);
            var characters = assignments.Where(a => a.Value == i).Select(a => a.Key).ToList();
            var color = i == FormationPointMovement.AnchorPointIndex ? ColorOrigin : characters.Count > 0 ? ColorAssigned : ColorEmpty;
            draw.Circle(position, 0.45f, color, 2f, 20);
            draw.Arrow(position, slot.Rotation, 0.7f, color, 2f);
            draw.Text(position, (i + 1).ToString(), 0xFFFFFFFF);
            foreach (var cid in characters) {
                if (visible.TryGetValue(cid, out var character) && Vector3.Distance(character.Position, position) > 0.5f)
                    draw.DashedLine(character.Position, position, ColorPath);
            }
        }
    }

    private void Execute(Formation formation, Dictionary<ulong, int> assignments, Vector3 origin, float frame) {
        if (assignments.Count == 0) {
            DalamudApi.ShowNotification($"No character is assigned to formation '{formation.Name}'.", NotificationType.Error, 5000);
            return;
        }

        var payload = BuildPayload(formation, assignments, origin, frame);
        payload.TerritoryId = DalamudApi.ClientState.TerritoryType;
        payload.MovementMode = SimpleInputMovement.FormatMode(_mode);
        payload.Sequence = _autoFormation.NextSequence();
        _ipcProvider.ExecuteAutoFormation(payload);
    }

    internal static AutoFormationPayload BuildPayload(Formation formation, Dictionary<ulong, int> assignments, Vector3 origin, float frame) {
        var payload = new AutoFormationPayload {
            AnchorX = origin.X,
            AnchorY = origin.Y,
            AnchorZ = origin.Z,
            AnchorRotation = frame,
        };
        var anchorOffset = formation.Points[FormationPointMovement.AnchorPointIndex].Offset;
        foreach (var (cid, index) in assignments) {
            var point = formation.Points[index];
            var offset = point.Offset - anchorOffset;
            payload.Slots.Add(new AutoFormationPayloadSlot { Cid = cid, OffsetX = offset.X, OffsetZ = offset.Z, AngleDegrees = point.Angle });
        }
        return payload;
    }
}
