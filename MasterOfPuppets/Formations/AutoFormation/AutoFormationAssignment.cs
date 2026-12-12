using System;

namespace MasterOfPuppets.Formations;

/// <summary>Minimum-cost assignment (Hungarian algorithm, O(n³)).</summary>
public static class AutoFormationAssignment {
    /// <summary>
    /// Assigns each row to a distinct column so the summed cost is the smallest.
    /// A rectangular matrix is padded with zero-cost cells: with more rows than columns some rows get -1.
    /// </summary>
    /// <returns>For each row, its column, or -1 when it has none.</returns>
    public static int[] Solve(float[,] cost) {
        var rows = cost.GetLength(0);
        var cols = cost.GetLength(1);
        var n = Math.Max(rows, cols);
        if (n == 0)
            return [];

        // 1-based potentials, as in the classic formulation
        var u = new double[n + 1];
        var v = new double[n + 1];
        var p = new int[n + 1];   // p[j]: row assigned to column j
        var way = new int[n + 1];
        var minv = new double[n + 1];
        var used = new bool[n + 1];

        for (var i = 1; i <= n; i++) {
            p[0] = i;
            var j0 = 0;
            Array.Fill(minv, double.PositiveInfinity);
            Array.Fill(used, false);
            do {
                used[j0] = true;
                var i0 = p[j0];
                var delta = double.PositiveInfinity;
                var j1 = 0;
                for (var j = 1; j <= n; j++) {
                    if (used[j])
                        continue;
                    var cur = Cost(cost, rows, cols, i0 - 1, j - 1) - u[i0] - v[j];
                    if (cur < minv[j]) {
                        minv[j] = cur;
                        way[j] = j0;
                    }
                    if (minv[j] < delta) {
                        delta = minv[j];
                        j1 = j;
                    }
                }
                for (var j = 0; j <= n; j++) {
                    if (used[j]) {
                        u[p[j]] += delta;
                        v[j] -= delta;
                    } else {
                        minv[j] -= delta;
                    }
                }
                j0 = j1;
            } while (p[j0] != 0);

            do {
                var j1 = way[j0];
                p[j0] = p[j1];
                j0 = j1;
            } while (j0 != 0);
        }

        var result = new int[rows];
        Array.Fill(result, -1);
        for (var j = 1; j <= n; j++) {
            var row = p[j] - 1;
            if (row >= 0 && row < rows && j - 1 < cols)
                result[row] = j - 1;
        }
        return result;
    }

    private static double Cost(float[,] cost, int rows, int cols, int row, int col) =>
        row < rows && col < cols ? cost[row, col] : 0d;
}
