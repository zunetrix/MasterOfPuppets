using System;
using System.Linq;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

using MasterOfPuppets.Formations;

namespace MasterOfPuppets;

/// <summary>Where <see cref="ShapeControls"/> draws: label column width and an id prefix unique to the caller.</summary>
internal readonly record struct ShapeLayout(float LabelWidth, string Id);

/// <summary>
/// Shape editing rows shared by the Auto Formation page and the Formation editor's shape generator:
/// label on the left, control filling the row, help marker on the right. Sliders reset to the shape's
/// default on right click.
/// </summary>
internal static class ShapeControls {
    public const string ResetHint = " Ctrl+click to type, right click to reset.";

    // most used first; the rest in generator order
    public static readonly FormationShapeType[] ShapeOrder = BuildShapeOrder();
    public static readonly string[] ShapeLabels = ShapeOrder.Select(ShapeLabel).ToArray();
    public static readonly string[] FaceLabels = ["Outward", "Inward", "Front (same direction)", "Along the shape", "Along the shape (reverse)"];

    private static float Scale => ImGuiHelpers.GlobalScale;

    public static float HelpWidth => ImGui.CalcTextSize("(?)").X + ImGui.GetStyle().ItemSpacing.X * 2;

    /// <summary>Label, then sets the next item's width to the rest of the row (minus the help marker).</summary>
    public static void Row(string label, float labelWidth) {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        ImGui.SameLine(labelWidth);
        ImGui.SetNextItemWidth(MathF.Max(60f * Scale, ImGui.GetContentRegionAvail().X - HelpWidth));
    }

    /// <summary>Empty label column, for a row that continues the one above.</summary>
    public static void Indent(float labelWidth) {
        ImGui.Dummy(new System.Numerics.Vector2(labelWidth - ImGui.GetStyle().ItemSpacing.X, 0));
        ImGui.SameLine();
    }

    public static bool SliderF(ShapeLayout layout, string label, string help, ref float value, float min, float max, float reset, string format = "%.2f") {
        Row(label, layout.LabelWidth);
        var changed = ImGui.SliderFloat($"##{layout.Id}{label}", ref value, min, max, format);
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
            value = reset;
            changed = true;
        }
        ImUi.HelpMarker(help + ResetHint);
        return changed;
    }

    public static bool SliderI(ShapeLayout layout, string label, string help, ref int value, int min, int max, int reset, string format = "%d") {
        Row(label, layout.LabelWidth);
        var changed = ImGui.SliderInt($"##{layout.Id}{label}", ref value, min, max, format);
        if (changed)
            value = Math.Clamp(value, min, max);
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
            value = reset;
            changed = true;
        }
        ImUi.HelpMarker(help + ResetHint);
        return changed;
    }

    /// <summary>Shape type combo. Changing the type loads its defaults, keeping the radius, rotation and slot count.</summary>
    public static bool TypeCombo(ShapeLayout layout, ref AutoFormationShape shape) {
        var index = Array.IndexOf(ShapeOrder, shape.Type);
        if (index < 0) index = 0;
        Row("Shape", layout.LabelWidth);
        var changed = ImGui.Combo($"##{layout.Id}shapetype", ref index, ShapeLabels, ShapeLabels.Length);
        if (changed) {
            var defaults = AutoFormationShape.DefaultsFor(ShapeOrder[index]);
            defaults.Radius = shape.Radius;
            defaults.RotationDegrees = shape.RotationDegrees;
            defaults.PointCount = shape.PointCount;
            shape = defaults;
        }
        ImUi.HelpMarker("Square and triangle: Polygon with 4 or 3 sides. Rows: lines of characters, every other row can be shifted sideways.");
        return changed;
    }

    /// <summary>The size parameters of the shape's type.</summary>
    public static void Parameters(ShapeLayout layout, AutoFormationShape shape) {
        var d = AutoFormationShape.DefaultsFor(shape.Type);
        float radius = shape.Radius, radius2 = shape.Radius2, width = shape.Width, depth = shape.Depth, spacing = shape.Spacing;
        int param = shape.IntParameter;

        switch (shape.Type) {
            case FormationShapeType.Circle:
            case FormationShapeType.Heart:
            case FormationShapeType.Arc:
            case FormationShapeType.FigureEight:
            case FormationShapeType.Lissajous:
                SliderF(layout, "Radius", "Size of the shape in yalms.", ref radius, 0.5f, 30f, d.Radius);
                break;
            case FormationShapeType.Polygon:
            case FormationShapeType.StarPolygon:
                SliderF(layout, "Radius", "Distance from the center to the corners.", ref radius, 0.5f, 30f, d.Radius);
                SliderI(layout, "Sides", "3 = triangle, 4 = square, 5 = pentagon...", ref param, 3, 12, d.IntParameter);
                break;
            case FormationShapeType.Star:
                SliderF(layout, "Outer radius", "Distance to the tips.", ref radius, 0.5f, 30f, d.Radius);
                SliderF(layout, "Inner radius", "Distance to the inner corners.", ref radius2, 0.2f, 30f, d.Radius2);
                SliderI(layout, "Points", "Number of tips.", ref param, 2, 12, d.IntParameter);
                break;
            case FormationShapeType.Rows:
                SliderI(layout, "Columns", "Characters per row.", ref param, 1, 16, d.IntParameter);
                SliderF(layout, "Column spacing", "Distance between characters in a row.", ref spacing, 0.5f, 15f, d.Spacing);
                SliderF(layout, "Row spacing", "Distance between rows.", ref width, 0.5f, 15f, d.Width);
                SliderF(layout, "Row offset", "Sideways shift of every other row (staggered rows).", ref depth, -10f, 10f, d.Depth);
                break;
            case FormationShapeType.Grid:
                SliderI(layout, "Columns", "Characters per row.", ref param, 1, 16, d.IntParameter);
                SliderF(layout, "X spacing", "Distance between columns.", ref spacing, 0.5f, 15f, d.Spacing);
                SliderF(layout, "Z spacing", "Distance between rows.", ref width, 0.5f, 15f, d.Width);
                break;
            case FormationShapeType.Rectangle:
                SliderF(layout, "Width", "Side to side.", ref width, 1f, 40f, d.Width);
                SliderF(layout, "Depth", "Front to back.", ref depth, 1f, 40f, d.Depth);
                break;
            case FormationShapeType.Line:
            case FormationShapeType.Chevron:
                SliderF(layout, "Spacing", "Distance between characters.", ref spacing, 0.5f, 15f, d.Spacing);
                break;
            case FormationShapeType.Cross:
                SliderF(layout, "Spacing", "Distance between characters.", ref spacing, 0.5f, 15f, d.Spacing);
                SliderF(layout, "Arm length", "Length of each arm.", ref width, 1f, 40f, d.Width);
                break;
            case FormationShapeType.StaggeredLine:
            case FormationShapeType.Zigzag:
                SliderF(layout, "Step spacing", "Distance between characters along the line.", ref spacing, 0.5f, 15f, d.Spacing);
                SliderF(layout, "Amplitude", "Distance between the two lines.", ref radius, 0.2f, 15f, d.Radius);
                break;
            case FormationShapeType.Spiral:
                SliderF(layout, "Radial step", "Growth per turn.", ref radius, 0.2f, 15f, d.Radius);
                SliderF(layout, "Rotations", "Number of turns.", ref radius2, 0.2f, 10f, d.Radius2);
                break;
            case FormationShapeType.LogarithmicSpiral:
                ImUi.TextMuted("No size parameters for this shape.");
                break;
            case FormationShapeType.Rose:
                SliderF(layout, "Radius", "Size of the shape.", ref radius, 0.5f, 30f, d.Radius);
                SliderI(layout, "Petals", "Number of petals.", ref param, 1, 12, d.IntParameter);
                break;
            case FormationShapeType.SpokedWheel:
                SliderF(layout, "Outer radius", "Distance to the outer ring.", ref radius, 0.5f, 30f, d.Radius);
                SliderF(layout, "Inner radius", "Distance to the inner ring.", ref radius2, 0f, 30f, d.Radius2);
                SliderI(layout, "Spokes", "Number of spokes.", ref param, 1, 16, d.IntParameter);
                break;
            case FormationShapeType.Ellipse:
                SliderF(layout, "Radius X", "Half width.", ref radius, 0.5f, 30f, d.Radius);
                SliderF(layout, "Radius Z", "Half depth.", ref radius2, 0.5f, 30f, d.Radius2);
                break;
            case FormationShapeType.SineWave:
                SliderF(layout, "Amplitude", "Height of the wave.", ref radius, 0.2f, 15f, d.Radius);
                SliderF(layout, "Wavelength", "Length of one wave.", ref radius2, 0.5f, 30f, d.Radius2);
                SliderF(layout, "Total length", "Length of the line.", ref width, 1f, 60f, d.Width);
                break;
            case FormationShapeType.Hypotrochoid:
                SliderF(layout, "R", "Fixed circle radius.", ref radius, 0.5f, 30f, d.Radius);
                SliderF(layout, "r", "Rolling circle radius.", ref radius2, 0.2f, 30f, d.Radius2);
                SliderF(layout, "d", "Pen distance.", ref width, 0f, 30f, d.Width);
                SliderF(layout, "Rotations", "Number of turns.", ref depth, 0.5f, 10f, d.Depth);
                break;
            case FormationShapeType.RingWithCenter:
                SliderF(layout, "Radius", "Ring radius.", ref radius, 0.5f, 30f, d.Radius);
                SliderI(layout, "Center points", "Slots in the middle.", ref param, 1, 8, d.IntParameter);
                break;
        }

        shape.Radius = radius;
        shape.Radius2 = radius2;
        shape.Width = width;
        shape.Depth = depth;
        shape.Spacing = spacing;
        shape.IntParameter = param;
    }

    /// <summary>Facing mode and facing offset.</summary>
    public static void Facing(ShapeLayout layout, AutoFormationShape shape) {
        var face = (int)shape.FaceMode;
        Row("Facing", layout.LabelWidth);
        if (ImGui.Combo($"##{layout.Id}face", ref face, FaceLabels, FaceLabels.Length))
            shape.FaceMode = (FormationShapeFaceMode)face;
        ImUi.HelpMarker("Where each character faces: away from the center (Outward), towards it (Inward), the shape's front, or along the shape.");

        var facingOffset = shape.FacingOffsetDegrees;
        if (SliderF(layout, "Facing offset", "Turns every character on top of Facing, without moving the shape: 90° = sideways, 180° = the opposite way.",
                ref facingOffset, -180f, 180f, 0f, "%.0f°"))
            shape.FacingOffsetDegrees = facingOffset;
    }

    /// <summary>Rotation of the whole shape (positions and facing).</summary>
    public static void Rotation(ShapeLayout layout, AutoFormationShape shape, string help) {
        var rotation = shape.RotationDegrees;
        if (SliderF(layout, "Rotation", help, ref rotation, -180f, 180f, 0f, "%.0f°"))
            shape.RotationDegrees = rotation;
    }

    private static string ShapeLabel(FormationShapeType type) => type switch {
        FormationShapeType.Polygon => "Polygon (square, triangle...)",
        _ => FormationShapeGenerator.ShapeNames[(int)type],
    };

    private static FormationShapeType[] BuildShapeOrder() {
        FormationShapeType[] first = [
            FormationShapeType.Circle, FormationShapeType.Polygon, FormationShapeType.Rows, FormationShapeType.Line,
            FormationShapeType.Grid, FormationShapeType.Rectangle, FormationShapeType.Star, FormationShapeType.Arc,
            FormationShapeType.Chevron, FormationShapeType.Cross, FormationShapeType.RingWithCenter,
        ];
        return first.Concat(Enum.GetValues<FormationShapeType>().Except(first)).ToArray();
    }
}
