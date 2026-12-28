using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.ImGuiNotification;

using MasterOfPuppets.Ipc;
using MasterOfPuppets.Movement;

namespace MasterOfPuppets.Formations;

/// <summary>A slot placed in the world, for the preview and the UI.</summary>
internal sealed record AutoFormationWorldSlot(int Index, Vector3 Position, float Rotation, ulong Cid, string Name, bool IsCenter, Vector3? CurrentPosition);

/// <summary>Everything the caller resolved for one frame: anchor, frame and slots.</summary>
internal sealed record AutoFormationSnapshot(
    Vector3 AnchorPosition,
    Vector3 ShapeCenter,
    float AnchorFacing,
    float FrameRotation,
    ulong AnchorGameObjectId,
    ulong AnchorContentId,
    string AnchorName,
    AutoFormationPlan Plan,
    IReadOnlyList<AutoFormationWorldSlot> Slots,
    int ParticipantCount);

/// <summary>
/// Caller side of the Auto Formation page: resolves the anchor, the participants and the plan from
/// <see cref="Configuration.AutoFormation"/>, and sends it with <see cref="IpcProvider.ExecuteAutoFormation"/>.
/// The page and the world preview share this state.
/// </summary>
[AutoConstruct]
internal sealed partial class AutoFormationController {
    private readonly Configuration _config;
    private readonly IpcProvider _ipcProvider;
    private readonly PeerNetwork _peerNetwork;
    private readonly MovementControl _movementControl;

    public AutoFormationSettings Settings => _config.AutoFormation ??= new AutoFormationSettings();

    /// <summary>Group order: everyone moves this many slots along the shape.</summary>
    public int Shift { get; set; }

    /// <summary>
    /// Fixed anchor (<see cref="AutoFormationAnchorSource.Position"/>), with the caller's facing when it was first set.
    /// Moving the anchor keeps that facing: the caller turns when it walks to its slot, and the shape would turn with it.
    /// </summary>
    public Vector3? FixedPosition { get; private set; }
    public float FixedFacing { get; private set; }

    /// <summary>
    /// True while the Auto Formation tab or window was drawn in the last frames: the world preview draws only then.
    /// The UI calls <see cref="MarkVisible"/> every frame it draws.
    /// </summary>
    public bool PageOpen => ImGui.GetFrameCount() - _visibleFrame <= 1;
    private long _visibleFrame = -10;

    public void MarkVisible() => _visibleFrame = ImGui.GetFrameCount();

    /// <summary>The saved formation used as the source, null when the source is a shape or it does not exist.</summary>
    public Formation? SourceFormation =>
        Settings.Source == AutoFormationSource.Formation
            ? _config.Formations.FirstOrDefault(f => f.Name.Equals(Settings.FormationName, StringComparison.OrdinalIgnoreCase))
            : null;

    /// <summary>True while the next click in the world picks the fixed position.</summary>
    public bool PickingPosition {
        get => _pickingPosition;
        set {
            _pickingPosition = value;
            if (!value)
                HoverPosition = null;
        }
    }
    private bool _pickingPosition;

    /// <summary>Ground under the mouse while picking: the preview follows it before the click.</summary>
    public Vector3? HoverPosition { get; set; }

    /// <summary>The snapshot of the last <see cref="Refresh"/>, null when it failed (see <see cref="LastError"/>).</summary>
    public AutoFormationSnapshot? Current { get; private set; }
    public string LastError { get; private set; } = string.Empty;

    private long _sequence = DateTime.UtcNow.Ticks;
    private long _lastRefreshFrame = -1;

    /// <param name="takeFacing">Take the caller's facing again, even when a position was already set.</param>
    public void SetFixedPosition(Vector3 position, bool takeFacing = false) {
        var facing = DalamudApi.ObjectTable.LocalPlayer?.Rotation ?? 0f;
        FixedFacing = takeFacing ? facing : FacingForFixedPosition(facing);
        FixedPosition = position;
        Settings.AnchorSource = AutoFormationAnchorSource.Position;
    }

    // the preview under the mouse and the click have to use the same one
    private float FacingForFixedPosition(float callerFacing) => FixedPosition.HasValue ? FixedFacing : callerFacing;

    public void ClearFixedPosition() => FixedPosition = null;

    /// <summary>Recomputes <see cref="Current"/> (once per frame; the page and the preview both call it).</summary>
    public AutoFormationSnapshot? Refresh() {
        var frame = (long)ImGui.GetFrameCount();
        if (frame == _lastRefreshFrame)
            return Current;
        _lastRefreshFrame = frame;

        Current = TryBuild(out var snapshot, out var error) ? snapshot : null;
        LastError = error;
        return Current;
    }

    /// <summary>Sends the current plan to every client. Shows a notification when it cannot.</summary>
    public bool Execute() {
        _lastRefreshFrame = -1;
        var snapshot = Refresh();
        if (snapshot == null) {
            DalamudApi.ShowNotification($"Auto Formation: {LastError}", NotificationType.Error, 4000);
            return false;
        }

        if (snapshot.Slots.All(s => s.Cid == 0)) {
            DalamudApi.ShowNotification("Auto Formation: no character to move", NotificationType.Warning, 4000);
            return false;
        }

        _ipcProvider.ExecuteAutoFormation(BuildPayload(snapshot));
        return true;
    }

    /// <summary>Rotates the shape, or the saved formation, by this many degrees.</summary>
    public void Rotate(float degrees) =>
        Settings.Shape.RotationDegrees = FormationMath.NormalizeDegrees(Settings.Shape.RotationDegrees + degrees);

    /// <summary>Makes the shape, or the saved formation, larger or smaller (see <see cref="AutoFormationShape.Resize"/>).</summary>
    public void Resize(float steps, bool fine) {
        if (Settings.Source == AutoFormationSource.Formation)
            Settings.FormationScale = Math.Clamp(MathF.Round(Settings.FormationScale + steps * (fine ? 0.01f : 0.1f), 2), 0.25f, 3f);
        else
            Settings.Shape.Resize(steps, fine);
    }

    /// <summary>
    /// For every auto formation message this client sends, whoever builds it: the receivers drop the ones that are not newer.
    /// </summary>
    public long NextSequence() => ++_sequence;

    /// <summary>Stops the movement on every client.</summary>
    public void Stop() => _movementControl.StopAll();

    /// <summary>The configured characters taking part, in group order (online ones only when set).</summary>
    public List<ulong> GetParticipants() {
        var settings = Settings;
        IEnumerable<ulong> cids;
        if (!string.IsNullOrWhiteSpace(settings.GroupName)
            && _config.CidsGroups.FirstOrDefault(g => g.Name.Equals(settings.GroupName, StringComparison.OrdinalIgnoreCase)) is { } group) {
            cids = group.Cids;
        } else {
            cids = _config.Characters.Select(c => c.Cid);
        }

        var list = cids.Where(cid => cid != 0).Distinct().ToList();
        if (settings.OnlineOnly && _peerNetwork.Peers.Count > 0) {
            var localCid = DalamudApi.PlayerState.ContentId;
            list = list.Where(cid => cid == localCid || _peerNetwork.FindByContentId(cid)?.IsOnline == true).ToList();
        }
        return list;
    }

    public string GetCharacterName(ulong cid) {
        if (cid == 0)
            return string.Empty;
        var name = _config.Characters.FirstOrDefault(c => c.Cid == cid)?.Name;
        return string.IsNullOrWhiteSpace(name) ? cid.ToString() : FormationCharacterName.GetBaseCharacterName(name);
    }

    private bool TryBuild(out AutoFormationSnapshot snapshot, out string error) {
        snapshot = null!;
        var player = DalamudApi.ObjectTable.LocalPlayer;
        var localCid = DalamudApi.PlayerState.ContentId;
        if (player == null || localCid == 0) {
            error = "Not logged in";
            return false;
        }

        if (!TryResolveAnchor(player, localCid, out var anchor, out error))
            return false;

        var settings = Settings;
        Formation? formation = null;
        if (settings.Source == AutoFormationSource.Formation) {
            formation = SourceFormation;
            if (formation == null) {
                error = string.IsNullOrWhiteSpace(settings.FormationName) ? "Choose a formation" : $"Formation '{settings.FormationName}' not found";
                return false;
            }
            if (formation.Points.Count == 0) {
                error = $"Formation '{formation.Name}' has no points";
                return false;
            }
        }

        var participants = GetParticipants();
        var characterPositions = FormationCharacterLocator.FindVisible(_config, participants).ToDictionary(kv => kv.Key, kv => kv.Value.Position);

        // who stands on the anchor itself (and so is not on the shape)
        ulong centerCid = 0;
        if (formation != null) {
            // a free point 1 is the origin: the anchor stands there (me when the anchor is me)
            var originFree = !settings.FormationCenterOnMiddle && FormationAnchorRules.IsPointOneUnassigned(formation);
            if (originFree && settings.AnchorSource == AutoFormationAnchorSource.Self)
                participants.Remove(localCid);
            else if (originFree && anchor.ContentId != 0)
                participants.Remove(anchor.ContentId);
        } else if (settings.AnchorSource == AutoFormationAnchorSource.Self) {
            if (settings.CallerInCenter)
                participants.Remove(localCid);
        } else if (anchor.ContentId != 0) {
            participants.Remove(anchor.ContentId);
        } else if (settings.CallerInCenter) {
            centerCid = localCid;
        }

        var frameRotation = AutoFormationPlanner.ResolveFrameRotation(
            settings.Orientation,
            settings.Shape.RotationDegrees,
            anchor.Facing,
            WorldPositionPicker.GetCameraDirH());

        Vector3? CurrentPosition(ulong cid) => characterPositions.TryGetValue(cid, out var p) ? p : null;
        var plan = formation != null
            ? AutoFormationPlanner.PlanFormation(
                formation,
                settings.FormationScale,
                settings.FormationCenterOnMiddle,
                settings.Shape.FacingOffsetDegrees,
                participants,
                settings.FormationSavedAssignments,
                _config.CidsGroups,
                settings.AssignmentMode,
                Shift,
                anchor.Position,
                frameRotation,
                CurrentPosition)
            : AutoFormationPlanner.Plan(
                settings.Shape,
                participants,
                centerCid,
                settings.AssignmentMode,
                Shift,
                anchor.Position,
                frameRotation,
                CurrentPosition);

        // the character the others follow is never moved: when it has a slot, the shape goes to it
        var shapeOffset = Vector3.Zero;
        if (FormationMovement.UsesLiveFormationTracking(settings.MovementMode))
            (plan, shapeOffset) = AutoFormationPlanner.PlaceOnAnchor(plan, anchor.ContentId);

        var slots = new List<AutoFormationWorldSlot>(plan.Slots.Count);
        for (var i = 0; i < plan.Slots.Count; i++) {
            var slot = plan.Slots[i];
            var (position, rotation) = FormationMath.ToMopWorld(slot.Offset, slot.AngleDegrees, anchor.Position, frameRotation);
            slots.Add(new AutoFormationWorldSlot(
                i,
                position,
                rotation,
                slot.Cid,
                GetCharacterName(slot.Cid),
                slot.IsCenter,
                slot.Cid != 0 && characterPositions.TryGetValue(slot.Cid, out var current) ? current : null));
        }

        snapshot = new AutoFormationSnapshot(
            anchor.Position,
            FormationMath.ToMopWorld(shapeOffset, 0f, anchor.Position, frameRotation).Position,
            anchor.Facing,
            frameRotation,
            anchor.GameObjectId,
            anchor.ContentId,
            anchor.Name,
            plan,
            slots,
            participants.Count + (centerCid != 0 ? 1 : 0));
        error = string.Empty;
        return true;
    }

    private AutoFormationPayload BuildPayload(AutoFormationSnapshot snapshot) {
        // A character or object anchor: express the slots in the anchor's own facing, so the Natural mode,
        // which follows the anchor's live rotation, keeps the shape where it is now and turns it with the anchor.
        var payloadRotation = snapshot.AnchorGameObjectId != 0 ? snapshot.AnchorFacing : snapshot.FrameRotation;
        var payload = new AutoFormationPayload {
            TerritoryId = DalamudApi.ClientState.TerritoryType,
            AnchorX = snapshot.AnchorPosition.X,
            AnchorY = snapshot.AnchorPosition.Y,
            AnchorZ = snapshot.AnchorPosition.Z,
            AnchorRotation = payloadRotation,
            AnchorGameObjectId = snapshot.AnchorGameObjectId,
            AnchorContentId = snapshot.AnchorContentId,
            AnchorName = snapshot.AnchorName,
            MovementMode = FormationMovement.FormatMode(Settings.MovementMode),
            Sequence = NextSequence(),
            MaxDistance = Math.Max(0f, Settings.MaxDistance),
        };

        foreach (var slot in snapshot.Plan.Slots) {
            if (slot.Cid == 0)
                continue;
            var (offset, angle) = AutoFormationPlanner.ToFrame(slot.Offset, slot.AngleDegrees, snapshot.FrameRotation, payloadRotation);
            payload.Slots.Add(new AutoFormationPayloadSlot {
                Cid = slot.Cid,
                OffsetX = offset.X,
                OffsetZ = offset.Z,
                AngleDegrees = angle,
            });
        }
        return payload;
    }

    private readonly record struct ResolvedAnchor(Vector3 Position, float Facing, ulong GameObjectId, ulong ContentId, string Name);

    private bool TryResolveAnchor(IPlayerCharacter player, ulong localCid, out ResolvedAnchor anchor, out string error) {
        anchor = default;
        error = string.Empty;
        switch (Settings.AnchorSource) {
            case AutoFormationAnchorSource.Self:
                anchor = new ResolvedAnchor(player.Position, player.Rotation, player.GameObjectId, localCid, LocalNameWorld());
                return true;
            case AutoFormationAnchorSource.Target:
                if (player.TargetObject is not { } target) {
                    error = "No target selected";
                    return false;
                }
                anchor = FromObject(target, localCid, player);
                return true;
            case AutoFormationAnchorSource.FocusTarget:
                if (DalamudApi.TargetManager.FocusTarget is not { } focus) {
                    error = "No focus target selected";
                    return false;
                }
                anchor = FromObject(focus, localCid, player);
                return true;
            case AutoFormationAnchorSource.Named:
                if (!FormationAnchorResolver.TryResolveNamed(Settings.AnchorName, out var named, out error, out _))
                    return false;
                var namedObject = named.GameObjectId is { } id ? DalamudApi.ObjectTable.FirstOrDefault(o => o.GameObjectId == id) : null;
                anchor = namedObject != null
                    ? FromObject(namedObject, localCid, player)
                    : new ResolvedAnchor(named.Position, named.Rotation, named.GameObjectId ?? 0, 0, named.Name);
                return true;
            case AutoFormationAnchorSource.Position:
                if (PickingPosition && HoverPosition is { } hover) {
                    anchor = new ResolvedAnchor(hover, FacingForFixedPosition(player.Rotation), 0, 0, string.Empty);
                    return true;
                }
                if (FixedPosition is not { } fixedPosition) {
                    error = "No position set: pick it in the world or type it";
                    return false;
                }
                anchor = new ResolvedAnchor(fixedPosition, FixedFacing, 0, 0, string.Empty);
                return true;
            default:
                error = "Unknown anchor";
                return false;
        }
    }

    private ResolvedAnchor FromObject(IGameObject obj, ulong localCid, IPlayerCharacter player) {
        if (obj.GameObjectId == player.GameObjectId)
            return new ResolvedAnchor(player.Position, player.Rotation, player.GameObjectId, localCid, LocalNameWorld());

        var name = obj.Name.TextValue;
        if (obj.ObjectKind == ObjectKind.Pc && obj is IPlayerCharacter pc && pc.HomeWorld.ValueNullable is { } world)
            name = $"{name}@{world.Name}";

        var cid = obj.ObjectKind == ObjectKind.Pc ? FindConfiguredCid(name) : 0;
        return new ResolvedAnchor(obj.Position, obj.Rotation, obj.GameObjectId, cid, name);
    }

    /// <summary>The configured character with this name (exact or same base name), 0 when none.</summary>
    private ulong FindConfiguredCid(string actorFullName) {
        foreach (var character in _config.Characters) {
            if (string.IsNullOrWhiteSpace(character.Name))
                continue;
            if (FormationCharacterName.MatchScore(character.Name, actorFullName) >= int.MaxValue - 1)
                return character.Cid;
        }
        return 0;
    }

    private static string LocalNameWorld() {
        var name = DalamudApi.PlayerState.CharacterName;
        var world = DalamudApi.PlayerState.HomeWorld.Value.Name.ToString();
        return FormationCharacterName.FormatPlayerNameWorld(name, world);
    }
}
