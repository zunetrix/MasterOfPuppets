using System;
using System.Collections.Generic;

using MasterOfPuppets.Movement;

namespace MasterOfPuppets.Formations;

/// <summary>Where the points come from.</summary>
public enum AutoFormationSource {
    /// <summary>A shape generated from <see cref="AutoFormationSettings.Shape"/>.</summary>
    Shape,
    /// <summary>The points of a saved formation (<see cref="AutoFormationSettings.FormationName"/>).</summary>
    Formation,
}

/// <summary>What the shape is centered on.</summary>
public enum AutoFormationAnchorSource {
    /// <summary>The character that executes the formation.</summary>
    Self,
    Target,
    FocusTarget,
    /// <summary>A visible character, by name.</summary>
    Named,
    /// <summary>A fixed world position (typed or picked in the world).</summary>
    Position,
}

/// <summary>Direction the shape's frame points to (the rotation slider is added on top).</summary>
public enum AutoFormationOrientation {
    /// <summary>The anchor's facing (for a fixed position: the caller's facing when it was picked).</summary>
    AnchorFacing,
    /// <summary>The caller's camera.</summary>
    Camera,
    /// <summary>Fixed to the world: the shape as drawn, north up.</summary>
    World,
}

/// <summary>Who goes to which slot.</summary>
public enum AutoFormationAssignmentMode {
    /// <summary>The order of the character group (rotated with the shift buttons).</summary>
    GroupOrder,
    /// <summary>Smallest total distance from the characters to the slots; group order when a character is not visible.</summary>
    Nearest,
}

/// <summary>Shape parameters, a subset of <see cref="FormationShapeSpec"/> (count and assignments come from the participants).</summary>
public sealed class AutoFormationShape {
    public FormationShapeType Type { get; set; } = FormationShapeType.Circle;
    public float Radius { get; set; } = 5f;
    public float Radius2 { get; set; } = 3f;
    public float Width { get; set; } = 8f;
    public float Depth { get; set; } = 4f;
    public float Spacing { get; set; } = 2f;
    public int IntParameter { get; set; } = 4;
    public FormationShapeFaceMode FaceMode { get; set; } = FormationShapeFaceMode.Inward;
    /// <summary>Rotation of the shape relative to its <see cref="AutoFormationOrientation"/>, in degrees.</summary>
    public float RotationDegrees { get; set; }
    /// <summary>Added to every character's facing (after <see cref="FaceMode"/>), in degrees; the positions do not change.</summary>
    public float FacingOffsetDegrees { get; set; }
    /// <summary>Number of slots on the shape; 0 = one per participant.</summary>
    public int PointCount { get; set; }

    private const float MinSpacing = 0.5f, MaxSpacing = 15f;
    private const float MinRadius = 0.5f, MaxRadius = 30f;
    private const float MinWidth = 1f, MaxWidth = 40f;

    /// <summary>
    /// Makes the shape larger or smaller by <paramref name="steps"/> of its main distance (the spacing of a line, the
    /// radius of a circle...). Its other distances change in proportion.
    /// </summary>
    public void Resize(float steps, bool fine) {
        switch (Type) {
            case FormationShapeType.LogarithmicSpiral: // no size parameter
                break;
            case FormationShapeType.Line:
            case FormationShapeType.Chevron:
            case FormationShapeType.Cross:
            case FormationShapeType.StaggeredLine:
            case FormationShapeType.Zigzag:
            case FormationShapeType.Rows:
            case FormationShapeType.Grid: {
                    var factor = Step(Spacing, steps * (fine ? 0.05f : 0.25f), MinSpacing, MaxSpacing, out var spacing);
                    Spacing = spacing;
                    if (Type is FormationShapeType.Cross or FormationShapeType.Rows or FormationShapeType.Grid)
                        Width *= factor;
                    if (Type == FormationShapeType.Rows)
                        Depth *= factor;
                    if (Type is FormationShapeType.StaggeredLine or FormationShapeType.Zigzag)
                        Radius *= factor;
                    break;
                }
            case FormationShapeType.Rectangle: {
                    Depth *= Step(Width, steps * (fine ? 0.1f : 0.5f), MinWidth, MaxWidth, out var width);
                    Width = width;
                    break;
                }
            default: {
                    var factor = Step(Radius, steps * (fine ? 0.1f : 0.5f), MinRadius, MaxRadius, out var radius);
                    Radius = radius;
                    if (Type is FormationShapeType.Star or FormationShapeType.SpokedWheel or FormationShapeType.Ellipse
                        or FormationShapeType.SineWave or FormationShapeType.Hypotrochoid)
                        Radius2 *= factor;
                    if (Type is FormationShapeType.SineWave or FormationShapeType.Hypotrochoid)
                        Width *= factor;
                    break;
                }
        }
    }

    /// <summary>Adds the step; returns how many times larger the value became.</summary>
    private static float Step(float value, float step, float min, float max, out float result) {
        result = Math.Clamp(MathF.Round(value + step, 2), min, max);
        return value > 0f ? result / value : 1f;
    }

    public AutoFormationShape Clone() => (AutoFormationShape)MemberwiseClone();

    /// <summary>Default parameters for a shape type (the page's Default button).</summary>
    public static AutoFormationShape DefaultsFor(FormationShapeType type) {
        var shape = new AutoFormationShape { Type = type };
        switch (type) {
            case FormationShapeType.Polygon:
            case FormationShapeType.StarPolygon:
                shape.IntParameter = 4;
                break;
            case FormationShapeType.Star:
                shape.IntParameter = 5;
                break;
            case FormationShapeType.Rows:
            case FormationShapeType.Grid:
                shape.IntParameter = 4;
                shape.Spacing = 2f;
                shape.Width = 2f;
                shape.Depth = 0f;
                shape.FaceMode = FormationShapeFaceMode.North;
                break;
            case FormationShapeType.Line:
            case FormationShapeType.StaggeredLine:
            case FormationShapeType.Zigzag:
            case FormationShapeType.Chevron:
                shape.FaceMode = FormationShapeFaceMode.North;
                break;
            case FormationShapeType.RingWithCenter:
                shape.IntParameter = 1;
                break;
        }
        return shape;
    }
}

public sealed class AutoFormationPreset {
    public string Name { get; set; } = string.Empty;
    public AutoFormationShape Shape { get; set; } = new();
}

/// <summary>Last state of the Auto Formation page and its presets (local to each client).</summary>
public sealed class AutoFormationSettings {
    public AutoFormationSource Source { get; set; } = AutoFormationSource.Shape;
    public AutoFormationShape Shape { get; set; } = new();
    /// <summary>Saved formation used when <see cref="Source"/> is <see cref="AutoFormationSource.Formation"/>.</summary>
    public string FormationName { get; set; } = string.Empty;
    /// <summary>Saved formation: distances multiplied by this (the formation itself is not changed).</summary>
    public float FormationScale { get; set; } = 1f;
    /// <summary>Saved formation: the anchor is the middle of the points instead of point 1.</summary>
    public bool FormationCenterOnMiddle { get; set; }
    /// <summary>Saved formation: each character goes to its point as saved; false = <see cref="AssignmentMode"/>.</summary>
    public bool FormationSavedAssignments { get; set; } = true;
    /// <summary>Shown in its own window instead of the Formation page's tab.</summary>
    public bool Detached { get; set; }
    public string GroupName { get; set; } = string.Empty;
    public bool OnlineOnly { get; set; } = true;
    public AutoFormationAssignmentMode AssignmentMode { get; set; } = AutoFormationAssignmentMode.Nearest;
    public bool CallerInCenter { get; set; } = true;
    public AutoFormationAnchorSource AnchorSource { get; set; } = AutoFormationAnchorSource.Self;
    public string AnchorName { get; set; } = string.Empty;
    public AutoFormationOrientation Orientation { get; set; } = AutoFormationOrientation.AnchorFacing;
    /// <summary>A configuration saved with a mode that is now obsolete loads as Precise.</summary>
    public SimpleMovementMode MovementMode {
        get;
        set => field = SimpleInputMovement.IsObsolete(value) ? SimpleMovementMode.Precise : value;
    } = SimpleMovementMode.Precise;
    /// <summary>Executes again when a setting changes (after the slider is released or the debounce elapsed).</summary>
    public bool AutoApply { get; set; }
    public int AutoApplyDebounceMs { get; set; } = 300;
    /// <summary>Clients farther than this from their slot ignore the command (yalms, 0 = no limit).</summary>
    public float MaxDistance { get; set; } = 40f;
    public bool ShowPreview { get; set; } = true;
    /// <summary>Snaps the preview markers to the ground under each slot.</summary>
    public bool PreviewGroundSnap { get; set; } = true;
    public bool PreviewAssignmentLines { get; set; } = true;
    /// <summary>Pick in world: every click on the ground executes the formation there, until cancelled.</summary>
    public bool StartOnPick { get; set; } = true;
    public List<AutoFormationPreset> Presets { get; set; } = [];
}
