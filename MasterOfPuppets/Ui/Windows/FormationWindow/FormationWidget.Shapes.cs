using System;
using System.Collections.Generic;
using System.Linq;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Movement;

namespace MasterOfPuppets;

internal partial class FormationWidget {
    /// <summary>Points of the generator's current settings (<see cref="_shape"/>), as they would be added.</summary>
    private List<FormationPoint> BuildShapePoints(bool withAssignments) {
        var points = FormationShapeGenerator.Generate(new FormationShapeSpec {
            Type = _shape.Type,
            Count = Math.Clamp(_shapeN, 1, AutoFormationPlanner.MaxPoints),
            Radius = _shape.Radius,
            Radius2 = _shape.Radius2,
            Width = _shape.Width,
            Depth = _shape.Depth,
            Spacing = _shape.Spacing,
            AngleOffsetDegrees = _shape.RotationDegrees,
            IntParameter = _shape.IntParameter,
            FaceMode = _shape.FaceMode,
            AnchorMode = (FormationShapeAnchorMode)_shapeAnchorMode,
            AssignedCids = withAssignments ? GetShapeAssignmentGroup()?.Cids : null,
        });

        if (_shape.FacingOffsetDegrees != 0f) {
            foreach (var p in points)
                p.Angle = FormationMath.NormalizeDegrees(p.Angle + _shape.FacingOffsetDegrees);
        }
        return points;
    }

    private void GenerateShape(Formation formation) {
        if (!_appendMode)
            formation.Points.Clear();

        formation.Points.AddRange(BuildShapePoints(withAssignments: true));

        _selPoint = -1;
        _configSync.Save();
    }

    private CidGroup? GetShapeAssignmentGroup() =>
        string.IsNullOrWhiteSpace(_shapeAssignGroupSelected)
            ? null
            : _config.CidsGroups.FirstOrDefault(g => g.Name.Equals(_shapeAssignGroupSelected, StringComparison.OrdinalIgnoreCase));
}
